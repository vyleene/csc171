#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Kinfield.AI.Fsm;

namespace Kinfield.Simulation;

public sealed partial class GroundAnimalBehavior
{
    private void Start(Choice choice, bool guided = false)
    {
        if (choice.Route is List<Vector2I> route)
            _navigation.VaryRoute(Tile, route, _routeRandom, preserveHabitat: true);
        ActiveState next = choice.Action switch
        {
            GroundAnimalAction.Idle => new IdleState(choice),
            GroundAnimalAction.Roam => new RoamState(choice, guided),
            GroundAnimalAction.Graze => new GrazeState(choice),
            GroundAnimalAction.Rest => new RestState(choice),
            GroundAnimalAction.Produce => new ProduceState(choice),
            GroundAnimalAction.Flee => new FleeState(choice),
            GroundAnimalAction.Hunt => new HuntState(choice),
            _ => throw new ArgumentOutOfRangeException(nameof(choice)),
        };
        _machine.TransitionTo(next);
        _decisionRemaining = Rates.DecisionSeconds;
    }

    private void Finish()
    {
        if (Current == null)
            return;
        _machine.TransitionTo(WaitingState.Instance);
        _decisionRemaining = 0;
    }

    // A waiting agent looks idle but has not committed to an idle action.
    private sealed class WaitingState : IState<GroundAnimalBehavior>
    {
        internal static readonly WaitingState Instance = new();
        public void Enter(GroundAnimalBehavior agent) { }
        public void Tick(GroundAnimalBehavior agent, double delta) { }
        public void Exit(GroundAnimalBehavior agent) => agent._motion.EndRoute();
    }

    private abstract class ActiveState(Choice choice) : IState<GroundAnimalBehavior>
    {
        internal Choice Choice { get; } = choice;
        internal double Elapsed { get; private set; }
        internal virtual bool BlocksUtility => false;
        internal virtual double FatigueRate(GroundAnimalBehavior agent) => agent.Rates.IdleFatiguePerSecond;

        public virtual void Enter(GroundAnimalBehavior agent) { }
        public virtual void Exit(GroundAnimalBehavior agent) => agent._motion.EndRoute();

        public void Tick(GroundAnimalBehavior agent, double delta)
        {
            Elapsed += delta;
            Execute(agent, delta);
        }

        protected abstract void Execute(GroundAnimalBehavior agent, double delta);
    }

    private sealed class IdleState(Choice choice) : ActiveState(choice)
    {
        protected override void Execute(GroundAnimalBehavior agent, double delta)
        {
            if (Elapsed >= agent.Rates.DecisionSeconds)
                agent.Finish();
        }
    }

    private sealed class ProduceState(Choice choice) : ActiveState(choice)
    {
        internal override bool BlocksUtility => true;

        protected override void Execute(GroundAnimalBehavior agent, double delta)
        {
            if (Elapsed < 2) return;
            agent.HasProduce = true;
            agent._productiveTime = 0;
            agent.Hunger = Math.Min(1, agent.Hunger + 0.10);
            agent.Finish();
        }
    }

    private sealed class RestState(Choice choice) : ActiveState(choice)
    {
        internal override bool BlocksUtility => true;
        internal override double FatigueRate(GroundAnimalBehavior agent) => -agent.Rates.RestRecoveryPerSecond;

        protected override void Execute(GroundAnimalBehavior agent, double delta)
        {
            if (Elapsed >= agent.Rates.RestMinimumSeconds && agent.Fatigue <= agent.Rates.RestEndFatigue)
                agent.Finish();
        }
    }

    private abstract class RouteState(Choice choice) : ActiveState(choice)
    {
        private int _step;
        internal override double FatigueRate(GroundAnimalBehavior agent) => agent.Rates.TravelFatiguePerSecond;
        protected virtual float SpeedMultiplier(GroundAnimalBehavior agent) => 1;

