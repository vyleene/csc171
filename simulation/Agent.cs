using System;
using Kinfield.AI.Fsm;
using Kinfield.AI.Utility;

namespace Kinfield.Simulation;

public sealed class Agent
{
    private readonly Context _context = new();
    private readonly StateMachine<Context> _machine;
    private readonly UtilityOption<Context, IState<Context>>[] _options;

    public AgentKind Kind { get; }
    public double Energy => _context.Energy;
    public string Activity => _context.Activity;

    internal double FoodRequested => _context.FoodRequested;
    internal double FoodProduced => _context.FoodProduced;

    internal Agent(AgentSeed seed)
    {
        if (!double.IsFinite(seed.Energy) || seed.Energy is < 0.0 or > 1.0)
            throw new ArgumentOutOfRangeException(nameof(seed), "Initial energy must be between 0 and 1.");

        Kind = seed.Kind;
        _context.Energy = seed.Energy;

        var (collect, eat, collectBias) = Kind switch
        {
            AgentKind.Animal => (new CollectFoodState("Forage", 0.18, 0.12), new EatState("Feed", 0.25), 0.15),
            AgentKind.Human => (new CollectFoodState("Gather", 0.22, 0.20), new EatState("Eat", 0.30), 0.05),
            _ => throw new ArgumentOutOfRangeException(nameof(seed), "Unknown agent kind."),
        };

        _machine = new StateMachine<Context>(_context, collect);
        _options =
        [
            new(collect, context => collectBias + context.Energy),
            new(eat, context => context.AvailableFood > 0.0 ? 1.0 - context.Energy : 0.0),
        ];
    }

    internal void Decide(double availableFood)
    {
        _context.AvailableFood = availableFood;
        var next = UtilitySelector.Select(_context, _options, _machine.Current);
        _machine.TransitionTo(next);
    }

    internal void Act()
    {
        _context.FoodRequested = 0.0;
        _context.FoodProduced = 0.0;
        _machine.Tick(1.0);
    }

    internal void ReceiveFood(double amount) => _context.Energy = Math.Min(1.0, _context.Energy + amount);

    private sealed class Context
    {
        public double Energy { get; set; }
        public double AvailableFood { get; set; }
        public double FoodRequested { get; set; }
        public double FoodProduced { get; set; }
        public string Activity { get; set; } = string.Empty;
    }

    private sealed class CollectFoodState(string activity, double energyCost, double foodYield) : IState<Context>
    {
        public void Enter(Context context) => context.Activity = activity;

        public void Tick(Context context, double delta)
        {
            context.Energy = Math.Max(0.0, context.Energy - energyCost * delta);
            context.FoodProduced = foodYield * delta;
        }

        public void Exit(Context context) { }
    }

    private sealed class EatState(string activity, double foodPerStep) : IState<Context>
    {
        public void Enter(Context context) => context.Activity = activity;

        public void Tick(Context context, double delta) =>
            context.FoodRequested = Math.Min(1.0 - context.Energy, foodPerStep * delta);

        public void Exit(Context context) { }
    }
}
