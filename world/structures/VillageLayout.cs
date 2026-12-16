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
        // Only roads and gates change during this loop. Every new road is
        // already reachable, so the set of traversable cells stays fixed.
        HubRoutes routes = null;
        foreach (var field in world.Farms.Fields)
        {
            if (field.Village != village || field.Connected)
                continue;
            routes ??= new HubRoutes(this, world, village);
            routes.Refresh();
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
                        int steps = routes.StepsTo(next);
                        if (steps < shortest)
                        {
                            entrance = (next, tile);
                            shortest = steps;
                        }
                    }
                }
            if (entrance is { } gate)
                ConnectField(world, village, routes.TakePath(gate.Road), gate.Road, gate.Plot);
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
            foreach (var resident in village.Residents)
                if (resident.Home == null)
                {
                    var hub = village.NearestStorage(resident);
                    demand[hub] = demand.GetValueOrDefault(hub) + 1;
                    peakDemand = Math.Max(peakDemand, demand[hub]);
                }
        Lot? best = null;
        double bestScore = double.PositiveInfinity;
        foreach (var (stand, route) in routes.Cells)
        {
            if (route.Steps > 0)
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
            // BuildingSiteOpen scans animal positions. Only check open-ground
            // contenders that could actually replace the best lot so far.
            if (score >= bestScore || (!lot.ClearTree && !world.BuildingSiteOpen(tile)))
                return;
            // Road searches start at every depot, even ones with no workers.
            // Require an actual approach from a resident in this neighborhood.
            if (house && !village.HasLocalBuilder(world, tile, lot.ClearTree))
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

    private const int OffStreetCost = 4;

    private static int EntryCost(HumanVillage village, Vector2I tile)
    {
        if (village.TownHall is not { Complete: true })
            return 1;
        var offset = tile - village.NearestStorage(HumanMotion.Anchor(tile));
        return offset.X != 0 && (offset.Y - 1) % RowSpacing(village) != 0 ? OffStreetCost : 1;
    }

    private IEnumerable<Vector2I> RoadRoots(HumanEnvironment world, HumanVillage village)
    {
        yield return village.Stockpile;
        foreach (var depot in village.Depots)
            yield return depot;
        foreach (var (tile, owner) in _roads)
            if (owner == village && !world.IsVillageSite(tile) && world.Walkable(tile))
                yield return tile;
    }

    private bool CanRoute(HumanEnvironment world, HumanVillage village, Vector2I tile) =>
        village.DistanceSquaredToCenter(tile) <= village.Radius * village.Radius
        && !world.IsVillageSite(tile) && !world.IsAgriculturalSite(tile) && !IsRoad(tile) && world.Walkable(tile);

    internal Routes FindRoutes(HumanEnvironment world, HumanVillage village)
    {
        var routes = new Routes();
        PriorityQueue<Vector2I, (int Cost, int Order)> frontier = new();
        foreach (var root in RoadRoots(world, village))
            if (routes.Cells.TryAdd(root, (root, 0)))
                frontier.Enqueue(root, (0, routes.Cells.Count));
        while (frontier.TryDequeue(out var from, out var priority))
        {
            int steps = routes.Cells[from].Steps + 1;
            foreach (var side in Sides)
            {
                var tile = from + side;
                if (routes.Cells.ContainsKey(tile) || !CanRoute(world, village, tile))
                    continue;
                routes.Cells.Add(tile, (from, steps));
                // Cost depends only on the tile being entered, so the first
                // expansion to reach it is cheapest. Break ties in discovery order.
                frontier.Enqueue(tile, (priority.Cost + EntryCost(village, tile), routes.Cells.Count));
            }
        }
        return routes;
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

    // One hall opening can connect dozens of fields. Index the reachable area
    // once, then update distances without querying terrain or hashing each edge.
    private sealed class HubRoutes
    {
        private readonly Dictionary<Vector2I, int> _index = [];
        private readonly List<Vector2I> _tiles = [];
        private readonly int[] _neighbors;
        private readonly int[] _cost;
        private readonly int[] _parent;
        private readonly int[] _steps;
        private readonly List<int> _roots = [];
        private readonly Queue<int>[] _buckets = new Queue<int>[OffStreetCost + 1];
        private readonly Routes _path = new();
        private bool _dirty = true;

        internal HubRoutes(VillageLayout layout, HumanEnvironment world, HumanVillage village)
        {
            foreach (var root in layout.RoadRoots(world, village))
            {
                if (!_index.TryAdd(root, _tiles.Count)) continue;
                _roots.Add(_tiles.Count);
                _tiles.Add(root);
            }

            // The growing list doubles as a flood-fill queue. Cache blocked
            // cells as well, so each terrain check runs at most once.
            List<int> neighbors = [];
            for (int i = 0; i < _tiles.Count; i++)
            {
                foreach (var side in Sides)
                {
                    var tile = _tiles[i] + side;
                    if (!_index.TryGetValue(tile, out int next))
                    {
                        next = layout.CanRoute(world, village, tile) ? _tiles.Count : -1;
                        _index.Add(tile, next);
                        if (next >= 0) _tiles.Add(tile);
                    }
                    neighbors.Add(next);
                }
            }
            _neighbors = neighbors.ToArray();
            _cost = new int[_tiles.Count];
            _parent = new int[_tiles.Count];
            _steps = new int[_tiles.Count];
            for (int i = _roots.Count; i < _tiles.Count; i++)
                _cost[i] = EntryCost(village, _tiles[i]);
            for (int i = 0; i < _buckets.Length; i++)
                _buckets[i] = new();
        }

        internal int StepsTo(Vector2I tile) => _index.TryGetValue(tile, out int i) && i >= 0 ? _steps[i] : int.MaxValue;

        internal Routes TakePath(Vector2I end)
        {
            // Connect adds roads from the gate back to the network. Append
            // new roots in that same order to preserve subsequent tie breaks.
            _path.Cells.Clear();
            int i = _index[end];
            while (_steps[i] > 0)
            {
                _path.Cells.Add(_tiles[i], (_tiles[_parent[i]], _steps[i]));
                _roots.Add(i);
                _dirty = true;
                i = _parent[i];
            }
            _path.Cells.Add(_tiles[i], (_tiles[i], 0));
            return _path;
        }

        internal void Refresh()
        {
            if (!_dirty) return;
            _dirty = false;
            Array.Fill(_steps, -1);
            foreach (int root in _roots)
            {
                _steps[root] = 0;
                _buckets[0].Enqueue(root);
            }

            // Costs are 1 or 4. Five cyclic FIFO buckets give the same
            // (cost, discovery order) priority as the general route search.
            int pending = _roots.Count;
            for (int cost = 0; pending > 0; cost++)
            {
                var bucket = _buckets[cost % _buckets.Length];
                while (bucket.TryDequeue(out int from))
                {
                    pending--;
                    int start = from * Sides.Length;
                    for (int edge = start; edge < start + Sides.Length; edge++)
                    {
                        int next = _neighbors[edge];
                        if (next < 0 || _steps[next] >= 0) continue;
                        _steps[next] = _steps[from] + 1;
                        _parent[next] = from;
                        _buckets[(cost + _cost[next]) % _buckets.Length].Enqueue(next);
                        pending++;
                    }
                }
            }
        }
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
