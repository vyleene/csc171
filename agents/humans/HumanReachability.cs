using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Simulation;
using Kinfield.Terrain;

namespace Kinfield.People;

// Shared only by sequential, terrain-only decisions. Cache the navigator's
// exact neighbor order so shortest-path ties and random streams stay unchanged.
internal sealed class HumanRouteGrid(TerrainGrid grid)
{
    private readonly int[][] _neighbors = new int[grid.CellCount][];
    private readonly int[] _visited = new int[grid.CellCount];
    private readonly Vector2I[] _parents = new Vector2I[grid.CellCount];
    private int _stamp;

    internal void Invalidate(Vector2I tile)
    {
        // A changed tile also affects diagonal corner checks from adjacent tiles.
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                var from = tile + new Vector2I(x, y);
                if (grid.Bounds.HasPoint(from)) _neighbors[grid.Index(from)] = null;
            }
    }

    internal void Begin(Vector2I origin)
    {
        if (++_stamp == 0)
        {
            Array.Clear(_visited);
            _stamp = 1;
        }
        _visited[grid.Index(origin)] = _stamp;
    }

    internal bool Contains(Vector2I tile) =>
        grid.Bounds.HasPoint(tile) && _visited[grid.Index(tile)] == _stamp;

    internal Vector2I Parent(Vector2I tile) => _parents[grid.Index(tile)];

    internal void Visit(Vector2I from, GroundAnimalNavigation navigation, List<Vector2I> cells)
    {
        var neighbors = _neighbors[grid.Index(from)] ??= Build(from, navigation);
        foreach (int next in neighbors)
        {
            if (_visited[next] == _stamp) continue;
            _visited[next] = _stamp;
            _parents[next] = from;
            cells.Add(grid.CellAt(next));
        }
    }

    private int[] Build(Vector2I from, GroundAnimalNavigation navigation)
    {
        Span<Vector2I> tiles = stackalloc Vector2I[8];
        int[] result = new int[navigation.Neighbors(from, tiles)];
        for (int i = 0; i < result.Length; i++) result[i] = grid.Index(tiles[i]);
        return result;
    }
}

// One incremental FIFO search can supply near/far choices and their routes.
internal sealed class HumanReachability
{
    private readonly List<Vector2I> _cells = [];
    private readonly Dictionary<Vector2I, Vector2I> _parents = [];
    private readonly List<int> _layerEnds = [];
    private int _cursor;
    private bool _exhausted;
    private HumanRouteGrid _grid;

    internal HumanReachability(Vector2I origin, GroundAnimalNavigation navigation) => Reset(origin, navigation);

    internal Vector2I Origin { get; private set; }
    internal GroundAnimalNavigation Navigation { get; private set; }

    internal void Reset(Vector2I origin, GroundAnimalNavigation navigation)
    {
        _grid = null;
        Origin = origin;
        Navigation = navigation;
        _cursor = 0;
        _exhausted = false;
        _cells.Clear();
        _cells.Add(origin);
        _parents.Clear();
        _parents.Add(origin, origin);
        _layerEnds.Clear();
        _layerEnds.Add(1);
    }

    internal void UseGrid(HumanRouteGrid grid)
    {
        _grid = grid;
        grid.Begin(Origin);
    }

    private bool Contains(Vector2I tile) => _grid?.Contains(tile) ?? _parents.ContainsKey(tile);

    internal ReadOnlySpan<Vector2I> Within(int steps)
    {
        Expand(steps, null);
        int end = _layerEnds[Math.Min(steps, _layerEnds.Count - 1)];
        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_cells)[..end];
    }

    internal List<Vector2I> RouteTo(Vector2I destination, int steps)
    {
        Expand(steps, destination);
        if (!Contains(destination))
            return [];
        List<Vector2I> route = [];
        for (var cell = destination; cell != Origin; cell = _grid?.Parent(cell) ?? _parents[cell])
        {
            route.Add(cell);
            if (route.Count > steps)
                return [];
        }
        route.Reverse();
        return route;
    }

    private void Expand(int steps, Vector2I? destination)
    {
        Span<Vector2I> neighbors = stackalloc Vector2I[8];
        while (_layerEnds.Count <= steps && !_exhausted
            && !(destination is { } goal && Contains(goal)))
        {
            int end = _layerEnds[^1];
            while (_cursor < end)
            {
                var from = _cells[_cursor++];
                if (_grid != null)
                    _grid.Visit(from, Navigation, _cells);
                else
                    foreach (var next in neighbors[..Navigation.Neighbors(from, neighbors)])
                        if (_parents.TryAdd(next, from))
                            _cells.Add(next);
                // Finish visiting siblings before stopping so this search can be resumed.
                if (destination is { } target && Contains(target))
                    break;
            }
            if (_cursor != end)
                continue;
            _exhausted = _cells.Count == end;
            if (!_exhausted)
                _layerEnds.Add(_cells.Count);
        }
    }
}
