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
    internal sealed record Plan(Target Prey, Vector2I PreyTile, List<Vector2I> Route)
    {
        [field: Historical(25)] internal bool WarningCharge { get; init; }
    }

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

    [field: Historical(25)] internal bool Incursion { get; private set; }

    internal Vector2I? EscapeStep(GroundAnimalNavigation terrain, HumanEnvironment humans)
    {
        var origin = HumanMotion.Anchor(motion.Tile);
        humans.FindNearby(origin, 6, _nearbyHumans);
        float best = Clearance(motion.Tile);
        Vector2I? result = null;
        Span<Vector2I> neighbors = stackalloc Vector2I[8];
        foreach (var next in neighbors[..terrain.Neighbors(motion.Tile, neighbors)])
        {
            float clearance = Clearance(next);
            if (clearance <= best) continue;
            best = clearance;
            result = next;
        }
        _nearbyHumans.Clear();
        return result;

        float Clearance(Vector2I cell)
        {
            float distance = float.PositiveInfinity;
            foreach (var human in _nearbyHumans)
                distance = Math.Min(distance, HumanMotion.Anchor(cell).DistanceSquaredTo(human.Motion.Position));
            return distance;
        }
    }

    internal Vector2? ThreateningGroup(HumanEnvironment humans, double hunger)
    {
        var center = HumanMotion.Anchor(motion.Tile);
        humans.FindNearby(center, 5, _nearbyHumans, ordered: false);
        int resistance = 0;
        float distance = float.PositiveInfinity;
        Vector2 nearest = default;
        foreach (var human in _nearbyHumans)
        {
            if (!human.CanBeHunted || human.Life.Stage != HumanStage.Adult) continue;
            resistance += human.Inventory.Weapon == Weapon.None ? 1 : 3;
            float gap = human.Motion.Position.DistanceSquaredTo(center);
            if (gap >= distance) continue;
            distance = gap;
            nearest = human.Motion.Position;
        }
        _nearbyHumans.Clear();
        // A starving wolf may risk one armed hunter, but not a defended party.
        return resistance >= (hunger >= 0.85 ? 4 : 3) ? nearest - HumanMotion.Anchor(default) : null;
    }

    // Only the first decision of a placed predator may bypass the village buffer.
    internal Plan? PlacementPlan(GroundAnimalBehavior hunter, HumanEnvironment humans)
    {
        if (profile.HumanHungerThreshold == null || !hunter.Life.IsMature || hunter.Life.HP.Fraction < 0.6)
            return null;
        humans.FindNearby(motion.Position + HumanMotion.Anchor(default), 5, _nearbyHumans);
        int resistance = 0;
        Plan? nearest = null;
        var terrain = hunter.UnrestrictedTerrain;
        foreach (var human in _nearbyHumans)
        {
            if (!human.CanBeHunted) continue;
            if (human.Life.Stage == HumanStage.Adult)
                resistance += human.Inventory.Weapon == Weapon.None ? 1 : 3;
            if (resistance >= (hunter.Species == AnimalSpecies.Wolf ? 3 : 5))
            {
                nearest = null;
                break;
            }
            var target = new Target(null, human);
            var tile = human.Motion.Tile;
            var route = terrain.FindRoute(motion.Tile, cell => CanReach(cell, target.Position, tile, terrain), 5);
            if (route != null && (nearest == null || route.Count < nearest.Route.Count))
                nearest = new(target, tile, route);
        }
        _nearbyHumans.Clear();
        Incursion = nearest != null;
        return nearest;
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

    // A close encounter can provoke a short warning charge even before a food hunt.
    // Unlike placement, this path always respects the settlement exclusion.
    internal Plan? CloseEncounter(GroundAnimalBehavior hunter, HumanEnvironment humans)
    {
        if (profile.HumanHungerThreshold == null || _retry > 0 || !hunter.Life.IsMature
            || hunter.Life.HP.Fraction < 0.6 || hunter.Fatigue > 0.65) return null;
        // Fed wolves and lions give people space; bears can defend their ground even when full.
        if (hunter.Species is AnimalSpecies.Wolf or AnimalSpecies.Lion
            && hunter.Hunger < profile.HungerThreshold) return null;
        var origin = HumanMotion.Anchor(motion.Tile);
        humans.FindNearby(origin, 4, _nearbyHumans);
        HumanAgent? exposed = null;
        foreach (var person in _nearbyHumans)
        {
            if (!person.CanBeHunted || hunter.NearVillage(person.Motion.Tile)) continue;
            if (exposed != null) { exposed = null; break; }
            exposed = person;
        }
        _nearbyHumans.Clear();
        if (exposed == null) return null;
        float radius = hunter.Species switch
        {
            AnimalSpecies.Wolf => 2.75f, AnimalSpecies.Lion => 3.25f, _ => 2.25f,
        };
        if (hunter.NearDen) radius += 0.75f;
        if (exposed.Inventory.Weapon != Weapon.None) radius *= 0.7f;
        if (origin.DistanceSquaredTo(exposed.Motion.Position) > radius * radius) return null;
        var prey = new Target(null, exposed);
        var tile = (Vector2I)prey.Position.Round();
        var route = navigation.FindRoute(motion.Tile, cell => CanReach(cell, prey.Position, tile, navigation), 4);
        return route == null ? null : new(prey, tile, route) { WarningCharge = true };
    }

    internal Plan? FindPlan(GroundAnimalBehavior hunter, IReadOnlyList<GroundAnimalBehavior> animals, HumanEnvironment? humans)
    {
        if (_retry > 0 || hunter.Hunger < profile.HungerThreshold)
            return null;
        Plan? best = null;
        double bestCost = double.PositiveInfinity;
        double penalty = BiomePenalty(hunter.Hunger);
        // Widen the wildlife search before starvation. Never extend human detection.
        int extra = profile.HumanHungerThreshold != null && hunter.Hunger >= 0.70 ? 14 : 0;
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

        bool lion = hunter.Species == AnimalSpecies.Lion;
        if (humans != null && hunter.Life.HP.Fraction >= 0.4 && hunter.Life.IsMature
            && profile.HumanHungerThreshold is { } threshold && hunter.Hunger >= threshold)
        {
            humans.FindNearby(motion.Position + HumanMotion.Anchor(Vector2I.Zero), profile.SearchRadius, _nearbyHumans);
            foreach (var human in _nearbyHumans)
            {
                if (!human.CanBeHunted || hunter.NearVillage(human.Motion.Tile)) continue;
                // Bears still prefer game; a desperate one may risk a closer person.
                if (!wolf && !lion && best?.Prey.Animal != null && hunter.Hunger < 0.93) continue;
                double risk = wolf ? 0 : lion ? 2 : 4;
                if (human.Inventory.Weapon != Weapon.None) risk += 3;
                bool accompanied = false;
                foreach (var companion in _nearbyHumans)
                {
                    if (companion == human || !companion.CanBeHunted ||
                        companion.Motion.Position.DistanceSquaredTo(human.Motion.Position) > 9) continue;
                    accompanied = true;
                    risk += 4;
                    if (hunter.Hunger < 0.85) break;
                }
                if (accompanied && (hunter.Hunger < 0.85 || (wolf && risk >= 8))) continue;
                risk -= 2 * (1 - human.Needs.Health) + human.Needs.Fatigue;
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
            float radius = profile.SearchRadius + (prey.Animal == null ? 0 : extra);
            if (motion.Position.DistanceSquaredTo(position) > radius * radius
                || (prey.Animal is { } animal && !hunter.CanHunt(animal.Species)))
                return;
            var preyTile = (Vector2I)position.Round();
            if (hunter.NearVillage(preyTile)) return;
            if (motion.Tile.DistanceTo(preyTile) / Math.Sqrt(2) - 2 + risk >= bestCost) return;
            var route = FindRoute(position, preyTile, penalty, prey.Animal == null ? 0 : extra);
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
        Stage = !Incursion && !plan.WarningCharge && profile.StalkSeconds > 0 ? PredatorHuntStage.Stalk : PredatorHuntStage.Charge;
    }

    internal void Finish()
    {
        Incursion = false;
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
            AdvanceStep(delta * hunter.Life.HP.Mobility);
            return true;
        }
        var preyPosition = plan.Prey.Position;
        float distanceSquared = motion.Position.DistanceSquaredTo(preyPosition);
        int extra = plan.Prey.Animal != null && profile.HumanHungerThreshold != null && hunter.Hunger >= 0.70 ? 14 : 0;
        float lost = profile.LostPreyRadius + extra;
        if (!plan.Prey.IsAvailable || _elapsed >= profile.TimeoutSeconds + extra
            || distanceSquared > lost * lost)
            return false;

        var currentPreyTile = (Vector2I)preyPosition.Round();
        if (Incursion ? _elapsed > 5 : hunter.NearVillage(currentPreyTile)) return false;
        if (plan.WarningCharge && (_elapsed > 4 || distanceSquared > 16)) return false;
        var terrain = Incursion ? hunter.UnrestrictedTerrain : navigation;
        // Escaping game can break contact during a wind-up. Resume the chase
        // within its original time budget instead of losing the hunt outright.
        if (Stage == PredatorHuntStage.Attack && plan.Prey.Animal != null
            && !CanReach(motion.Tile, preyPosition, currentPreyTile, terrain))
        {
            Stage = PredatorHuntStage.Charge;
            _stageTime = 0;
        }
        if (Stage == PredatorHuntStage.Attack)
        {
            if (_stageTime < profile.AttackSeconds)
                return true;
            if (!CanReach(motion.Tile, preyPosition, currentPreyTile, terrain) || !plan.Prey.TryStrike(hunter))
                return false;
            if (Incursion || plan.WarningCharge) return false; // One strike, then disengage.
            // A surviving target can escape or retaliate during the next windup.
            if (!plan.Prey.IsAvailable)
            {
                if (plan.Prey.Animal is { } kill) hunter.ShareKill(kill.Species);
                Stage = PredatorHuntStage.Feed;
            }
            _stageTime = 0;
            return true;
        }
        if (CanReach(motion.Tile, preyPosition, currentPreyTile, terrain))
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
            var route = Incursion
                ? terrain.FindRoute(motion.Tile, cell => CanReach(cell, preyPosition, currentPreyTile, terrain), 5)
                : FindRoute(preyPosition, currentPreyTile, BiomePenalty(hunter.Hunger), extra);
            if (route is not { Count: > 0 })
                return false;
            _plan = plan = plan with { PreyTile = currentPreyTile, Route = route };
            _step = 0;
        }

        var destination = plan.Route[_step];
        if (!terrain.CanMove(motion.Tile, destination))
            return false;
        var onward = _step + 1 < plan.Route.Count ? plan.Route[_step + 1] - destination : Vector2I.Zero;
        _stepSpeed = Stage == PredatorHuntStage.Stalk ? profile.StalkSpeed : profile.ChaseSpeed;
        motion.BeginStep(destination, onward);
        AdvanceStep(delta * hunter.Life.HP.Mobility);
        return true;
    }

    private void AdvanceStep(double delta)
    {
        if (motion.Advance(delta, _stepSpeed))
            _step++;
    }

    private List<Vector2I>? FindRoute(Vector2 preyPosition, Vector2I target, double penalty, int extra) =>
        navigation.FindRoute(motion.Tile, tile => CanReach(tile, preyPosition, target, navigation), profile.RouteLimit + extra, penalty);

    private bool CanReach(Vector2I from, Vector2 preyPosition, Vector2I target, GroundAnimalNavigation terrain)
    {
        if (((Vector2)from).DistanceSquaredTo(preyPosition) > profile.AttackReach * profile.AttackReach)
            return false;
        return from == target || terrain.CanMove(from, target);
    }

    private double BiomePenalty(double hunger) =>
        2 * (1 - Mathf.SmoothStep(profile.HungerThreshold, Math.Max(0.9, profile.HungerThreshold + 0.01), hunger));
    private double OutsideCost(Vector2I tile, double penalty) => navigation.IsInHabitat(tile) ? 0 : penalty;

}
