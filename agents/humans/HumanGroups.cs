using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Structures;

namespace Kinfield.People;

internal sealed class HumanGroups
{
    private const int JoinRange = 12;
    private readonly Dictionary<HumanAgent, double> _lastNearStockpile = [];
    private readonly Dictionary<Vector2I, HumanVillage> _sites = [];
    private readonly HashSet<HumanVillage> _inhabited = [];
    private readonly HashSet<Vector2I> _buildingSites = [];
    private readonly List<HumanAgent> _neighbors = [];
    private readonly List<(HumanAgent First, HumanAgent Second)> _meetings = [];
    private double _nextScan;
    private readonly HumanExchange _exchange = new();

    internal IEnumerable<HumanVillage> Villages => _sites.Values;
    internal bool NearVillage(Vector2I tile)
    {
        // Every founding center survives mergers. Include the outer fields
        // and a sight radius beyond them so residents can work at the edge.
        foreach (var village in _inhabited)
        {
            float radius = village.Radius + HumanEnvironment.ThreatSightRadius + 1;
            if (village.DistanceSquaredToCenter(tile) <= radius * radius)
                return true;
        }
        return false;
    }

    internal VillageLayout Layout { get; } = new();
    internal bool IsVillageSite(Vector2I cell) => _buildingSites.Contains(cell)
        || (_sites.TryGetValue(cell, out var village) && village.Stockpile == cell);

    internal HumanVillage VillageForPlacement(HumanAgent person) => Villages
        .Where(village => CanJoin(person, village)).MinBy(village => village.DistanceToStorage(person));

    internal void Meet(HumanAgent first, HumanAgent second)
    {
        // Social scans also see people across cliffs. Only a walkable encounter
        // between two actual settlements starts negotiations.
        if (_sites.GetValueOrDefault(first.Village.FoundingSite) != first.Village
            || _sites.GetValueOrDefault(second.Village.FoundingSite) != second.Village
            || !first.Motion.Search(avoidDanger: false).Within(6).Contains(second.Motion.Tile))
            return;
        first.Skills.Practice(HumanSkill.Diplomacy, first.Attributes);
        second.Skills.Practice(HumanSkill.Diplomacy, second.Attributes);
        _meetings.Add((first, second));
    }

    internal void Advance(HumanEnvironment world, HumanFamilies families, double now)
    {
        if (now < _nextScan)
            return;
        _nextScan = now + 0.5;
        var humans = world.Humans.Where(human => human.Death == HumanDeath.None).ToArray();
        // Finish all social scans before changing memberships, visits or building ownership.
        foreach (var (first, second) in _meetings)
            if (first.Death == HumanDeath.None && second.Death == HumanDeath.None
                && first.Village is { } a && second.Village is { } b && a != b)
                TryMerge(world, humans, a, b, now);
        _meetings.Clear();
        bool exchange = families.ExchangeEnabled;
        if (exchange)
            _exchange.Advance(world, humans, now);
        foreach (var human in humans)
        {
            if (human.Life.Stage == HumanStage.Child || human.GuestVisit != null || now < human.NextExchange)
                continue;
            if (human.Village is { } own)
            {
                if (own.DistanceToStorage(human) <= 24 || !_lastNearStockpile.ContainsKey(human))
                    _lastNearStockpile[human] = now;
                if (now - _lastNearStockpile[human] >= 45 && (!exchange || !HumanExchange.HasHousehold(human, humans)))
                {
                    human.Village = null;
                    _lastNearStockpile.Remove(human);
                    continue;
                }
            }
            if (!CanAssociate(human))
                continue;
            if (human.Life.SeekingFamily && human.Life.Stage == HumanStage.Adult)
            {
                world.FindNearby(human.Motion.Position, JoinRange, _neighbors);
                // Check the immutable pair criteria before scanning households.
                // Resolving a child's guardian can itself scan the entire village.
                bool? committed = null;
                var partner = _neighbors.Where(other => other.Life.Stage == HumanStage.Adult && CanAssociate(other)
                    && other.GuestVisit == null && other.NextExchange <= now
                    && families.CanStartFamily(human, other)
                    && (!exchange || (!(committed ??= HumanExchange.HasHousehold(human, humans))
                        && !HumanExchange.HasHousehold(other, humans))))
                    .MinBy(other => Distance(human, other));
                if (partner != null && TrySettle(world, humans, human, partner, independent: true))
                {
                    human.Life.SeekingFamily = partner.Life.SeekingFamily = false;
                    continue;
                }
            }
            Associate(world, humans, human, now);
        }
        if (world.BuildingSiteOpen != null)
            PlanConstruction(world, humans);
        _inhabited.Clear();
        foreach (var human in humans)
            if (human.Village != null)
                _inhabited.Add(human.Village);
    }

