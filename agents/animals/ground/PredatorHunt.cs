#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Entities;
using Kinfield.People;

namespace Kinfield.Simulation;

internal enum PredatorHuntStage { Stalk, Charge, Attack, Feed }

internal sealed class PredatorHunt(GroundAnimalNavigation navigation, GroundAnimalMotion motion, EntityHunt profile)
{
    internal sealed record Plan(Target Prey, Vector2I PreyTile, List<Vector2I> Route);

    internal readonly record struct Target(GroundAnimalBehavior? Animal, HumanAgent? Human)
    {
        // Human positions already include the render anchor; hunts use integer tile centers.
        internal Vector2 Position => Animal?.Position ??
            (Human!.Motion?.Position ?? Human.DeathPosition) - HumanMotion.Anchor(Vector2I.Zero);
        internal bool IsAvailable => Animal is { Pasture: null, Life.DeathCause: null } || Human?.CanBeHunted == true;

        internal bool TryStrike(GroundAnimalBehavior hunter)
        {
            int damage = hunter.Species switch
            {
                AnimalSpecies.RedFox or AnimalSpecies.SnowFox => 22,
                AnimalSpecies.Wolf => 24,
                AnimalSpecies.BlackBear => 32,
                AnimalSpecies.BrownBear or AnimalSpecies.PolarBear => 45,
                _ => 38,
            };
            if (Animal is not { } animal)
                return Human!.TryTakePredatorHit(damage);
            if (!hunter.CanHunt(animal.Species))
                return false;
            animal.Life.TakeHit(damage, AnimalDeathCause.Predation);
            return true;
        }
    }

    private readonly List<HumanAgent> _nearbyHumans = [];
    private Plan? _plan;
    private int _step;
    private float _stepSpeed;
    private double _elapsed;
    private double _stageTime;
    private double _retry;
    internal PredatorHuntStage Stage { get; private set; }
    internal Target? ActiveTarget => Stage == PredatorHuntStage.Feed ? null : _plan?.Prey;
    internal bool PursuingHuman => _plan?.Prey.Human != null && Stage != PredatorHuntStage.Feed;
    internal float? PreyX => _plan?.Prey.Position.X;
    internal void AdvanceRetry(double delta) => _retry = Math.Max(0, _retry - delta);

    internal Plan? FindPlan(GroundAnimalBehavior hunter, IReadOnlyList<GroundAnimalBehavior> animals, HumanEnvironment? humans)
    {
        if (_retry > 0 || hunter.Hunger < profile.HungerThreshold)
            return null;
        Plan? best = null;
        double bestCost = double.PositiveInfinity;
        double penalty = BiomePenalty(hunter.Hunger);
        float searchRadiusSquared = profile.SearchRadius * profile.SearchRadius;
        foreach (var prey in animals)
        {
            if (profile.Prey.Contains(prey.Species))
                Consider(new(prey, null));
        }
        // Wolves weigh exposed humans alongside game and converge on a nearby packmate's quarry.
        bool wolf = hunter.Species == AnimalSpecies.Wolf;
        if (wolf && hunter.Life.IsMature && hunter.Life.HP.Fraction >= 0.4)
            foreach (var mate in animals)
                if (mate != hunter && mate.Species == AnimalSpecies.Wolf && mate.Life.DeathCause == null
                    && motion.Position.DistanceSquaredTo(mate.Position) <= 64 && mate.PackTarget is { } quarry
                    && (quarry.Human == null || hunter.Hunger >= profile.HumanHungerThreshold))
                    Consider(quarry, -5);

        if ((best == null || wolf) && humans != null && hunter.Life.HP.Fraction >= 0.4
            && (!wolf || hunter.Life.IsMature)
            && profile.HumanHungerThreshold is { } threshold && hunter.Hunger >= threshold)
        {
            humans.FindNearby(motion.Position + HumanMotion.Anchor(Vector2I.Zero), profile.SearchRadius, _nearbyHumans);
            foreach (var human in _nearbyHumans)
            {
                if (!human.CanBeHunted || hunter.NearVillage(human.Motion.Tile)) continue;
                double risk = 0;
                if (wolf)
                {
                    if (human.Inventory.Weapon != Weapon.None) risk += 3;
                    foreach (var companion in _nearbyHumans)
                        if (companion != human && companion.CanBeHunted
                            && companion.Motion.Position.DistanceSquaredTo(human.Motion.Position) <= 9)
                        {
                            risk += 4;
                            if (hunter.Hunger < 0.85) break;
                        }
                    if (risk >= 4 && hunter.Hunger < 0.85) continue;
                }
                Consider(new(null, human), risk);
            }
            _nearbyHumans.Clear();
        }
        if (best == null)
            _retry = profile.RetrySeconds;
        return best;

        void Consider(Target prey, double risk = 0)
        {
            if (!prey.IsAvailable)
                return;
            var position = prey.Position;
            if (motion.Position.DistanceSquaredTo(position) > searchRadiusSquared
                || (prey.Animal is { } animal && !hunter.CanHunt(animal.Species)))
                return;
            var preyTile = (Vector2I)position.Round();
            if (hunter.NearVillage(preyTile)) return;
            var route = FindRoute(position, preyTile, penalty);
            if (route == null)
                return;
            double cost = route.Count + risk;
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
        if (!plan.Prey.IsAvailable || _elapsed >= profile.TimeoutSeconds
            || distanceSquared > profile.LostPreyRadius * profile.LostPreyRadius)
            return false;

        var currentPreyTile = (Vector2I)preyPosition.Round();
        if (hunter.NearVillage(currentPreyTile)) return false;
        if (Stage == PredatorHuntStage.Attack)
        {
            if (_stageTime < profile.AttackSeconds)
                return true;
            if (!CanReach(motion.Tile, preyPosition, currentPreyTile) || !plan.Prey.TryStrike(hunter))
                return false;
            // A surviving target can escape or retaliate during the next windup.
            if (!plan.Prey.IsAvailable)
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

    private double BiomePenalty(double hunger) =>
        2 * (1 - Mathf.SmoothStep(profile.HungerThreshold, Math.Max(0.9, profile.HungerThreshold + 0.01), hunger));
    private double OutsideCost(Vector2I tile, double penalty) => navigation.IsInHabitat(tile) ? 0 : penalty;

}
