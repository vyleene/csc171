using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Entities;

namespace Kinfield.Simulation;

internal enum FlyingAnimalPose { Idle, Feed, Rest, Takeoff, Fly, Land }

internal sealed class FlyingAnimalMotion(Vector2I start, IReadOnlyList<Vector2I> perches, EntityFlight settings, float speed,
    Random random, Func<Vector2I, bool> perchOccupied = null)
{
    private readonly List<Vector2I> _best = [];
    private Vector2 _start = start;
    private Vector2 _entry;
    private Vector2 _exit;
    private double _elapsed;
    private double _legTime;
    private double _legDuration;
    private bool _landing;

    internal void Bind(Func<Vector2I, bool> occupied) => perchOccupied = occupied;

    internal Vector2 Position { get; private set; } = start;
    internal Vector2I Destination { get; private set; } = start;
    internal bool Airborne { get; private set; }
    internal float Altitude { get; private set; }
    internal FlyingAnimalPose Pose { get; private set; }
    // Normalized takeoff/landing progress, or time in seconds for the looping fly clip.
    internal double PoseTime { get; private set; }

    internal bool CanStart()
    {
        foreach (var perch in perches)
            if (InRange(Position.DistanceTo(perch)))
                return true;
        return false;
    }

    internal void Start()
    {
        _elapsed = 0;
        Airborne = StartLeg();
        if (Airborne)
            UpdatePose();
    }

    internal void Tick(double delta)
    {
        if (!Airborne)
            return;
        _elapsed += delta;
        _legTime = Math.Min(_legTime + delta, _legDuration);
        Position = _start.BezierInterpolate(_entry, _exit, Destination, (float)(_legTime / _legDuration));
        if (_legTime >= _legDuration && (_landing || !StartLeg()))
        {
            Airborne = false;
            Altitude = 0;
            Pose = FlyingAnimalPose.Idle;
            return;
        }
        UpdatePose();
    }

    private bool StartLeg()
    {
        _best.Clear();
        int bestRank = int.MinValue;
        foreach (var perch in perches)
        {
            var offset = (Vector2)perch - Position;
            float distance = offset.Length();
            if (!InRange(distance))
                continue;
            bool aligned = offset.X == 0 || offset.Y == 0 || Math.Abs(offset.X) == Math.Abs(offset.Y);
            int rank = (aligned ? 2 : 0) + (distance >= settings.PreferredLeg ? 1 : 0);
            if ((Vector2)perch != _start)
                rank += 4;
            if (perchOccupied?.Invoke(perch) == true)
                rank -= 8;
            if (rank > bestRank)
            {
                _best.Clear();
                bestRank = rank;
            }
            if (rank == bestRank)
                _best.Add(perch);
        }
        if (_best.Count == 0)
            return false;

        var previousDirection = _start.DirectionTo(Destination);
        _start = Position;
        Destination = _best[random.Next(_best.Count)];
        var direction = _start.DirectionTo(Destination);
        float length = _start.DistanceTo(Destination);
        _entry = _start + (Airborne ? previousDirection : direction) * length / 3;
        _exit = (Vector2)Destination - direction * length / 3;
        _legTime = 0;
        _legDuration = length / (double)speed;
        _landing = _elapsed + _legDuration >= settings.EnduranceSeconds;
        return true;
    }

    private void UpdatePose()
    {
        double remaining = _legDuration - _legTime;
        double height = Mathf.SmoothStep(0, settings.ClimbSeconds, _elapsed);
        if (_landing)
            height *= Mathf.SmoothStep(0, settings.ClimbSeconds, remaining);
        Altitude = (float)height * settings.HeightInTiles;
        if (_elapsed < settings.TransitionSeconds)
        {
            Pose = FlyingAnimalPose.Takeoff;
            PoseTime = _elapsed / settings.TransitionSeconds;
        }
        else if (_landing && remaining <= settings.TransitionSeconds)
        {
            Pose = FlyingAnimalPose.Land;
            PoseTime = 1 - remaining / settings.TransitionSeconds;
        }
        else
        {
            Pose = FlyingAnimalPose.Fly;
            PoseTime = _elapsed - settings.TransitionSeconds;
        }
    }

    private bool InRange(float distance) => distance > 0 && distance >= settings.MinimumLeg && distance <= settings.MaximumLeg;
}