    private void TryMerge(HumanEnvironment world, HumanAgent[] humans, HumanVillage a, HumanVillage b, double now)
    {
        var left = humans.Where(h => h.Village == a).ToArray();
        var right = humans.Where(h => h.Village == b).ToArray();
        a.UpdatePriority(left, now);
        b.UpdatePriority(right, now);
        if (a.Leader is not { } first || b.Leader is not { } second)
            return;
        HumanAgent[] residents = [.. left, .. right];
        var elected = ElectLeader(a, b, residents);
        first.Skills.Practice(HumanSkill.Diplomacy, first.Attributes);
        second.Skills.Practice(HumanSkill.Diplomacy, second.Attributes);

        // Keep the most developed hall regardless of which candidate wins.
        int HallRank(HumanVillage village) => village.TownHall?.Tier ?? -1;
        if (HallRank(b) > HallRank(a) || (HallRank(b) == HallRank(a) && elected == second))
            (a, b) = (b, a);
        _sites.Remove(b.FoundingSite);
        if (b.TownHall is { Complete: false } unfinished)
            _buildingSites.Remove(unfinished.Access);
        _buildingSites.Add(b.Stockpile);
        a.Absorb(b, elected, now);
        Layout.Merge(world, b, a);
        foreach (var member in residents)
        {
            var home = member.Home;
            member.Village = a;
            member.Home = home;
            _lastNearStockpile[member] = now;
        }
        a.UpdatePriority(residents, now);
        world.RecordFamilyEvent?.Invoke("Merger", elected, elected == first ? second : first);
    }

    private static HumanAgent ElectLeader(HumanVillage a, HumanVillage b, HumanAgent[] residents)
    {
        // The two incumbents each vote for themselves. Other adults and elders
        // weigh personal trust, local ties, leadership performance and diplomacy.
        int margin = 0;
        foreach (var voter in residents)
        {
            if (voter.Life.Stage == HumanStage.Child)
                continue;
            if (voter == a.Leader || voter == b.Leader)
            {
                margin += voter == a.Leader ? 1 : -1;
                continue;
            }
            int vote = Support(voter, a).CompareTo(Support(voter, b));
            margin += vote != 0 ? vote : voter.Village == a ? 1 : -1;
        }
        if (margin != 0)
            return margin > 0 ? a.Leader : b.Leader;
        int skill = a.Leader.Skills[HumanSkill.Diplomacy].CompareTo(b.Leader.Skills[HumanSkill.Diplomacy]);
        if (skill != 0)
            return skill > 0 ? a.Leader : b.Leader;
        if (a.LeaderScore != b.LeaderScore)
            return a.LeaderScore > b.LeaderScore ? a.Leader : b.Leader;
        return a.Leader.Id < b.Leader.Id ? a.Leader : b.Leader;

        static double Support(HumanAgent voter, HumanVillage village) =>
            voter.AffinityWith(village.Leader) + (voter.Village == village ? 0.1 : 0)
            + 0.5 * village.LeaderScore + 0.005 * village.Leader.Skills[HumanSkill.Diplomacy];
    }

