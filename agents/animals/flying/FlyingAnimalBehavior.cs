using System;
using System.Collections.Generic;
using Godot;
using Kinfield.AI.Fsm;
using Kinfield.AI.Utility;
using Kinfield.Entities;

namespace Kinfield.Simulation;

internal sealed class FlyingAnimalBehavior
{
    private readonly FlyingAnimalMotion _flight;
    private readonly Random _random;
    private readonly StateMachine<FlyingAnimalBehavior> _machine;
    private readonly List<(Action Action, double Score)> _options = new(4);
    private bool _ready;
    private EntityFlight Settings => Profile.Flight!;
    private EntityRates Rates => Profile.Rates;

    internal FlyingAnimalBehavior(EntityProfile profile, Vector2I perch, IReadOnlyList<Vector2I> perches, Random random,
        double age = 0, Func<Vector2I, bool> perchOccupied = null)
    {
        Profile = profile;
        Perches = perches;
        _random = random;
        Life = new(profile, age);
        Hunger = Rates.InitialHunger;
        Fatigue = Rates.InitialFatigue;
        _flight = new(perch, perches, Settings, Rates.TilesPerSecond, random, perchOccupied);
        _machine = new(this, new PerchedState(Action.Idle, Draw(Settings.InitialPauseMin, Settings.InitialPauseMax)));
    }

    internal void Bind(FlyingAnimalPopulation birds) => _flight.Bind(birds.IsOccupied);

    internal EntityProfile Profile { get; }
    internal IReadOnlyList<Vector2I> Perches { get; }
    internal AnimalLife Life { get; }
    internal Vector2 Position => _flight.Position;
    internal Vector2I Destination => _flight.Destination;
    internal bool IsPerched => !_flight.Airborne;
    internal float Altitude => _flight.Altitude;
    internal FlyingAnimalPose Pose => _flight.Airborne ? _flight.Pose : ((FlyingAnimalState)_machine.Current).Pose;
    internal double FlightPoseTime => _flight.PoseTime;
    internal double Hunger { get; private set; }
    internal double Fatigue { get; private set; }
    internal bool CanBreed => IsPerched && Life.CanBreed(Hunger, Fatigue, 0);

    internal void Tick(double delta)
    {
        if (Life.DeathCause != null)
            return;
        double hungerBefore = Hunger;
        Hunger = Math.Min(1, Hunger + Rates.HungerPerSecond * delta);
        if (!IsPerched)
            Fatigue = Math.Min(1, Fatigue + Rates.TravelFatiguePerSecond * delta);
        else if (_machine.Current is PerchedState { Activity: Action.Rest } && !_ready)
            Fatigue = Math.Max(0, Fatigue - Rates.RestRecoveryPerSecond * delta);
        if (_ready)
            Decide();
        _machine.Tick(delta);
        Life.Advance(delta, hungerBefore, Hunger, _machine.Current is PerchedState { Activity: Action.Rest } ? 2 : 1);
    }

    private void Decide()
    {
        _ready = false;
        _options.Clear();
        _options.Add((Action.Idle, Settings.IdleUtility));
        if (_flight.CanStart())
            _options.Add((Action.Fly, Settings.FlightUtility * (1 - Fatigue)));
        if (Fatigue >= Rates.RestFatigue)
            _options.Add((Action.Rest, Fatigue));
        if (Hunger >= Rates.GrazeHunger)
            _options.Add((Action.Feed, Hunger));
        var best = UtilitySelector.SelectBest(_options, static option => option.Score, _options[0]);
        FlyingAnimalState next = best.Action switch
        {
            Action.Fly => new FlyingState(),
            Action.Rest => new PerchedState(Action.Rest, Rates.RestMinimumSeconds),
            Action.Feed => new PerchedState(Action.Feed, Rates.GrazeSeconds),
            _ => new PerchedState(Action.Idle, Draw(Settings.IdlePauseMin, Settings.IdlePauseMax)),
        };
        _machine.TransitionTo(next);
    }

    private double Draw(double minimum, double maximum) => minimum + (maximum - minimum) * _random.NextDouble();
    private enum Action { Idle, Fly, Rest, Feed }

    private abstract class FlyingAnimalState : IState<FlyingAnimalBehavior>
    {
        internal virtual FlyingAnimalPose Pose => FlyingAnimalPose.Idle;
        public virtual void Enter(FlyingAnimalBehavior bird) { }
        public abstract void Tick(FlyingAnimalBehavior bird, double delta);
        public void Exit(FlyingAnimalBehavior bird) { }
    }

    private sealed class FlyingState : FlyingAnimalState
    {
        public override void Enter(FlyingAnimalBehavior bird) => bird._flight.Start();

        public override void Tick(FlyingAnimalBehavior bird, double delta)
        {
            bird._flight.Tick(delta);
            bird._ready = bird.IsPerched;
        }
    }

    private sealed class PerchedState(Action action, double duration) : FlyingAnimalState
    {
        private FlyingAnimalPose _pose;
        private double _elapsed;
        internal Action Activity => action;
        internal override FlyingAnimalPose Pose => _pose;

        public override void Tick(FlyingAnimalBehavior bird, double delta)
        {
            _elapsed += delta;
            if (_elapsed >= duration)
            {
                if (action == Action.Feed)
                    bird.Hunger = Math.Max(0, bird.Hunger - bird.Rates.GrazeRelief);
                _pose = FlyingAnimalPose.Idle;
                bird._ready = true;
                return;
            }
            if (_elapsed >= bird.Settings.IdleLeadSeconds && _elapsed < duration - bird.Settings.IdleTailSeconds)
                _pose = action == Action.Feed ? FlyingAnimalPose.Feed : action == Action.Rest ? FlyingAnimalPose.Rest : FlyingAnimalPose.Idle;
            else
                _pose = FlyingAnimalPose.Idle;
        }
    }
}
