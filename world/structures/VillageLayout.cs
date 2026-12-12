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
    private readonly Dictionary<Vector2I, HumanVillage> _roads = [];
    private readonly Dictionary<Vector2I, int> _links = [];

    internal IReadOnlyDictionary<Vector2I, HumanVillage> Roads => _roads;
    internal int Revision { get; private set; }
    internal bool IsRoad(Vector2I tile) => _roads.ContainsKey(tile);
    internal int PathMask(Vector2I tile) => _links.GetValueOrDefault(tile);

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
        if (village.TownHall is not { Complete: true } hall || !_roads.TryAdd(hall.Access, village))
            return;
        Revision++;

        // Fields can sustain a village before it has a permanent road hub.
        // Connect each existing field once, after the hall opens.
        foreach (var field in world.Farms.Fields)
        {
            if (field.Village != village)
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

    internal bool IsDecorativeTree(HumanEnvironment world, Vector2I tile)
    {
        foreach (var side in Sides)
            if (IsRoad(tile + side) || world.IsVillageSite(tile + side))
                return true;
        return false;
    }

    internal readonly record struct Lot(Vector2I Access, Vector2I RoadEnd, bool ClearTree);

    internal Lot? FindLot(HumanEnvironment world, HumanVillage village, Routes routes, bool house)
    {
        Lot? best = null;
        double bestScore = double.PositiveInfinity;
        foreach (var (stand, route) in routes.Cells)
        {
            if (route.Steps > 0 && world.BuildingSiteOpen(stand))
                Consider(new(stand, stand, false), route.Steps, route.Parent == stand + Vector2I.Down);
            foreach (var side in Sides)
            {
                var tree = stand + side;
                if (world.HasResource(HumanResource.Tree, tree))
                    Consider(new(tree, stand, true), route.Steps + 1, side == Vector2I.Up);
            }
        }
        return best;

        void Consider(Lot lot, int steps, bool frontEntrance)
        {
            var tile = lot.Access;
            var distance = tile - village.Stockpile;
            if ((tile - village.FoundingSite).LengthSquared() > Radius * Radius || IsRoad(tile) || world.IsVillageSite(tile)
                || world.IsAgriculturalSite(tile) || !world.SiteOpen(tile, null) || world.HasTraffic(tile))
                return;
            // Leave a grass strip around fields and room between larger house sprites.
            if (HasNeighbor(tile, world.IsAgriculturalSite) || (house && HasNeighbor(tile, world.IsVillageSite)))
                return;
            double score = steps + (Math.Abs(distance.X) + Math.Abs(distance.Y)) * 0.25
                + (frontEntrance ? 0 : 0.8) + (lot.ClearTree ? 4 : 0);
            if (score >= bestScore)
                return;
            bestScore = score;
            best = lot;
        }
    }

    internal Routes FindRoutes(HumanEnvironment world, HumanVillage village)
    {
        var routes = new Routes();
        Queue<Vector2I> frontier = new();
        AddRoot(village.Stockpile);
        foreach (var (tile, owner) in _roads)
            if (owner == village && !world.IsVillageSite(tile) && world.Walkable(tile))
                AddRoot(tile);
        while (frontier.TryDequeue(out var from))
        {
            int steps = routes.Cells[from].Steps + 1;
            foreach (var side in Sides)
            {
                var tile = from + side;
                if ((tile - village.FoundingSite).LengthSquared() > Radius * Radius || routes.Cells.ContainsKey(tile)
                    || world.IsVillageSite(tile) || world.IsAgriculturalSite(tile) || IsRoad(tile) || !world.Walkable(tile))
                    continue;
                routes.Cells.Add(tile, (from, steps));
                frontier.Enqueue(tile);
            }
        }
        return routes;

        void AddRoot(Vector2I tile)
        {
            if (routes.Cells.TryAdd(tile, (tile, 0)))
                frontier.Enqueue(tile);
        }
    }

    internal void Connect(HumanVillage village, Routes routes, Vector2I end, Vector2I? clearedLot = null)
    {
        if (clearedLot is { } lot)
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
    }
}
