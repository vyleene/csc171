using System;
using System.Collections.Generic;
using Godot;
using Kinfield.People;

namespace Kinfield.Structures;

internal sealed class VillageLayout
{
    // Keep cardinal order in sync with the path and farm edge masks.
    internal static readonly Vector2I[] Sides = [Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left];
    internal const int Radius = 10;
    private const int HubSpacing = 2 * Radius;
    // Leave space for full-size roofs and a street in front of each row.
    private const int HouseSpacing = 3;
    private static int RowSpacing(HumanVillage village) => village.Radius > Radius ? 3 : 4;
    private readonly Dictionary<Vector2I, HumanVillage> _roads = [];
    private readonly Dictionary<Vector2I, int> _links = [];

    internal IReadOnlyDictionary<Vector2I, HumanVillage> Roads => _roads;
    internal int Revision { get; private set; }
    internal bool IsRoad(Vector2I tile) => _roads.ContainsKey(tile);
    internal int PathMask(Vector2I tile) => _links.GetValueOrDefault(tile);

    internal static bool HasRoomForHub(Vector2I tile, IEnumerable<HumanVillage> villages, HumanVillage owner = null)
    {
        // Roads and farms stay centered on the founding site even after the hall opens.
        // Reserve a planned hall immediately so simultaneous projects cannot crowd it.
        foreach (var village in villages)
        {
            if (village == owner)
                continue;
            if (village.DistanceSquaredToCenter(tile) < HubSpacing * HubSpacing
                || (village.TownHall is { } hall && (tile - hall.Access).LengthSquared() < HubSpacing * HubSpacing))
                return false;
            foreach (var depot in village.Depots)
                if ((tile - depot).LengthSquared() < HubSpacing * HubSpacing)
                    return false;
        }
        return true;
    }

    internal void Merge(HumanEnvironment world, HumanVillage from, HumanVillage to)
    {
        foreach (var (tile, owner) in _roads)
            if (owner == from)
                _roads[tile] = to;
        foreach (var field in world.Farms.Fields)
            if (field.Village == from)
                field.Village = to;
        EnsureHub(world, to);
    }

    internal static bool HasNeighbor(Vector2I tile, Func<Vector2I, bool> test)
    {
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
                if ((x != 0 || y != 0) && test(tile + new Vector2I(x, y)))
                    return true;
        return false;
    }

    internal void EnsureHub(HumanEnvironment world, HumanVillage village)
    {
        if (village.TownHall is not { Complete: true } hall)
            return;
        bool added = _roads.TryAdd(hall.Access, village);
        if (added)
            OpenHallEntrance(world, village, hall.Access);
        foreach (var depot in village.Depots)
            added |= _roads.TryAdd(depot, village);
        if (!added)
            return;
        Revision++;

        // Fields can sustain a village before it has a permanent road hub.
        // Connect each existing field once, after the hall opens.
        foreach (var field in world.Farms.Fields)
        {
            if (field.Village != village || field.Connected)
                continue;
            var routes = FindRoutes(world, village);
            (Vector2I Road, Vector2I Plot)? entrance = null;
            int shortest = int.MaxValue;
            for (int y = field.Bounds.Position.Y; y < field.Bounds.End.Y; y++)
                for (int x = field.Bounds.Position.X; x < field.Bounds.End.X; x++)
                {
                    var tile = new Vector2I(x, y);
                    if (!world.Farms.Plots.TryGetValue(tile, out var plot) || plot.Field != field)
                        continue;
                    foreach (var side in Sides)
                    {
                        var next = tile + side;
                        if (routes.Cells.TryGetValue(next, out var route) && route.Steps < shortest)
                        {
                            entrance = (next, tile);
                            shortest = route.Steps;
                        }
                    }
                }
            if (entrance is { } gate)
                ConnectField(world, village, routes, gate.Road, gate.Plot);
        }
    }

