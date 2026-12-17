#if DEBUG
using System;
using System.Linq;
using System.Text.Json;
using Godot;
using Kinfield.Chunks;

namespace Kinfield.People;

public sealed partial class FitnessChecks : RefCounted
{
    private const double Year = HumanLife.SecondsPerYear;

    private static double Condition(HumanAgent h) =>
        Math.Cbrt(h.Needs.Health * (1 - h.Needs.Hunger) * (1 - h.Needs.Fatigue));

    public bool Measure(WorldChunks world, string seed, string arm)
    {
        try
        {
            var (age, efficiency, condition, reference) = arm switch
            {
                "baseline" => (0.4, 0.4, 0.2, 90),
                "no-age" => (0.0, 0.8, 0.2, 90),
                "efficiency" => (0.2, 0.6, 0.2, 90),
                "age" => (0.6, 0.2, 0.2, 90),
                "condition" => (0.2, 0.4, 0.4, 90),
                "reference120" => (0.4, 0.4, 0.2, 120),
                "individual" => (0.4, 0.4, 0.2, (int?)null),
                _ => throw new ArgumentException($"Unknown fitness arm: {arm}")
            };
            double Score(HumanAgent h) => age * Math.Clamp(h.Life.Age / (reference * Year ?? h.MaximumAge), 0, 1)
                + efficiency * HumanGenetics.Efficiency(h) + condition * Condition(h);

            world.Generate(seed, new Vector2I(128, 128), 22);
            var humans = world.GetHumans();
            var env = humans.Environment;
            // Change only the tournament ranking. Reports always use the gameplay score.
            var trial = env.Families.Trial;
            if (arm != "baseline") trial.Fitness = Score;
            GD.Print("Founders ", JsonSerializer.Serialize(env.Humans.Select(h =>
                HumanAttributes.Genes.Select(g => (int)h.Attributes[g]))));
            for (int year = 0; year <= 250; year += 25)
            {
                if (year > 0) world.AdvanceSteps(1.0 / 30, 25 * 30 * (int)Year);
                var living = env.Humans.Where(h => h.Death == HumanDeath.None).ToArray();
                var adults = living.Where(h => h.Life.Stage == HumanStage.Adult).ToArray();
                var children = env.Humans.Where(h => h.Parents.Count == 2).ToArray();
                var parentAges = children.SelectMany(h => h.Parents.Select(p =>
                    (h.BirthTime.Value - p.BirthTime.Value) / Year));
                var cohorts = humans.FamilyGenerations().Select(group => new {
                    generation = group["generation"].AsInt32() + 1,
                    size = group["total"].AsInt32(), diversity = group["diversity"].AsDouble(),
                    means = group["means"].AsGodotDictionary().ToDictionary(
                        entry => entry.Key.AsString(), entry => entry.Value.AsDouble())
                });
                if (arm == "baseline" && living.Any(h => Score(h) != HumanGenetics.Fitness(h)))
                    throw new InvalidOperationException("Baseline score mismatch");
                GD.Print("Metrics ", JsonSerializer.Serialize(new {
                    arm, seed, year, alive = living.Length, births = children.Length,
                    fitness = living.Average(h => (double?)HumanGenetics.Fitness(h)),
                    meanAge = living.Average(h => (double?)h.Life.Age / Year),
                    adultEfficiency = adults.Average(h => (double?)HumanGenetics.Efficiency(h)),
                    adultCondition = adults.Average(h => (double?)Condition(h)),
                    parentAge = parentAges.Cast<double?>().Average(),
                    lifespan = children.Average(h => (double?)h.MaximumAge / Year),
                    generation = living.Average(h => (double?)h.Generation + 1),
                    trial.Contests, trial.FitterWins, cohorts,
                    completed = year == 250 ? CompletedLives(children) : null
                }));
            }
            return true;
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            return false;
        }
    }

    // At year 250, everyone born by year 125 has passed even the 120-year limit.
    private static object CompletedLives(HumanAgent[] children)
    {
        var early = children.Where(h => h.BirthTime <= 125 * Year).ToArray();
        if (early.Any(h => !h.DeathTime.HasValue))
            throw new InvalidOperationException("Incomplete lifespan in the early cohort");
        var offspring = children.SelectMany(h => h.Parents).ToLookup(p => p.Id);
        return new {
            count = early.Length,
            limit = early.Average(h => (double?)h.MaximumAge / Year),
            observed = early.Average(h => (h.DeathTime - h.BirthTime) / Year),
            shortCount = early.Count(h => h.MaximumAge < 90 * Year),
            shortBirths = early.Where(h => h.MaximumAge < 90 * Year).Sum(h => offspring[h.Id].Count()),
            totalBirths = early.Sum(h => offspring[h.Id].Count())
        };
    }
}
#endif