    private void PlanConstruction(HumanEnvironment world, HumanAgent[] humans)
    {
        foreach (var residents in humans.Where(human => human.Village != null).GroupBy(human => human.Village))
        {
            var village = residents.Key;
            int count = residents.Count();
            if (!world.PriorDistrictRules)
                village.ExpandBoundary(count);
            Layout.EnsureHub(world, village);
            if (world.LocalHousing)
                village.ScheduleHomes(world);
            if (village.Pending != null)
                continue;
            if (village.Beds - count < HumanFamilies.MaxBirthSize)
                TryOpenDistrict(world, village, count);
            if (village.PlanLoft(count))
                continue;
            // Once residents have beds, let a reserve project create demand for
            // missing materials instead of waiting for an accidental surplus.
            bool requestMaterials = world.LocalHousing && village.Beds > count;
            bool forFamily = !world.LegacyHousing && village.CanExpandForFamily(count, requestMaterials)
                && residents.Any(h => h.Female && h.Life.Stage == HumanStage.Adult)
                && residents.Any(h => !h.Female && h.Life.Stage == HumanStage.Adult);
            if (!forFamily && village.PlanUpgrade())
                continue;
            bool needsTownHall = village.TownHall == null;
            // Experimental reserve policy. A shortage must never block a home
            // for existing residents who do not have a completed bed.
            if (!needsTownHall && !village.CanExpandAtOccupancy(count, world.HousingReserve))
                continue;
            if (needsTownHall ? !village.CanPlanTownHall : !village.CanPlanShelter(count, forFamily, requestMaterials))
                continue;
            var adult = residents.FirstOrDefault(human => human.Life.Stage == HumanStage.Adult
                && CanJoin(human, village));
            if (adult == null)
                continue;
            var routes = Layout.FindRoutes(world, village);
            if (Layout.FindLot(world, village, routes, house: !needsTownHall) is not { } lot)
            {
                if (!needsTownHall && TryOpenDistrict(world, village, count, routes))
                    continue;
                // A cramped site can still increase capacity by upgrading existing buildings.
                if (forFamily)
                    village.PlanUpgrade();
                continue;
            }
            bool planned = needsTownHall ? village.PlanTownHall(lot.Access)
                : village.PlanShelter(lot.Access, count, forFamily, requestMaterials);
            if (!planned)
                continue;
            _buildingSites.Add(lot.Access);
            if (lot.ClearTree)
                village.Clearing.Add(lot.Access, (HumanResource.Tree, 2));
            if (!needsTownHall)
                Layout.Connect(village, routes, lot.RoadEnd, lot.Access);
        }
    }

    private bool TryOpenDistrict(HumanEnvironment world, HumanVillage village, int residents,
        VillageLayout.Routes blockedRoutes = null)
    {
        // Merged settlements already provide additional centers. A village that
        // cannot site a house may open its next district at half the usual size.
        int perDistrict = blockedRoutes == null ? 100 : 50;
        if (world.PriorDistrictRules || village.TownHall is not { Complete: true }
            || residents < perDistrict * (village.Depots.Count + 1) || world.Time < village.NextDistrictSearch)
            return false;

        village.NextDistrictSearch = world.Time + 12;
        var routes = blockedRoutes ?? Layout.FindRoutes(world, village);
        if (Layout.FindDistrict(world, village, routes) is not { } center)
            return false;

        // Connect before registering the depot as a new road root.
        Layout.Connect(village, routes, center);
        _buildingSites.Add(center);
        village.AddDistrict(center);
        return true;
    }

    private void Associate(HumanEnvironment world, HumanAgent[] humans, HumanAgent human, double now)
    {
        var current = human.Village;
        // Settled adults can switch villages only through a checked move.
        if (current != null && world.Families.ExchangeEnabled)
            return;
        int members = current == null ? 0 : humans.Count(other => other.Village == current);
        if (current != null && (current.IndependentFamily || members > 2
            || human.Life.Stage != HumanStage.Adult || !double.IsNegativeInfinity(human.LastBirth)
            || current.TownHall != null))
            return;
        HumanAgent founder = null;
        world.FindNearby(human.Motion.Position, 4, _neighbors);
        foreach (var other in _neighbors)
        {
            if (other == human || other.Life.Stage == HumanStage.Child || !CanAssociate(other)
                || human.GreetingsWith(other) < 2)
                continue;
            if (other.Village is not { } group)
            {
                founder ??= other;
                continue;
            }
            if (group == current || (current != null
                && (group.Beds == 0 || humans.Count(member => member.Village == group) < members))
                || !CanJoin(human, group))
                continue;
            human.Village = group;
            _lastNearStockpile[human] = now;
            return;
        }
        if (current == null && founder != null)
            TrySettle(world, humans, human, founder, independent: false);
    }

