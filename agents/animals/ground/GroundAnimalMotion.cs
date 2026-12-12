using System;
using Godot;

namespace Kinfield.Simulation;

internal sealed class GroundAnimalMotion(Vector2I start, float speedInTiles)
{
    private Vector2 _start;
    private Vector2 _entryControl;
    private Vector2 _exitControl;
    private Vector2 _exitDirection;
    private float _distance;
    private double _progress;

    internal Vector2 Position { get; private set; } = start;
    internal Vector2I Tile { get; private set; } = start;
    internal Vector2I Target { get; private set; } = start;
    internal bool IsAtTile => Tile == Target;

    internal void Relocate(Vector2I tile)
    {
        Position = Tile = Target = tile;
        EndRoute();
    }

    internal void BeginStep(Vector2I destination, Vector2I onward)
    {
        _start = Position;
        Target = destination;
        _distance = _start.DistanceTo(destination);
        _progress = 0;

        var direction = _start.DirectionTo(destination);
        var entry = _exitDirection.Dot(direction) > 0 ? _exitDirection : direction;
        var next = ((Vector2)onward).Normalized();
        _exitDirection = direction.Dot(next) >= 0 ? (direction + next).Normalized() : direction;
        var margin = Vector2.One * 0.2f;
        var lower = _start.Min(destination) - margin;
        var upper = _start.Max(destination) + margin;
        _entryControl = (_start + entry * _distance / 3).Clamp(lower, upper);
        _exitControl = ((Vector2)destination - _exitDirection * _distance / 3).Clamp(lower, upper);
    }

    internal bool Advance(double delta, float speedMultiplier)
    {
        _progress = Math.Min(1, _progress + delta * speedInTiles * speedMultiplier / _distance);
        Position = _start.BezierInterpolate(_entryControl, _exitControl, Target, (float)_progress);
        if (Position != (Vector2)Target)
            return false;
        Tile = Target;
        return true;
    }

    internal void EndRoute() => _exitDirection = Vector2.Zero;
}
