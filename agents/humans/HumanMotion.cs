using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Simulation;

namespace Kinfield.People;

// Tile-space port of the legacy anchor-to-anchor movement. Route cost is steps;
// travel time and fatigue use the actual distance (including diagonal distance).
internal sealed class HumanMotion
{
    private readonly GroundAnimalNavigation _terrain;
    private readonly GroundAnimalNavigation _safeTerrain;
    private Action<Vector2I, Vector2I> _onStepChanged;
    private readonly Random _routeRandom;
    private readonly HumanRouteGrid _grid;
    private IReadOnlyList<Vector2> _danger = [];
    private List<Vector2I> _route = [];
    private int _next;
    internal const float BaseSpeed = 0.8f;
    private float _speed;
    private GroundAnimalNavigation _routeTerrain;

    internal HumanMotion(Vector2I start, Func<Vector2I, bool> walkable,
        Action<Vector2I, Vector2I> onStepChanged = null, int? routeSeed = null, HumanRouteGrid grid = null)
    {
        Position = Anchor(start);
        Tile = start;
        _grid = grid;
        _terrain = new(walkable, _ => true);
        _safeTerrain = new(cell => walkable(cell) && (!HasAvoidance || IsSafe(cell)), _ => true);
        _routeTerrain = _terrain;
        _onStepChanged = onStepChanged;
        _routeRandom = routeSeed is { } seed ? new SimulationRandom(seed) : null;
    }

    internal void Bind(HumanEnvironment world, HumanAgent human)
    {
        _terrain.Bind(world.Walkable, _ => true);
        _safeTerrain.Bind(cell => world.Walkable(cell) && (!HasAvoidance || IsSafe(cell)), _ => true);
        _onStepChanged = (tile, target) => world.Move(human, tile, target);
    }

    internal Vector2 Position { get; private set; }
    internal Vector2I Tile { get; private set; }
    internal Vector2I StepTarget => IsMoving ? _route[_next] : Tile;
    internal bool IsMoving => _next < _route.Count;
    internal bool AtAnchor => Position == Anchor(Tile);
    internal bool FacesLeft { get; private set; }
    internal bool HasAvoidance => _danger.Count != 0;
    internal static Vector2 Anchor(Vector2I tile) => (Vector2)tile + new Vector2(0.5f, 0.625f);
    internal static Vector2I Cell(Vector2 point) => (Vector2I)point.Floor();

    internal void Avoid(IReadOnlyList<Vector2> danger) => _danger = danger;

    internal bool IsSafe(Vector2I tile)
    {
        var point = Anchor(tile);
        for (int index = 0; index < _danger.Count; index++)
            if (point.DistanceSquaredTo(_danger[index]) <= 4.35 * 4.35)
                return false;
        return true;
    }

    internal bool CanContact(Vector2 from, Vector2 to, double radius)
    {
        if (from.DistanceSquaredTo(to) > radius * radius)
            return false;
        var source = Cell(from);
        var target = Cell(to);
        if (radius <= 1.5) return source == target || _terrain.CanMove(source, target);
        // Trace in sub-tile steps so ranged attacks cannot pass through blocked terrain.
        int steps = Mathf.CeilToInt(from.DistanceTo(to) * 4);
        for (int i = 1; i <= steps; i++)
        {
            var next = Cell(from.Lerp(to, (float)i / steps));
            if (source != next && !_terrain.CanMove(source, next)) return false;
            source = next;
        }
        return true;
    }

    internal HumanReachability Search(bool avoidDanger = true, HumanReachability reuse = null)
    {
        if (reuse == null)
            return SearchFrom(Tile, avoidDanger);
        reuse.Reset(Tile, avoidDanger ? _safeTerrain : _terrain);
        return reuse;
    }

    internal HumanReachability SearchFrom(Vector2I tile, bool avoidDanger = true) =>
        new(tile, avoidDanger ? _safeTerrain : _terrain, avoidDanger && HasAvoidance ? null : _grid);

    internal bool Travel(Vector2I destination, float pace, HumanReachability search, int limit = 48)
    {
        if (IsMoving || !AtAnchor || search.Origin != Tile)
            return false;
        if (Tile == destination)
            return true;

        var route = search.RouteTo(destination, limit);
        if (!Valid(route))
            route = new HumanReachability(Tile, search.Navigation).RouteTo(destination, limit);
        if (route.Count == 0)
            return false;

        if (_routeRandom != null)
            search.Navigation.VaryRoute(Tile, route, _routeRandom);
        _route = route;
        _next = 0;
        _speed = BaseSpeed * pace;
        _routeTerrain = search.Navigation;
        _onStepChanged?.Invoke(Tile, Tile);
        return true;

        bool Valid(List<Vector2I> path)
        {
            var from = Tile;
            foreach (var to in path)
            {
                if (!search.Navigation.CanMove(from, to))
                    return false;
                from = to;
            }
            return path.Count > 0;
        }
    }

    internal double Advance(double delta)
    {
        if (!IsMoving)
            return 0;
        var next = StepTarget;
        if (AtAnchor && !_routeTerrain.CanMove(Tile, next))
        {
            Cancel();
            return 0;
        }
        var previous = Position;
        var waypoint = Anchor(next);
        Position = Position.MoveToward(waypoint, (float)(_speed * delta));
        if (!Mathf.IsEqualApprox(previous.X, Position.X))
            FacesLeft = Position.X < previous.X;
        if (Position == waypoint)
        {
            var old = Tile;
            Tile = next;
            _next++;
            _onStepChanged?.Invoke(old, next);
        }
        return previous.DistanceTo(Position);
    }

    // An interrupted route still lands on its current waypoint, never mid-tile.
    internal void Cancel()
    {
        if (IsMoving && !AtAnchor)
            _route.RemoveRange(_next + 1, _route.Count - _next - 1);
        else
        {
            var oldTarget = StepTarget;
            _route.Clear();
            _next = 0;
            if (oldTarget != Tile)
                _onStepChanged?.Invoke(Tile, oldTarget);
        }
    }
}