    private bool TrySettle(HumanEnvironment world, HumanAgent[] members, HumanAgent first, HumanAgent second, bool independent)
    {
        // A pair can join together without meeting a resident. Don't transfer existing
        // residents between villages or replace an occupied village's founding couple.
        var group = Villages.Where(village => (first.Village == null || first.Village == village)
            && (second.Village == null || second.Village == village)
            && CanJoin(first, village) && CanJoin(second, village))
            .MinBy(village => village.DistanceToStorage(first) + village.DistanceToStorage(second));
        if (group == null)
        {
            if (FindFoundingSite(world, first, second) is not { } site)
                return false;
            group = new HumanVillage(site, legacyWork: !world.UseVillageJobs, environment: world);
            _sites.Add(site, group);
        }
        else if (members.Any(member => member.Village == group))
        {
            first.Village = second.Village = group;
            return true;
        }

        // New or abandoned settlement.
        group.IndependentFamily = independent;
        group.FoundingCouple = independent ? (first, second) : null;
        first.Village = second.Village = group;
        _lastNearStockpile.Remove(first);
        _lastNearStockpile.Remove(second);
        world.RecordFamilyEvent?.Invoke(independent ? "Independent" : "Settlement", first, second);
        return true;
    }

    private Vector2I? FindFoundingSite(HumanEnvironment world, HumanAgent first, HumanAgent second)
    {
        var companion = second.Motion.Search().Within(JoinRange).ToArray().ToHashSet();
        var middle = first.Motion.Position.Lerp(second.Motion.Position, 0.5f);
        Vector2I? best = null;
        double bestCost = double.PositiveInfinity;
        foreach (var cell in first.Motion.Search().Within(4)[1..])
        {
            if (!companion.Contains(cell) || world.HasTraffic(cell, first) || cell == first.Motion.Tile
                || _buildingSites.Contains(cell) || Layout.IsRoad(cell) || !VillageLayout.HasRoomForHub(cell, Villages)
                || world.IsAgriculturalSite(cell) || VillageLayout.HasNeighbor(cell, world.IsAgriculturalSite) || !world.SiteOpen(cell, null)
                || !world.StockpileSiteOpen(cell))
                continue;
            double cost = HumanMotion.Anchor(cell).DistanceTo(middle) + SupplyCost(world, first, cell);
            if (cost >= bestCost)
                continue;
            best = cell;
            bestCost = cost;
        }
        return best;
    }

    private static double SupplyCost(HumanEnvironment world, HumanAgent human, Vector2I site)
    {
        var search = human.Motion.SearchFrom(site);
        int first = 1;
        for (int steps = 1; steps <= 18; steps++)
        {
            var cells = search.Within(steps);
            if (cells.Length == first)
                break;
            foreach (var cell in cells[first..])
                if (world.HasResource(HumanResource.Food, cell))
                    return 0.55 * steps;
            first = cells.Length;
        }
        return 0.55 * (18 + 4);
    }

    private static bool CanAssociate(HumanAgent human) => !human.HasThreat && human.Needs.Fatigue < 0.8;
    private static bool CanJoin(HumanAgent human, HumanVillage group)
    {
        // A hall can be built on the opposite edge of the original settlement.
        // Allow a longer walk for a person already inside its building radius.
        int range = JoinRange;
        if (group.DistanceToStorage(human) > JoinRange)
        {
            if (group.DistanceSquaredToCenter(human.Motion.Tile) > group.Radius * group.Radius)
                return false;
            range = 2 * group.Radius;
        }
        var reachable = human.Motion.Search().Within(range);
        if (reachable.Contains(group.Stockpile))
            return true;
        foreach (var depot in group.Depots)
            if (reachable.Contains(depot))
                return true;
        return false;
    }
    private static double Distance(HumanAgent first, HumanAgent second) =>
        first.Motion.Position.DistanceTo(second.Motion.Position);
}
