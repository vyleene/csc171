using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.People;
using Batch = Godot.Collections.Dictionary;

namespace Kinfield.Entities;

public sealed partial class WorldHumans
{
    // Year one is captured immediately after seeding, before any placements.
    // Keep the samples free of Godot objects for worker ticks and SnapshotCodec.
    private readonly List<PopulationSample> _history = [];

    private sealed class PopulationSample
    {
        internal int Year, Alive, Latest, Unexpressed;
        internal double Fitness;
        internal int[] Counts = new int[HumanTraits.Catalog.Count];

        internal Batch Export()
        {
            Batch counts = new();
            foreach (var trait in HumanTraits.Catalog)
                counts[trait.Name] = Counts[trait.Index];
            return new()
            {
                ["year"] = Year, ["alive"] = Alive, ["latest"] = Latest,
                ["fitness"] = Fitness, ["unexpressed"] = Unexpressed,
                ["counts"] = counts, ["total_traits"] = Counts.Sum(),
            };
        }
    }

    internal void UpgradeTraitHistory()
    {
        // Old yearly counts describe unrelated traits. Reconstruct cohorts
        // from recorded lifetimes where possible, preserving fitness and totals.
        foreach (var sample in _history)
        {
            sample.Counts = new int[HumanTraits.Catalog.Count];
            sample.Unexpressed = 0;
        }
        foreach (var human in _environment.Humans)
        {
            // Founders are present in year one; adult placements join after
            // that year's sample. Version 19 lacks dates for archived people.
            if (human.BirthTime == null && human.Origin != EntryOrigin.Founder) continue;
            double arrival = human.Origin == EntryOrigin.Placement
                ? human.BirthTime.Value + HumanLife.AdultAge : human.BirthTime ?? 0;
            int first = human.Origin == EntryOrigin.Founder ? 0
                : human.Origin == EntryOrigin.Placement ? 1 + (int)((arrival + 1e-7) / HumanLife.SecondsPerYear)
                : (int)System.Math.Ceiling((arrival - 1e-7) / HumanLife.SecondsPerYear);
            for (int i = first; i < _history.Count; i++)
            {
                var sample = _history[i];
                if (human.DeathTime is { } death && death <= (sample.Year - 1) * HumanLife.SecondsPerYear + 1e-7) break;
                if (i > 0 && human.Death != HumanDeath.None && human.DeathTime == null) break;
                if (human.Traits == HumanTrait.None) sample.Unexpressed++;
                foreach (var trait in HumanTraits.Catalog)
                    if (human.Traits.Has(trait.Trait)) sample.Counts[trait.Index]++;
            }
        }
    }

    private PopulationSample MeasurePopulation()
    {
        var sample = new PopulationSample { Year = WorldYear() };
        foreach (var human in _environment.Humans)
        {
            if (human.Death != HumanDeath.None) continue;
            sample.Alive++;
            sample.Latest = System.Math.Max(sample.Latest, human.Generation + 1);
            sample.Fitness += HumanGenetics.Fitness(human);
            if (human.Traits == HumanTrait.None) sample.Unexpressed++;
            foreach (var trait in HumanTraits.Catalog)
                if (human.Traits.Has(trait.Trait)) sample.Counts[trait.Index]++;
        }
        if (sample.Alive > 0) sample.Fitness /= sample.Alive;
        return sample;
    }

    public Batch EvolutionPopulation()
    {
        var data = MeasurePopulation().Export();
        data["founders"] = _history[0].Export();
        return data;
    }

    public Godot.Collections.Array<Batch> EvolutionHistory()
    {
        Godot.Collections.Array<Batch> result = [];
        foreach (var sample in _history) result.Add(sample.Export());
        return result;
    }

    public Batch EvolutionLineages() => TraceLineages(_environment.Humans,
        _history.Select(s => (s.Year, s.Alive)));

    // IDs are append-only: both parents have already been processed at each birth.
    // Derive the report on demand, without storing a second pedigree in the save.
    internal static Batch TraceLineages(IReadOnlyList<HumanAgent> roster,
        IEnumerable<(int Year, int Alive)> history)
    {
        int genes = HumanAttributes.Genes.Length;
        var ancestry = new HashSet<int>[roster.Count];
        var sources = new int[roster.Count * genes];
        var positions = new int[roster.Count];
        var descendants = new int[roster.Count];
        var children = new int[roster.Count];
        var living = new List<HumanAgent>();
        foreach (var person in roster)
        {
            int id = person.Id;
            bool alive = person.Death == HumanDeath.None;
            if (alive) living.Add(person);
            if (person.Parents.Count == 0)
            {
                ancestry[id] = [id];
                System.Array.Fill(sources, id, id * genes, genes);
            }
            else
            {
                // Birth records store mother first and father second. A mutation
                // or budget adjustment never changes the source at that position.
                int mother = person.Parents[0].Id, father = person.Parents[1].Id;
                children[mother]++;
                children[father]++;
                ancestry[id] = new(ancestry[mother]);
                ancestry[id].UnionWith(ancestry[father]);
                if (alive)
                    foreach (int origin in ancestry[id]) descendants[origin]++;
                for (int g = 0; g < genes; g++)
                {
                    int parent = (person.Inheritance.FatherAttributes & (1 << g)) == 0 ? mother : father;
                    sources[id * genes + g] = sources[parent * genes + g];
                }
            }
            if (alive)
                for (int g = 0; g < genes; g++) positions[sources[id * genes + g]]++;
        }

        int lost = 0, absent = 0, total = living.Count * genes;
        Godot.Collections.Array<Batch> origins = [];
        foreach (var person in roster.Where(h => h.Parents.Count == 0))
        {
            int id = person.Id;
            bool extinct = person.Death != HumanDeath.None && descendants[id] == 0;
            if (extinct) lost++;
            if (positions[id] == 0) absent++;
            origins.Add(new()
            {
                ["index"] = id, ["id"] = person.PopulationId, ["name"] = person.Name.Full, ["origin"] = person.Origin.ToString(),
                ["alive"] = person.Death == HumanDeath.None, ["lost"] = extinct,
                ["children"] = children[id], ["descendants"] = descendants[id],
                ["positions"] = positions[id], ["share"] = total == 0 ? 0 : (double)positions[id] / total,
            });
        }

        // The largest relative decline compares each yearly census with its
        // preceding high, not necessarily the largest population ever reached.
        int peak = 0, peakYear = 0, from = 0, to = 0, start = 0, end = 0;
        double decline = 0;
        foreach (var (year, count) in history)
        {
            if (count > peak) (peak, peakYear) = (count, year);
            if (peak == 0 || (double)(peak - count) / peak <= decline) continue;
            decline = (double)(peak - count) / peak;
            (from, to, start, end) = (peak, count, peakYear, year);
        }
        int credits = children.Sum();
        // Inverse concentration: number of equally prolific parents that would
        // give the observed sum of squared shares of all parent-child links.
        double effective = credits == 0 ? 0 : (double)credits * credits / children.Sum(n => (double)n * n);
        return new()
        {
            ["origins"] = origins, ["alive"] = living.Count, ["positions"] = total,
            ["lost"] = lost, ["absent"] = absent, ["parents"] = children.Count(n => n > 0),
            ["births"] = credits / 2, ["effective_parents"] = effective,
            ["diversity"] = living.Count == 0 ? 0 : Diversity(living),
            ["decline"] = decline, ["peak"] = from, ["trough"] = to,
            ["peak_year"] = start, ["trough_year"] = end,
        };
    }
}
