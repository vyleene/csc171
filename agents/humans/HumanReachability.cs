using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Simulation;

namespace Kinfield.People;

// One incremental FIFO search can supply near/far choices and their routes.
internal sealed class HumanReachability(Vector2I origin, GroundAnimalNavigation navigation)
{
    private readonly List<Vector2I> _cells = [origin];
    private readonly Dictionary<Vector2I, Vector2I> _parents = new() { [origin] = origin };
    private readonly List<int> _layerEnds = [1];
    private int _cursor;
    private bool _exhausted;

    internal Vector2I Origin => origin;
    internal GroundAnimalNavigation Navigation => navigation;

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
        for (var cell = destination; cell != origin; cell = _parents[cell])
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
                foreach (var next in neighbors[..navigation.Neighbors(from, neighbors)])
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
