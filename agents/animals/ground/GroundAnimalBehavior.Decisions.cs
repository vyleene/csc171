#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using System.Linq;
using Kinfield.AI.Utility;
using Kinfield.People;

namespace Kinfield.Simulation;

public sealed partial class GroundAnimalBehavior
{
    private readonly List<Choice> _choices = new(6);

    private void Decide(IReadOnlyList<Vector2> threats, float nearestThreatSquared, Func<Vector2I, bool> hasForage,
        IReadOnlyList<GroundAnimalBehavior> animals, Func<Vector2I, int>? foragePenalty, HumanEnvironment? humans)
    {
        _decisionRemaining = Rates.DecisionSeconds;
        if (_herdTarget is { } herdTarget && Danger < EmergencyDanger)
        {
            FollowHerdTarget(herdTarget);
            return;
        }
        if (Current is { BlocksUtility: true })
            return;
        if (Danger == 0 && _repelledFor <= 0 && humans != null
            && _hunt?.CloseEncounter(this, humans) is { } warning)
        {
            Start(new(GroundAnimalAction.Hunt, warning.PreyTile, 1, [], warning));
            return;
        }
        // Patrol a bounded range when fed, but follow food outside it when hungry.
        if (Danger == 0 && _repelledFor <= 0 && _returnRetry <= 0 && Action == GroundAnimalAction.Idle
            && _territory is { } den && Profile.Hunt?.HumanHungerThreshold != null
            && Hunger < Profile.Hunt.HungerThreshold && Fatigue < Rates.RestFatigue
            && (Tile - den).LengthSquared() > 100)
        {
            if (NearVillage(den)) _territory = Tile;
            else if (_navigation.FindRoute(Tile, t => (t - den).LengthSquared() <= 16, 36) is { Count: > 0 } back)
            {
                Start(new(GroundAnimalAction.Roam, back[^1], 0.5, back));
                return;
            }
            _returnRetry = 8;
        }
        if (Danger == 0 && (Profile.Hunt == null || Hunger < Profile.Hunt.HungerThreshold) && TryReturnHome())
            return;

        _choices.Clear();
        _choices.Add(new(GroundAnimalAction.Idle, Tile, Score(GroundAnimalAction.Idle, Hunger), []));
        if (Danger < EmergencyDanger)
        {
            if (Fatigue >= Rates.RestFatigue || (Life.HP.SeriouslyInjured && Hunger < 0.5))
                _choices.Add(new(GroundAnimalAction.Rest, Tile, Score(GroundAnimalAction.Rest, Hunger), []));

            bool foundFood = false;
            if (Rates.EatsForage && Hunger >= Rates.GrazeHunger && _foodRetry <= 0
                && Action != GroundAnimalAction.Graze)
            {
                double penalty = 2 * (1 - Mathf.SmoothStep(Rates.GrazeHunger, Math.Max(0.9, Rates.GrazeHunger + 0.01), Hunger));
                var meal = _navigation.FindRoute(Tile, hasForage, 24, penalty, foragePenalty);
                foundFood = meal != null;
                if (meal != null)
                {
                    var target = meal.Count == 0 ? Tile : meal[^1];
                    _choices.Add(new(GroundAnimalAction.Graze, target, Score(GroundAnimalAction.Graze, Hunger), meal));
                }
                else
                    _foodRetry = 4;
            }

            if (!foundFood && _repelledFor <= 0 && Species is AnimalSpecies.Wolf or AnimalSpecies.Lion
                && Hunger >= 0.58 && _trailRetry <= 0 && Action == GroundAnimalAction.Idle
                && Fatigue < Rates.RestFatigue && FollowGameTrail(animals)) return;

            if (_roamPause <= 0 && Action != GroundAnimalAction.Roam)
            {
                var roam = _navigation.FindRoamRoute(Tile, _roamHeading, _recentRoamTiles, _random);
                if (roam != null)
                {
                    // High hunger should not prevent exploring when there is no reachable food.
                    double roamHunger = foundFood ? Hunger : Math.Min(Hunger, Rates.GrazeHunger);
                    _choices.Add(new(GroundAnimalAction.Roam, roam[^1], Score(GroundAnimalAction.Roam, roamHunger), roam));
                }
                else
                    _roamPause = StallPause;
            }
            if (_repelledFor <= 0 && !(foundFood && Species == AnimalSpecies.Wolf && Hunger >= 0.9)
                && _hunt?.FindPlan(this, animals, humans) is { } hunt)
                _choices.Add(new(GroundAnimalAction.Hunt, hunt.PreyTile, Score(GroundAnimalAction.Hunt, Hunger), [], hunt));
        }
        if (Danger > 0 && Escape(threats, nearestThreatSquared) is { } escape)
            _choices.Add(new(GroundAnimalAction.Flee, escape, Danger, [escape]));

        var best = UtilitySelector.SelectBest(_choices, static choice => choice.Score, _choices[0],
            static (candidate, current) => candidate.Action.CompareTo(current.Action));
        _choices.Clear();
        if (Current is { } current
            && ((Action == best.Action && (Action == GroundAnimalAction.Roam || current.Choice.Target == best.Target))
                || current.Elapsed < 0.65 || best.Score <= Score(Action, Hunger) + 0.12))
            return;
        Start(best);
    }

