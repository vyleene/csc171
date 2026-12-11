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
    private IReadOnlyList<Vector2> _danger = [];
    private List<Vector2I> _route = [];
    private int _next;
    private float _speed;
    private GroundAnimalNavigation _routeTerrain;

    internal HumanMotion(Vector2I start, Func<Vector2I, bool> walkable)
    {
        Position = Anchor(start);
        Tile = start;
        _terrain = new(walkable, _ => true);
        _safeTerrain = new(cell => walkable(cell) && IsSafe(cell), _ => true);
        _routeTerrain = _terrain;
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
        foreach (var center in _danger)
            if (Anchor(tile).DistanceSquaredTo(center) <= 4.35 * 4.35)
                return false;
        return true;
    }

    internal bool CanContact(Vector2 from, Vector2 to, double radius) =>
        from.DistanceSquaredTo(to) <= radius * radius
        && (Cell(from) == Cell(to) || _terrain.CanMove(Cell(from), Cell(to)));

    internal HumanReachability Search(bool avoidDanger = true) =>
        SearchFrom(Tile, avoidDanger);

    internal HumanReachability SearchFrom(Vector2I tile, bool avoidDanger = true) =>
        new(tile, avoidDanger ? _safeTerrain : _terrain);

    internal bool Travel(Vector2I destination, float pace, HumanReachability search)
    {
        if (IsMoving || !AtAnchor || search.Origin != Tile)
            return false;
        if (Tile == destination)
            return true;

        var route = search.RouteTo(destination, 48);
        if (!Valid(route))
            route = new HumanReachability(Tile, search.Navigation).RouteTo(destination, 48);
        if (route.Count == 0)
            return false;

        _route = route;
        _next = 0;
        _speed = 0.8f * pace;
        _routeTerrain = search.Navigation;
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
            Tile = next;
            _next++;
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
            _route.Clear();
            _next = 0;
        }
    }
}