        protected override void Execute(GroundAnimalBehavior agent, double delta)
        {
            var route = Choice.Route;
            var destination = route[_step];
            if (agent.IsAtTile)
            {
                var navigation = this is FleeState && agent._terrain != null && agent.NearVillage(agent.Tile)
                    ? agent._terrain : agent._navigation;
                if (!navigation.CanMove(agent.Tile, destination))
                {
                    agent.Finish();
                    return;
                }
                var onward = _step + 1 < route.Count ? route[_step + 1] - destination : Vector2I.Zero;
                agent._motion.BeginStep(destination, onward);
            }

            var previous = agent.Position;
            if (!agent._motion.Advance(delta * agent.Life.HP.Mobility, SpeedMultiplier(agent)))
                return;
            OnStep(agent, previous);
            if (++_step == route.Count)
                OnArrival(agent);
        }

        protected virtual void OnStep(GroundAnimalBehavior agent, Vector2 previous) { }
        protected abstract void OnArrival(GroundAnimalBehavior agent);
    }

    private sealed class RoamState(Choice choice, bool guided) : RouteState(choice)
    {
        internal bool Guided { get; } = guided;

        public override void Enter(GroundAnimalBehavior agent)
        {
            agent.RememberRoamTile();
            if (Choice.Route.Count == 1)
                agent._roamPause = StallPause;
        }

        protected override void OnStep(GroundAnimalBehavior agent, Vector2 previous)
        {
            agent._roamHeading = previous.DirectionTo(agent.Position);
            agent.RememberRoamTile();
        }

        protected override void OnArrival(GroundAnimalBehavior agent)
        {
            agent._roamPause = Math.Max(agent._roamPause, 1.2 + 1.4 * agent._random.NextDouble());
            agent.Finish();
        }
    }

    private sealed class FleeState(Choice choice) : RouteState(choice)
    {
        internal override double FatigueRate(GroundAnimalBehavior agent) => agent.Rates.FleeFatiguePerSecond;
        protected override float SpeedMultiplier(GroundAnimalBehavior agent) =>
            agent.Rates.FleeSpeedMultiplier * (1 - 0.35f * Mathf.SmoothStep(0.65f, 1f, (float)agent.Fatigue));

        protected override void OnArrival(GroundAnimalBehavior agent)
        {
            agent._roamPause = Math.Max(agent._roamPause, StallPause);
            agent._returnRetry = Math.Max(agent._returnRetry, StallPause);
            agent.Finish();
        }
    }

    private sealed class GrazeState(Choice choice) : RouteState(choice)
    {
        private double _feedingTime;
        internal bool IsFeeding { get; private set; } = choice.Route.Count == 0;
        internal override bool BlocksUtility => IsFeeding;
        internal override double FatigueRate(GroundAnimalBehavior agent) =>
            IsFeeding ? agent.Rates.IdleFatiguePerSecond : base.FatigueRate(agent);

        protected override void Execute(GroundAnimalBehavior agent, double delta)
        {
            if (!IsFeeding)
            {
                base.Execute(agent, delta);
                return;
            }
            _feedingTime += delta;
            if (_feedingTime < agent.Rates.GrazeSeconds)
                return;
            if (agent._consumeForage(Choice.Target))
                agent.Feed(agent.Rates.GrazeRelief);
            agent.Finish();
        }

        protected override void OnArrival(GroundAnimalBehavior agent)
        {
            IsFeeding = true;
            agent._motion.EndRoute();
        }
    }

    private sealed class HuntState(Choice choice) : ActiveState(choice)
    {
        internal override bool BlocksUtility => true;
        internal override double FatigueRate(GroundAnimalBehavior agent) =>
            agent._hunt!.Stage is PredatorHuntStage.Charge or PredatorHuntStage.Stalk
                ? agent.Rates.TravelFatiguePerSecond : agent.Rates.IdleFatiguePerSecond;

        public override void Enter(GroundAnimalBehavior agent) => agent._hunt!.Start(Choice.Hunt!);

        public override void Exit(GroundAnimalBehavior agent)
        {
            agent._hunt!.Finish();
            base.Exit(agent);
        }

        protected override void Execute(GroundAnimalBehavior agent, double delta)
        {
            var hunt = agent._hunt!;
            if (hunt.Advance(agent, delta))
                return;
            if (hunt.Stage == PredatorHuntStage.Feed && agent._outsideSeconds > 0)
                agent._roamPause = Math.Max(agent._roamPause, 8 - agent._outsideSeconds);
            agent.Finish();
        }
    }
}
