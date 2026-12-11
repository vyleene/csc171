using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Simulation;

namespace Kinfield.People;

// One incremental FIFO search can supply near/far choices and their routes.
internal sealed class HumanReachability
{
    private readonly List<Vector2I> _cells = [];
    private readonly Dictionary<Vector2I, Vector2I> _parents = [];
    private readonly List<int> _layerEnds = [];
    private int _cursor;
    private bool _exhausted;

    internal HumanReachability(Vector2I origin, GroundAnimalNavigation navigation) => Reset(origin, navigation);

    internal Vector2I Origin { get; private set; }
    internal GroundAnimalNavigation Navigation { get; private set; }

    internal void Reset(Vector2I origin, GroundAnimalNavigation navigation)
    {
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

    internal ReadOnlySpan<Vector2I> Within(int steps)
    {
        Expand(steps, null);
        int end = _layerEnds[Math.Min(steps, _layerEnds.Count - 1)];
        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_cells)[..end];
    }

    internal List<Vector2I> RouteTo(Vector2I destination, int steps)
    {
        Expand(steps, destination);
        if (!_parents.ContainsKey(destination))
            return [];
        List<Vector2I> route = [];
        for (var cell = destination; cell != Origin; cell = _parents[cell])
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
            && !(destination is { } goal && _parents.ContainsKey(goal)))
        {
            int end = _layerEnds[^1];
            while (_cursor < end)
            {
                var from = _cells[_cursor++];
                foreach (var next in neighbors[..Navigation.Neighbors(from, neighbors)])
                    if (_parents.TryAdd(next, from))
                        _cells.Add(next);
                // Finish visiting siblings before stopping so this search can be resumed.
                if (destination is { } target && _parents.ContainsKey(target))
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