    private void OpenHallEntrance(HumanEnvironment world, HumanVillage village, Vector2I hall)
    {
        // The doors face south. Start a short cross street there when terrain permits.
        var front = hall + Vector2I.Down;
        if (!Extend(hall, front))
            return;
        Extend(front, front + Vector2I.Left);
        Extend(front, front + Vector2I.Right);

        bool Extend(Vector2I from, Vector2I tile)
        {
            if (village.DistanceSquaredToCenter(tile) > village.Radius * village.Radius || !world.Walkable(tile)
                || world.IsVillageSite(tile) || world.IsAgriculturalSite(tile) || !world.SiteOpen(tile, null)
                || !_roads.TryAdd(tile, village))
                return false;
            Link(from, tile);
            return true;
        }
    }

    internal bool IsDecorativeTree(HumanEnvironment world, Vector2I tile)
    {
        foreach (var side in Sides)
            if (IsRoad(tile + side) || world.IsVillageSite(tile + side))
                return true;
        return false;
    }

    internal readonly record struct Lot(Vector2I Access, Vector2I RoadEnd, bool ClearTree);

    internal Vector2I? FindDistrict(HumanEnvironment world, HumanVillage village, Routes routes)
    {
        Vector2I? best = null;
        int bestScore = int.MinValue;
        foreach (var (tile, route) in routes.Cells)
        {
            // Only use connected ground near the edge of an existing district.
            int distance = village.DistanceSquaredToCenter(tile);
            if (route.Steps == 0 || distance < 9 * 9 || world.HasTraffic(tile)
                || !world.SiteOpen(tile, null) || !world.StockpileSiteOpen(tile)
                || HasNeighbor(tile, world.IsAgriculturalSite) || HasNeighbor(tile, world.IsVillageSite)
                || !HasRoomForHub(tile, world.Villages, village))
                continue;

            // Prefer short roads with space to extend streets outwards.
            int open = 0;
            foreach (var side in Sides)
            {
                var next = tile + side;
                if (world.Walkable(next) && !world.IsAgriculturalSite(next)
                    && village.DistanceSquaredToCenter(next) > distance)
                    open++;
            }
            int score = distance + 20 * open - 3 * route.Steps;
            if (open == 0 || score <= bestScore || !village.HasLocalBuilder(world, tile, false))
                continue;
            best = tile;
            bestScore = score;
        }
        return best;
    }

