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
    internal bool NearVillage(Vector2I tile, bool coreOnly = false)
    {
        // Every founding center survives mergers. Include the outer fields
        // and a sight radius beyond them so residents can work at the edge.
        foreach (var village in _inhabited)
        {
            // Wolves venture into outer fields, but the inhabited core remains a refuge.
            float radius = coreOnly ? 4 : village.Radius + HumanEnvironment.ThreatSightRadius + 1;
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
        _meetings.Add((first, second));
    }

    internal void Advance(HumanEnvironment world, HumanFamilies families, double now)
    {
        if (now < _nextScan)
            return;
        _nextScan = now + 0.5;
        var humans = world.Living.ToArray();
        // Finish all social scans before changing memberships, visits or building ownership.
        foreach (var (first, second) in _meetings)
            if (first.Death == HumanDeath.None && second.Death == HumanDeath.None
                && first.Village is { } a && second.Village is { } b && a != b)
                TryMerge(world, humans, a, b, now);
        _meetings.Clear();
        _exchange.Advance(world, humans, now);

        HashSet<HumanAgent> caregivers = null;
        foreach (var human in humans)
        {
            if (human.Life.Stage == HumanStage.Child || human.GuestVisit != null || now < human.NextExchange)
                continue;
            if (human.Village is { } own)
            {
                if (human.Memory.Away || own.DistanceToStorage(human) <= 24 || !_lastNearStockpile.ContainsKey(human))
                    _lastNearStockpile[human] = now;
                if (now - _lastNearStockpile[human] >= 45 && !HumanExchange.HasHousehold(human, humans))
                {
                    human.Village = null;
                    caregivers = null;
                    _lastNearStockpile.Remove(human);
                    continue;
                }
            }
            if (!CanAssociate(human))
                continue;
            if (human.Life.SeekingFamily && human.Life.Stage == HumanStage.Adult)
            {
                var partner = FindPartner(world, families, humans, human, now, ref caregivers);
                if (partner != null && TrySettle(world, humans, human, partner, independent: true))
                {
                    human.PairWith(partner);
                    caregivers = null;
                    human.Life.SeekingFamily = partner.Life.SeekingFamily = false;
                    continue;
                }
            }
            if (human.Village == null)
            {
                Associate(world, humans, human, now);
                if (human.Village != null) caregivers = null;
            }
        }
        if (world.BuildingSiteOpen != null)
            PlanConstruction(world, humans);
        _inhabited.Clear();
        foreach (var human in humans)
            if (human.Village != null)
                _inhabited.Add(human.Village);
    }

    private HumanAgent FindPartner(HumanEnvironment world, HumanFamilies families, HumanAgent[] humans,
        HumanAgent human, double now, ref HashSet<HumanAgent> caregivers)
    {
        // Break distance ties by ID instead of sorting the entire neighborhood.
        world.FindNearby(human.Motion.Position, JoinRange, _neighbors, ordered: false);
        HumanAgent best = null;
        double nearest = double.PositiveInfinity;
        bool checkedHousehold = false;
        foreach (var other in _neighbors)
        {
            if (!other.Life.SeekingFamily || other.Life.Stage != HumanStage.Adult || !CanAssociate(other)
                || other.GuestVisit != null || other.NextExchange > now || !families.CanStartFamily(human, other))
                continue;
            caregivers ??= HumanExchange.Caregivers(humans);
            if (!checkedHousehold && HumanExchange.HasHousehold(human, humans, caregivers)) return null;
            checkedHousehold = true;
            double distance = Distance(human, other);
            if (distance > nearest || (best != null && distance == nearest && other.Id > best.Id)
                || HumanExchange.HasHousehold(other, humans, caregivers))
                continue;
            best = other;
            nearest = distance;
        }
        return best;
    }

    private void TryMerge(HumanEnvironment world, HumanAgent[] humans, HumanVillage a, HumanVillage b, double now)
    {
        var left = humans.Where(h => h.Village == a).ToArray();
        var right = humans.Where(h => h.Village == b).ToArray();
        a.UpdatePriority(left, now);
        b.UpdatePriority(right, now);
        if (a.Leader == null || b.Leader is not { } second)
            return;
        HumanAgent[] residents = [.. left, .. right];
        var elected = ElectLeader(a, b, residents);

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
    }

    private static HumanAgent ElectLeader(HumanVillage a, HumanVillage b, HumanAgent[] residents)
    {
        // The two incumbents each vote for themselves. Other adults and elders
        // weigh personal trust, local ties, leadership performance and sociability.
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
        int social = a.Leader.Attributes.Sociability.CompareTo(b.Leader.Attributes.Sociability);
        if (social != 0)
            return social > 0 ? a.Leader : b.Leader;
        if (a.LeaderScore != b.LeaderScore)
            return a.LeaderScore > b.LeaderScore ? a.Leader : b.Leader;
        return a.Leader.Id < b.Leader.Id ? a.Leader : b.Leader;

        static double Support(HumanAgent voter, HumanVillage village) =>
            voter.AffinityWith(village.Leader) + (voter.Village == village ? 0.1 : 0)
            + 0.5 * village.LeaderScore + 0.005 * village.Leader.Attributes.Sociability;
    }

    private void PlanConstruction(HumanEnvironment world, HumanAgent[] humans)
    {
        foreach (var residents in humans.Where(human => human.Village != null).GroupBy(human => human.Village))
        {
            var village = residents.Key;
            int count = residents.Count();
            village.ExpandBoundary(count);

            Layout.EnsureHub(world, village);
            village.ScheduleHomes(world);

            if (village.Pending != null)
                continue;
            if (village.Beds - count < HumanFamilies.MaxBirthSize)
                TryOpenDistrict(world, village, count);
            bool needsSmithy = village.CanPlanSmithy;
            if (!needsSmithy && village.PlanLoft(count))
                continue;
            // Once residents have beds, let a reserve project create demand for
            // missing materials instead of waiting for an accidental surplus.
            bool requestMaterials = village.Beds > count;
            bool forFamily = village.CanExpandForFamily(count, requestMaterials)
                && residents.Any(h => h.Female && h.Life.Stage == HumanStage.Adult)
                && residents.Any(h => !h.Female && h.Life.Stage == HumanStage.Adult);
            if (!needsSmithy && !forFamily && village.PlanUpgrade())
                continue;
            bool needsTownHall = village.TownHall == null;

            if (needsTownHall ? !village.CanPlanTownHall : !needsSmithy && !village.CanPlanShelter(count, forFamily, requestMaterials))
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
                : needsSmithy ? village.PlanSmithy(lot.Access)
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
        if (village.TownHall is not { Complete: true }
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
            if (!CanJoin(human, group))
                continue;
            human.Village = group;
            _lastNearStockpile[human] = now;
            return;
        }
        if (founder != null)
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
            group = new HumanVillage(site) { NextTreePlanting = world.Time + HumanVillage.PlantingInterval };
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
        return human.CanReachStorage(group, range);
    }
    private static double Distance(HumanAgent first, HumanAgent second) =>
        first.Motion.Position.DistanceTo(second.Motion.Position);
}