    private double Score(GroundAnimalAction action, double hunger) => action switch
    {
        GroundAnimalAction.Roam => 0.30 * (1 - hunger) * (1 - Fatigue) * (1 - Danger),
        GroundAnimalAction.Graze => hunger * (1 - Danger),
        GroundAnimalAction.Hunt => (hunger + 0.08) * (1 - Danger),
        GroundAnimalAction.Rest => Math.Max(Fatigue, Life.HP.SeriouslyInjured && hunger < 0.5 ? 0.65 : 0) * (1 - Danger),
        GroundAnimalAction.Flee => Danger,
        _ => 0.01,
    };

    private float ThreatDistanceSquared(Vector2 point, IReadOnlyList<Vector2> threats)
    {
        var position = Position;
        bool atPosition = point == position;
        float closest = _repelledFor > 0 ? point.DistanceSquaredTo(_defender) : float.PositiveInfinity;
        for (int index = 0; index < threats.Count; index++)
        {
            var threat = threats[index];
            float fromAnimal = position.DistanceSquaredTo(threat);
            if (fromAnimal <= ThreatQueryRadius * ThreatQueryRadius)
                closest = Math.Min(closest, atPosition ? fromAnimal : point.DistanceSquaredTo(threat));
        }
        return closest;
    }

    private Vector2I? Escape(IReadOnlyList<Vector2> threats, float nearestThreatSquared)
    {
        Vector2I? best = null;
        float bestDistance = nearestThreatSquared;
        Span<Vector2I> neighbors = stackalloc Vector2I[8];
        foreach (var next in neighbors[.._navigation.Neighbors(Tile, neighbors)])
        {
            float distance = ThreatDistanceSquared(next, threats);
            if (distance > bestDistance)
            {
                best = next;
                bestDistance = distance;
            }
        }
        return best;
    }

    internal void SeekMate(Vector2I destination)
    {
        if (!IsAtTile || Action != GroundAnimalAction.Idle || _repelledFor > 0 || NearVillage(Tile)
            || Hunger >= 0.58 || _returnRetry > 0) return;
        _returnRetry = 12;
        var route = _navigation.FindRoute(Tile, t => (t - destination).LengthSquared() <= 36, 68);
        if (route is not { Count: > 0 }) return;
        _territory = route[^1];
        Start(new(GroundAnimalAction.Roam, route[^1], 0.55, route));
    }

    private bool FollowGameTrail(IReadOnlyList<GroundAnimalBehavior> animals)
    {
        // Follow a distant herd's last location in short legs. Live hunts still
        // require the normal search, reserve, range and contact checks.
        _trailRetry = 12;
        var tracks = new HashSet<Vector2I>();
        var hunt = Profile.Hunt!;
        foreach (var game in animals)
        {
            if (game.Life.DeathCause != null || game.Pasture != null || !hunt.Prey.Contains(game.Species)
                || !CanHunt(game.Species) || NearVillage(game.Tile)) continue;
            float distance = Position.DistanceSquaredTo(game.Position);
            if (distance <= hunt.SearchRadius * hunt.SearchRadius) return false;
            if (distance <= 52 * 52) tracks.Add(game.Tile);
        }
        if (tracks.Count == 0 || _navigation.FindRoute(Tile, tracks.Contains, 56) is not { Count: > 0 } route)
            return false;
        if (route.Count > 12) route.RemoveRange(12, route.Count - 12);
        Start(new(GroundAnimalAction.Roam, route[^1], Hunger, route));
        return true;
    }

    private bool TryReturnHome()
    {
        if (_outsideSeconds < 8 || _returnRetry > 0)
            return false;
        if (Action != GroundAnimalAction.Idle)
            return Current is RoamState roam && _navigation.IsInHabitat(roam.Choice.Target);
        var route = _navigation.FindRoute(Tile, _navigation.IsInHabitat, int.MaxValue);
        if (route is { Count: > 0 })
        {
            Start(new(GroundAnimalAction.Roam, route[^1], 1, route));
            return true;
        }
        _returnRetry = 4;
        return false;
    }

    private void FollowHerdTarget(Vector2I target)
    {
        if (Current is RoamState { Guided: true } roam && roam.Choice.Target == target)
            return;
        if (Tile == target)
        {
            if (Current == null || Action is not (GroundAnimalAction.Idle or GroundAnimalAction.Rest))
                Start(new(GroundAnimalAction.Rest, target, 1, []));
            return;
        }
        var route = _navigation.FindRoute(Tile, point => point == target, 21);
        if (route == null)
            Finish();
        else
            Start(new(GroundAnimalAction.Roam, target, 1, route), guided: true);
    }

    private readonly record struct Choice(GroundAnimalAction Action, Vector2I Target, double Score, IReadOnlyList<Vector2I> Route,
        PredatorHunt.Plan? Hunt = null);
}