    private static bool TooCloseToBuilding(HumanEnvironment world, HumanVillage village, Vector2I tile)
    {
        if (village.Radius == Radius)
            return HasNeighbor(tile, world.IsVillageSite);
        // Houses may share corners. Keep the buffer around other structures.
        for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            var neighbor = tile + new Vector2I(x, y);
            if (!world.IsVillageSite(neighbor)) continue;
            if (x == 0 || y == 0 || !village.Homes.Exists(h => h.Access == neighbor))
                return true;
        }
        return false;
    }

    internal Lot? FindLot(HumanEnvironment world, HumanVillage village, Routes routes, bool house)
    {
        // A merged village may span several streets far apart. Prefer expanding
        // near residents who still need beds, even if another road is shorter.
        Dictionary<Vector2I, int> demand = [];
        int peakDemand = 0;
        if (house && village.Depots.Count > 0)
            foreach (var resident in world.Humans)
                if (resident.Death == HumanDeath.None && resident.Village == village && resident.Home == null)
                {
                    var hub = village.NearestStorage(resident);
                    demand[hub] = demand.GetValueOrDefault(hub) + 1;
                    peakDemand = Math.Max(peakDemand, demand[hub]);
                }
        Lot? best = null;
        double bestScore = double.PositiveInfinity;
        foreach (var (stand, route) in routes.Cells)
        {
            if (route.Steps > 0 && world.BuildingSiteOpen(stand))
            {
                var front = stand + Vector2I.Down;
                // A house must never cut off its own approach. A side entrance is
                // still usable if the path to the front runs through the lot.
                var entrance = house && routes.ReachesWithout(front, stand) ? front : route.Parent;
                Consider(new(stand, entrance, false), routes.Cells[entrance].Steps + 1);
            }
            foreach (var side in Sides)
            {
                var tree = stand + side;
                if (world.HasResource(HumanResource.Tree, tree) && routes.ReachesWithout(stand, tree))
                    Consider(new(tree, stand, true), route.Steps + 1);
            }
        }
        return best;

        void Consider(Lot lot, int steps)
        {
            var tile = lot.Access;
            int radiusSquared = house ? village.DistanceSquaredToCenter(tile) : (tile - village.FoundingSite).LengthSquared();
            if (radiusSquared > village.Radius * village.Radius || IsRoad(tile) || world.IsVillageSite(tile)
                || world.IsAgriculturalSite(tile) || !world.SiteOpen(tile, null) || world.HasTraffic(tile))
                return;
            // Leave a grass strip around fields and room between larger house sprites.
            if (HasNeighbor(tile, world.IsAgriculturalSite)
                || (house ? TooCloseToBuilding(world, village, tile) : !HasRoomForHub(tile, world.Villages, village)))
                return;
            var hub = village.NearestStorage(HumanMotion.Anchor(tile));
            double score = house ? HouseCost(village, lot, tile - hub, steps) : HallCost(world, routes, tile, steps);
            if (peakDemand > 0)
                score += 5.0 * (peakDemand - demand.GetValueOrDefault(hub)) / peakDemand;
            if (lot.ClearTree)
                score += 5;
            if (score >= bestScore)
                return;
            // Road searches start at every depot, even ones with no workers.
            // Require an actual approach from a resident in this neighborhood.
            if (house && world.LocalHousing && !village.HasLocalBuilder(world, tile, lot.ClearTree))
                return;
            bestScore = score;
            best = lot;
        }
    }

    private static double HallCost(HumanEnvironment world, Routes routes, Vector2I tile, int steps)
    {
        // Check for room to start a street and build on both sides of the hall.
        var front = tile + Vector2I.Down;
        double cost = steps + (routes.Reaches(front) ? 0 : 4);
        for (int direction = -1; direction <= 1; direction += 2)
        {
            var side = Vector2I.Right * direction;
            if (!routes.Reaches(front + side))
                cost += 1.5;
            var neighbor = tile + side * HouseSpacing;
            if (!routes.Reaches(neighbor) || !world.BuildingSiteOpen(neighbor)
                || HasNeighbor(neighbor, world.IsAgriculturalSite))
                cost += 1;
        }
        return cost;
    }

    // Prefer the outer part of the nearest neighborhood, with room for
    // houses beside the hub. Poor terrain can still force a closer field.
    internal static double AgricultureCost(HumanVillage village, Vector2I tile, bool pasture)
    {
        var offset = tile - village.NearestStorage(HumanMotion.Anchor(tile));
        // A seed can expand outward. A 3x3 pasture needs its entire footprint now.
        double distance = offset.Length();
        return Math.Abs(distance - Math.Clamp(distance, pasture ? 7 : 5, 7)) * 0.65 + (offset.X == 0 ? 1 : 0);
    }

    private static double HouseCost(HumanVillage village, Lot lot, Vector2I offset, int steps)
    {
        int spacing = village.Radius > Radius ? 2 : HouseSpacing;
        double distance = offset.Length();
        // Long extensions cost more once they start consuming the farming fringe.
        double cost = steps * 0.45 + distance * 0.7 + Math.Max(0, distance - 7);
        if (lot.RoadEnd != lot.Access + Vector2I.Down)
            cost += 3;
        if (offset.LengthSquared() < spacing * spacing)
            cost += 4;
        // Keep the central lane open and extend a row before starting a new one.
        if (offset.X == 0)
            cost += 6;
        else if (offset.X % spacing != 0)
            cost += 1.8;
        if (offset.Y % RowSpacing(village) != 0)
            cost += 2.4;
        foreach (var home in village.Homes)
        {
            var gap = (home.Access - lot.Access).Abs();
            if (gap.LengthSquared() < spacing * spacing)
                cost += 3;
            else if (gap.Y == 0 && gap.X == spacing)
                cost -= 1;
        }
        return cost;
    }

    internal Routes FindRoutes(HumanEnvironment world, HumanVillage village)
    {
        var routes = new Routes();
        PriorityQueue<Vector2I, (int Cost, int Order)> frontier = new();
        AddRoot(village.Stockpile);
        foreach (var depot in village.Depots)
            AddRoot(depot);
        foreach (var (tile, owner) in _roads)
            if (owner == village && !world.IsVillageSite(tile) && world.Walkable(tile))
                AddRoot(tile);
        while (frontier.TryDequeue(out var from, out var priority))
        {
            int steps = routes.Cells[from].Steps + 1;
            foreach (var side in Sides)
            {
                var tile = from + side;
                if (village.DistanceSquaredToCenter(tile) > village.Radius * village.Radius || routes.Cells.ContainsKey(tile)
                    || world.IsVillageSite(tile) || world.IsAgriculturalSite(tile) || IsRoad(tile) || !world.Walkable(tile))
                    continue;
                routes.Cells.Add(tile, (from, steps));
                // Cost depends only on the tile being entered, so the first
                // expansion to reach it is cheapest. Break ties in discovery order.
                int cost = 1;
                if (village.TownHall is { Complete: true })
                {
                    var offset = tile - village.NearestStorage(HumanMotion.Anchor(tile));
                    if (offset.X != 0 && (offset.Y - 1) % RowSpacing(village) != 0)
                        cost = 4;
                }
                frontier.Enqueue(tile, (priority.Cost + cost, routes.Cells.Count));
            }
        }
        return routes;

        void AddRoot(Vector2I tile)
        {
            if (routes.Cells.TryAdd(tile, (tile, 0)))
                frontier.Enqueue(tile, (0, routes.Cells.Count));
        }
    }

    internal void Connect(HumanVillage village, Routes routes, Vector2I end, Vector2I? entrance = null)
    {
        if (entrance is { } lot)
        {
            _roads.Add(lot, village);
            Link(end, lot);
        }
        while (routes.Cells[end].Steps > 0)
        {
            _roads.Add(end, village);
            var parent = routes.Cells[end].Parent;
            Link(end, parent);
            end = parent;
        }
        Revision++;
    }

    internal void ConnectField(HumanEnvironment world, HumanVillage village, Routes routes, Vector2I road, Vector2I plot)
    {
        Connect(village, routes, road);
        int side = Array.IndexOf(Sides, plot - road);
        _links[road] = PathMask(road) | (1 << side);
        world.Farms.SetGate(plot, 1 << ((side + 2) % Sides.Length));
    }

    internal void ConnectPasture(HumanEnvironment world, HumanVillage village, Vector2I gate)
    {
        if (village.TownHall is not { Complete: true })
            return;
        var routes = FindRoutes(world, village);
        if (!routes.Reaches(gate) || world.IsVillageSite(gate))
            return;
        Connect(village, routes, gate);
        _links[gate] = PathMask(gate) | 1; // North to the gate on the south fence.
    }

    private void Link(Vector2I from, Vector2I to)
    {
        int side = Array.IndexOf(Sides, to - from);
        _links[from] = PathMask(from) | (1 << side);
        _links[to] = PathMask(to) | (1 << ((side + 2) % Sides.Length));
    }

    internal sealed class Routes
    {
        internal Dictionary<Vector2I, (Vector2I Parent, int Steps)> Cells { get; } = [];
        internal bool Reaches(Vector2I tile) => Cells.ContainsKey(tile);

        internal bool ReachesWithout(Vector2I tile, Vector2I blocked)
        {
            while (tile != blocked && Cells.TryGetValue(tile, out var route))
            {
                if (route.Steps == 0)
                    return true;
                tile = route.Parent;
            }
            return false;
        }
    }
}
