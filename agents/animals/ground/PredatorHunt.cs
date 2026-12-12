#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Entities;

namespace Kinfield.Simulation;

internal enum PredatorHuntStage { Stalk, Charge, Attack, Feed }

internal sealed class PredatorHunt(GroundAnimalNavigation navigation, GroundAnimalMotion motion, EntityHunt profile)
{
    internal sealed record Plan(GroundAnimalBehavior Prey, Vector2I PreyTile, List<Vector2I> Route);

    private Plan? _plan;
    private int _step;
    private float _stepSpeed;
    private double _elapsed;
    private double _stageTime;
    private double _retry;
    internal PredatorHuntStage Stage { get; private set; }
    internal float? PreyX => _plan?.Prey.Position.X;
    internal void AdvanceRetry(double delta) => _retry = Math.Max(0, _retry - delta);

    internal Plan? FindPlan(GroundAnimalBehavior hunter, IReadOnlyList<GroundAnimalBehavior> animals)
    {
        if (_retry > 0 || hunter.Hunger < profile.HungerThreshold)
            return null;
        Plan? best = null;
        double bestCost = double.PositiveInfinity;
        double penalty = BiomePenalty(hunter.Hunger);
        float searchRadiusSquared = profile.SearchRadius * profile.SearchRadius;
        foreach (var prey in animals)
        {
            if (!profile.Prey.Contains(prey.Species) || prey.Life.DeathCause != null
                || motion.Position.DistanceSquaredTo(prey.Position) > searchRadiusSquared || !hunter.CanHunt(prey.Species))
                continue;
            var preyTile = PreyTile(prey);
            var route = FindRoute(prey.Position, preyTile, penalty);
            if (route == null)
                continue;
            double cost = route.Count;
            if (penalty != 0)
            {
                cost += OutsideCost(preyTile, penalty);
                foreach (var tile in route)
                    cost += OutsideCost(tile, penalty);
            }
            if (cost < bestCost)
            {
                bestCost = cost;
                best = new(prey, preyTile, route);
            }
        }
        if (best == null)
            _retry = profile.RetrySeconds;
        return best;
    }

    internal void Start(Plan plan)
    {
        _plan = plan;
        _step = 0;
        _elapsed = 0;
        _stageTime = 0;
        Stage = profile.StalkSeconds > 0 ? PredatorHuntStage.Stalk : PredatorHuntStage.Charge;
    }

    internal void Finish()
    {
        _plan = null;
        _retry = profile.RetrySeconds;
    }

    internal bool Advance(GroundAnimalBehavior hunter, double delta)
    {
        var plan = _plan!;
        _elapsed += delta;
        _stageTime += delta;
        if (Stage == PredatorHuntStage.Feed)
        {
            if (_stageTime < profile.FeedSeconds)
                return true;
            hunter.Feed(profile.FeedRelief);
            return false;
        }

        // Finish a safe step before dropping a target or changing the route.
        if (!motion.IsAtTile)
        {
            AdvanceStep(delta);
            return true;
        }
        var preyPosition = plan.Prey.Position;
        float distanceSquared = motion.Position.DistanceSquaredTo(preyPosition);
        if (plan.Prey.Pasture != null || plan.Prey.Life.DeathCause != null || _elapsed >= profile.TimeoutSeconds
            || distanceSquared > profile.LostPreyRadius * profile.LostPreyRadius)
            return false;

        var currentPreyTile = (Vector2I)preyPosition.Round();
        if (Stage == PredatorHuntStage.Attack)
        {
            if (_stageTime < profile.AttackSeconds)
                return true;
            if (!CanReach(motion.Tile, preyPosition, currentPreyTile) || !hunter.CanHunt(plan.Prey.Species))
                return false;
            plan.Prey.Life.MarkPredation();
            Stage = PredatorHuntStage.Feed;
            _stageTime = 0;
            return true;
        }
        if (CanReach(motion.Tile, preyPosition, currentPreyTile))
        {
            Stage = PredatorHuntStage.Attack;
            _stageTime = 0;
            motion.EndRoute();
            return true;
        }

        if (Stage == PredatorHuntStage.Stalk
            && (_elapsed >= profile.StalkSeconds
                || distanceSquared < profile.ChaseTriggerRadius * profile.ChaseTriggerRadius))
            Stage = PredatorHuntStage.Charge;

        if (currentPreyTile != plan.PreyTile || _step == plan.Route.Count)
        {
            var route = FindRoute(preyPosition, currentPreyTile, BiomePenalty(hunter.Hunger));
            if (route is not { Count: > 0 })
                return false;
            _plan = plan = new(plan.Prey, currentPreyTile, route);
            _step = 0;
        }

        var destination = plan.Route[_step];
        if (!navigation.CanMove(motion.Tile, destination))
            return false;
        var onward = _step + 1 < plan.Route.Count ? plan.Route[_step + 1] - destination : Vector2I.Zero;
        _stepSpeed = Stage == PredatorHuntStage.Stalk ? profile.StalkSpeed : profile.ChaseSpeed;
        motion.BeginStep(destination, onward);
        AdvanceStep(delta);
        return true;
    }

    private void AdvanceStep(double delta)
    {
        if (motion.Advance(delta, _stepSpeed))
            _step++;
    }

    private List<Vector2I>? FindRoute(Vector2 preyPosition, Vector2I target, double penalty) =>
        navigation.FindRoute(motion.Tile, tile => CanReach(tile, preyPosition, target), profile.RouteLimit, penalty);

    private bool CanReach(Vector2I from, Vector2 preyPosition, Vector2I target)
    {
        if (((Vector2)from).DistanceSquaredTo(preyPosition) > profile.AttackReach * profile.AttackReach)
            return false;
        return from == target || navigation.CanMove(from, target);
    }

    private static Vector2I PreyTile(GroundAnimalBehavior prey) => (Vector2I)prey.Position.Round();
    private double BiomePenalty(double hunger) =>
        2 * (1 - Mathf.SmoothStep(profile.HungerThreshold, Math.Max(0.9, profile.HungerThreshold + 0.01), hunger));
    private double OutsideCost(Vector2I tile, double penalty) => navigation.IsInHabitat(tile) ? 0 : penalty;

}
