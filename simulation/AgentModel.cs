using System;
using System.Collections.Generic;
using System.Linq;

namespace Kinfield.Simulation;

public sealed class AgentModel
{
    public IReadOnlyList<Agent> Agents { get; }
    public int StepNumber { get; private set; }
    public double Food { get; private set; }

    public AgentModel(IEnumerable<AgentSeed> population, double initialFood)
    {
        ArgumentNullException.ThrowIfNull(population);
        if (!double.IsFinite(initialFood) || initialFood is < 0.0 or > 1.0)
            throw new ArgumentOutOfRangeException(nameof(initialFood));

        Agents = Array.AsReadOnly(population.Select(seed => new Agent(seed)).ToArray());
        Food = initialFood;
    }

    public void Step()
    {
        // Every agent observes the same food supply before any agent acts.
        foreach (var agent in Agents)
            agent.Decide(Food);

        var requested = 0.0;
        var produced = 0.0;
        foreach (var agent in Agents)
        {
            agent.Act();
            requested += agent.FoodRequested;
            produced += agent.FoodProduced;
        }

        // Split scarce food in proportion to demand. Newly collected food is available next step.
        var consumed = Math.Min(requested, Food);
        var fulfilledShare = requested > 0.0 ? consumed / requested : 0.0;
        foreach (var agent in Agents)
            agent.ReceiveFood(agent.FoodRequested * fulfilledShare);

        Food = Math.Min(1.0, Food - consumed + produced);
        StepNumber++;
    }
}
