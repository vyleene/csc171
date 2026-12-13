using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Structures;

namespace Kinfield.People;

internal sealed class HumanGroups
{
    private readonly Dictionary<HumanAgent, double> _lastNearStockpile = [];
    private readonly Dictionary<Vector2I, HumanVillage> _sites = [];
    private readonly HashSet<Vector2I> _buildingSites = [];
    private readonly List<HumanAgent> _neighbors = [];
    private double _nextScan;
    private readonly HumanExchange _exchange = new();

    internal IEnumerable<HumanVillage> Villages => _sites.Values;
    internal VillageLayout Layout { get; } = new();
    internal bool IsVillageSite(Vector2I cell) => _buildingSites.Contains(cell)
        || (_sites.TryGetValue(cell, out var village) && village.Stockpile == cell);

    internal void Advance(HumanEnvironment world, HumanFamilies families, double now)
    {
        if (now < _nextScan)
            return;
        _nextScan = now + 0.5;
        var humans = world.Humans.Where(human => human.Death == HumanDeath.None).ToArray();
        bool exchange = families.ExchangeEnabled;
        if (exchange)
            _exchange.Advance(world, humans, now);
        foreach (var human in humans)
        {
            if (human.Life.Stage == HumanStage.Child || human.GuestVisit != null || now < human.NextExchange)
                continue;
            if (human.Village is { } own)
            {
                if (DistanceToStockpile(human, own) <= 24 || !_lastNearStockpile.ContainsKey(human))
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
                world.FindNearby(human.Motion.Position, 12, _neighbors);
                var partner = _neighbors.Where(other => other.Life.Stage == HumanStage.Adult && CanAssociate(other)
                    && other.GuestVisit == null && other.NextExchange <= now
                    && (!exchange || (!HumanExchange.HasHousehold(human, humans) && !HumanExchange.HasHousehold(other, humans)))
                    && families.CanStartFamily(human, other))
                    .MinBy(other => Distance(human, other));
                if (partner != null && TryFound(world, humans, human, partner, independent: true))
                {
                    human.Life.SeekingFamily = partner.Life.SeekingFamily = false;
                    continue;
                }
            }
            Associate(world, humans, human, now);
        }
        if (world.BuildingSiteOpen != null)
            PlanConstruction(world, humans);
    }

    private void PlanConstruction(HumanEnvironment world, HumanAgent[] humans)
    {
        foreach (var residents in humans.Where(human => human.Village != null).GroupBy(human => human.Village))
        {
            var village = residents.Key;
            Layout.EnsureHub(world, village);
            if (village.Pending != null)
                continue;
            int count = residents.Count();
            bool forFamily = !world.LegacyHousing && village.CanExpandForFamily(count)
                && residents.Any(h => h.Female && h.Life.Stage == HumanStage.Adult)
                && residents.Any(h => !h.Female && h.Life.Stage == HumanStage.Adult);
            if (!forFamily && village.PlanUpgrade())
                continue;
            bool needsTownHall = village.TownHall == null;
            if (needsTownHall ? !village.CanPlanTownHall : !village.CanPlanShelter(count, forFamily))
                continue;
            var adult = residents.FirstOrDefault(human => human.Life.Stage == HumanStage.Adult
                && CanJoin(human, village));
            if (adult == null)
                continue;
            var routes = Layout.FindRoutes(world, village);
            if (Layout.FindLot(world, village, routes, house: !needsTownHall) is not { } lot)
            {
                // A cramped site can still increase capacity by upgrading existing buildings.
                if (forFamily)
                    village.PlanUpgrade();
                continue;
            }
            bool planned = needsTownHall ? village.PlanTownHall(lot.Access) : village.PlanShelter(lot.Access, count, forFamily);
            if (!planned)
                continue;
            _buildingSites.Add(lot.Access);
            if (lot.ClearTree)
                village.Clearing.Add(lot.Access, (HumanResource.Tree, 2));
            if (!needsTownHall)
                Layout.Connect(village, routes, lot.RoadEnd, clearedLot: lot.ClearTree ? lot.Access : null);
        }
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
            TryFound(world, humans, human, founder, independent: false);
    }

    private bool TryFound(HumanEnvironment world, HumanAgent[] members, HumanAgent first, HumanAgent second, bool independent)
    {
        var companion = second.Motion.Search().Within(12).ToArray().ToHashSet();
        var middle = first.Motion.Position.Lerp(second.Motion.Position, 0.5f);
        var usedSites = members.Where(member => member.Village != null)
            .Select(member => member.Village.Stockpile).ToHashSet();
        Vector2I? best = null;
        double bestCost = double.PositiveInfinity;
        foreach (var cell in first.Motion.Search().Within(4)[1..])
        {
            if (!companion.Contains(cell) || world.HasTraffic(cell, first) || cell == first.Motion.Tile
                || usedSites.Contains(cell) || _buildingSites.Contains(cell) || Layout.IsRoad(cell)
                || (_sites.TryGetValue(cell, out var former) && former.Stockpile != cell)
                || world.IsAgriculturalSite(cell) || VillageLayout.HasNeighbor(cell, world.IsAgriculturalSite) || !world.SiteOpen(cell, null)
                || !world.StockpileSiteOpen(cell))
                continue;
            double cost = _sites.ContainsKey(cell) ? -1
                : HumanMotion.Anchor(cell).DistanceTo(middle) + SupplyCost(world, first, cell);
            if (cost >= bestCost)
                continue;
            best = cell;
            bestCost = cost;
        }
        if (best is not { } site)
            return false;
        if (!_sites.TryGetValue(site, out var group))
            group = new HumanVillage(site);
        group.IndependentFamily = independent;
        if (world.Families.CoordinateVisits)
            group.FoundingCouple = independent ? (first, second) : null;
        _sites[site] = first.Village = second.Village = group;
        _lastNearStockpile.Remove(first);
        _lastNearStockpile.Remove(second);
        world.RecordFamilyEvent?.Invoke(independent ? "Independent" : "Settlement", first, second);
        return true;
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
    private static bool CanJoin(HumanAgent human, HumanVillage group) => DistanceToStockpile(human, group) <= 12
        && human.Motion.Search().Within(12).Contains(group.Stockpile);
    private static double DistanceToStockpile(HumanAgent human, HumanVillage group) =>
        human.Motion.Position.DistanceTo(HumanMotion.Anchor(group.Stockpile));
    private static double Distance(HumanAgent first, HumanAgent second) =>
        first.Motion.Position.DistanceTo(second.Motion.Position);
}
