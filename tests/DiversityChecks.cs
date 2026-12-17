#if DEBUG
using System;
using System.Linq;
using System.Text.Json;
using Godot;
using Kinfield.Chunks;

namespace Kinfield.People;

// The catalog is shared: run in a dedicated headless process, never alongside a live game.
public sealed partial class DiversityChecks : RefCounted
{
    public bool Measure(WorldChunks world, string seed, int shift, int winPercent = 60, int contestants = 2)
    {
        var catalog = HumanTraits.Catalog;
        var original = catalog.Select(t => t.Requirements.ToArray()).ToArray();
        try
        {
            for (int i = 0; i < catalog.Count; i++)
            for (int j = 0; j < original[i].Length; j++)
            {
                var rule = original[i][j];
                int distance = Math.Max(0, Math.Abs(rule.Threshold - 50) + shift);
                int threshold = 50 + Math.Sign(rule.Threshold - 50) * distance;
                catalog[i].Requirements[j] = rule with { Threshold = threshold };
            }
            world.Generate(seed, new Vector2I(128, 128), 22);
            var humans = world.GetHumans();
            var env = humans.Environment;
            var families = env.Families.Trial;
            families.WinChance = winPercent / 100.0;
            families.ThreeWay = contestants == 3;
            GD.Print("Founders ", JsonSerializer.Serialize(env.Humans.Select(h =>
                HumanAttributes.Genes.Select(g => (int)h.Attributes[g]))));
            for (int year = 0; year <= 250; year += 25)
            {
                if (year > 0) world.AdvanceSteps(1.0 / 30, 25 * 30 * (int)HumanLife.SecondsPerYear);
                var living = env.Humans.Where(h => h.Death == HumanDeath.None).ToArray();
                var counts = catalog.ToDictionary(t => t.Name, t => living.Count(h => h.Traits.Has(t.Trait)));
                var combinations = living.GroupBy(h => h.Traits).Select(group => group.Count()).ToArray();
                var cohorts = humans.FamilyGenerations().Select(group => new {
                    generation = group["generation"].AsInt32() + 1,
                    size = group["total"].AsInt32(), diversity = group["diversity"].AsDouble()
                });
                GD.Print("Metrics ", JsonSerializer.Serialize(new {
                    seed, shift, year, alive = living.Length, births = env.Humans.Count - 22,
                    fitness = living.Length == 0 ? (double?)null : living.Average(HumanGenetics.Fitness),
                    counts, combinations, cohorts, winPercent,
                    families.SinglePairs, families.Ties, families.Contests, families.FitterWins,
                    pedigree = Pedigree(env), contestants,
                    families.FirstRank, families.SecondRank, families.ThirdRank, families.ThreeWayTies
                }));
            }
            return true;
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            return false;
        }
        finally
        {
            for (int i = 0; i < catalog.Count; i++)
                original[i].CopyTo(catalog[i].Requirements, 0);
        }
    }

    // SBX mixes scores: count genealogical ancestors, not parental anchor bits.
    private static object Pedigree(HumanEnvironment env)
    {
        var ancestors = new uint[env.Humans.Count];
        var children = new int[env.Humans.Count];
        uint represented = 0;
        foreach (var person in env.Humans)
        {
            if (person.Id < 22) ancestors[person.Id] = 1u << person.Id;
            foreach (var parent in person.Parents)
            {
                ancestors[person.Id] |= ancestors[parent.Id];
                children[parent.Id]++;
            }
            if (person.Death == HumanDeath.None) represented |= ancestors[person.Id];
        }
        return new {
            founders = System.Numerics.BitOperations.PopCount(represented),
            offspring = children.Where(n => n > 0).OrderDescending().ToArray()
        };
    }
}
#endif
