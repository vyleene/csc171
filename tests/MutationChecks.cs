#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Kinfield.Chunks;
using Record = Kinfield.People.HumanGenetics.Inheritance;

namespace Kinfield.People;

public sealed partial class MutationChecks : RefCounted
{
    private static readonly double[] Rates = [0, 1.0 / 24, 1.0 / 12, 1.0 / 6];
    private static readonly int[] Magnitudes = [1, 5, 10, 15, 20];
    // The archived rate and magnitude studies predate the gameplay index change.
    private const int StudyEta = 10;

    private sealed class Counts(int maximum = HumanGenetics.MaxStep)
    {
        public int Attempts { get; private set; }
        public int Positive { get; private set; }
        public int Clipped { get; private set; }
        public int Changed { get; private set; }
        public int Repaired { get; private set; }
        public int AbsoluteStep { get; private set; }
        public int AbsoluteAfterClip { get; private set; }

        public void Add(Record record, HumanAttributes child)
        {
            int total = 0;
            foreach (var gene in HumanAttributes.Genes)
            {
                int i = (int)gene, before = record.SbxScores[i], step = record.Steps?[i] ?? 0;
                if (Math.Abs(step) > maximum ||
                    ((record.MutatedAttributes & (1 << i)) != 0) != (step != 0))
                    throw new InvalidOperationException("Invalid step or mask");
                int value = Math.Clamp(before + step, 0, 100);
                AbsoluteStep += Math.Abs(step);
                AbsoluteAfterClip += Math.Abs(value - before);
                if (step != 0) Attempts++;
                if (step > 0) Positive++;
                if (value != before + step) Clipped++;
                if (value != before) Changed++;
                if (child[gene] != value) Repaired++;
                if (child[gene] > 100) throw new InvalidOperationException("Gene bound");
                total += child[gene];
            }
            if (total != 600) throw new InvalidOperationException("Budget");
        }
    }

    public void ValidateRates(bool magnitude = false)
    {
        var rates = magnitude ? Magnitudes.Select(_ => HumanGenetics.MutationRate).ToArray() : Rates;
        var controlTrial = new InheritanceTrial(Eta: StudyEta);
        var trials = rates.Select((rate, i) => new InheritanceTrial(rate,
            magnitude ? Magnitudes[i] : HumanGenetics.MaxStep, StudyEta)).ToArray();
        const int samples = 100_000;
        var rng = new Random(171);
        var counts = trials.Select(trial => new Counts(trial.MaxStep)).ToArray();
        var low = new HumanAttributes(0,100,0,100,0,100,0,100,0,100,0,100);
        var high = new HumanAttributes(100,0,100,0,100,0,100,0,100,0,100,0);
        Span<byte> raw = stackalloc byte[12];
        for (int n = 0; n < samples; n++)
        {
            var founder = HumanAttributes.Generate(rng.Next());
            int seed = rng.Next();
            var a = n % 10 == 0 ? low : founder;
            var b = n % 10 == 0 ? high : HumanAttributes.Generate(rng.Next());
            var control = new Record();
            var baseline = HumanGenetics.InheritAttributes(seed, a, b, control, controlTrial);
            for (int j = 0; j < rates.Length; j++)
            {
                var trial = trials[j];
                int maxStep = trial.MaxStep;
                var record = new Record();
                var child = HumanGenetics.InheritAttributes(seed, a, b, record, trial);
                counts[j].Add(record, child);
                if (control.FatherAttributes != record.FatherAttributes ||
                    !control.SbxScores.SequenceEqual(record.SbxScores) ||
                    (rates[j] == HumanGenetics.MutationRate && maxStep == HumanGenetics.MaxStep && child != baseline) ||
                    child != HumanGenetics.InheritAttributes(seed, a, b, new(), trial))
                    throw new InvalidOperationException($"Crossover/replay mismatch: {n}/{j}");
                // Independently replay the original draw schedule through budget repair.
                var replay = new Random(seed ^ 0x47415454);
                for (int i = 0; i < raw.Length; i++)
                {
                    replay.Next(2);
                    double draw = replay.NextDouble();
                    int expected = draw < HumanGenetics.MutationRate
                        ? replay.Next(1, maxStep + 1) * (replay.Next(2) == 0 ? -1 : 1) : 0;
                    int step = record.Steps?[i] ?? 0;
                    if ((draw < rates[j]) != (step != 0) || (step != 0 && expected != 0 && step != expected) ||
                        (magnitude && Math.Sign(step) != Math.Sign(control.Steps?[i] ?? 0)))
                        throw new InvalidOperationException("Unmatched attempt");
                    raw[i] = (byte)Math.Clamp(record.SbxScores[i] + step, 0, 100);
                }
                if (HumanAttributes.Balance(raw, replay) != child)
                    throw new InvalidOperationException("Repair stream changed");
            }
        }
        for (int i = 0; i < rates.Length; i++)
        {
            var c = counts[i];
            int maxStep = trials[i].MaxStep;
            if (Math.Abs(c.Attempts / (12.0 * samples) - rates[i]) > 0.005 ||
                (rates[i] == 0 ? c.Attempts != 0 : c.Attempts == 0 || c.Clipped == 0 ||
                    Math.Abs((double)c.AbsoluteStep / c.Attempts - (maxStep + 1) / 2.0) > 0.1 ||
                    Math.Abs((double)c.Positive / c.Attempts - 0.5) > 0.01))
                throw new InvalidOperationException("Rate check failed");
            GD.Print("Validation ", JsonSerializer.Serialize(new { rate = rates[i], maxStep, samples, counts = c }));
        }
    }

    public bool RunWorld(WorldChunks world, string seed, int denominator, int maxStep, int eta)
    {
        if (eta == 0) eta = StudyEta;
        double rate = denominator == 0 ? 0 : 1.0 / denominator;
        if (!Rates.Contains(rate) || !Magnitudes.Contains(maxStep) || !Indices.Contains(eta)) return false;
        world.Generate(seed, new Vector2I(128, 128), 22);
        var humans = world.GetHumans();
        var env = humans.Environment;
        env.Families.InheritanceTrial = new(rate, maxStep, eta);
        var catalog = HumanTraits.Catalog;
        GD.Print("Initial ", JsonSerializer.Serialize(new {
            seed, denominator, maxStep, eta, traits = catalog.Select(t => t.Name),
            founders = env.Humans.Select(h => new {
                genes = HumanAttributes.Genes.Select(g => (int)h.Attributes[g]),
                h.Motion.Tile.X, h.Motion.Tile.Y, h.Inventory.Food, h.Inventory.Wood, h.Inventory.Stone, h.Inventory.HasAxe
            })
        }));
        int seen = env.Humans.Count, novel = 0, samples = 0;
        double output = 0;
        var previous = new List<double>();
        var counts = new Counts(maxStep);
        const int samplesPerYear = (int)HumanLife.SecondsPerYear * 3;
        for (int year = 1; year <= 250; year++)
        {
            if (year < 150) world.AdvanceSteps(1.0 / 30, samplesPerYear * 10);
            else for (int tick = 0; tick < samplesPerYear; tick++)
            {
                world.AdvanceSteps(1.0 / 30, 10);
                if (year == 150 && tick != samplesPerYear - 1) continue;
                foreach (var h in env.Living)
                {
                    if (h.Death != HumanDeath.None) continue;
                    while (previous.Count <= h.Id) previous.Add(0);
                    if (year > 150 && h.Life.Stage == HumanStage.Adult)
                    {
                        samples++;
                        output += h.NetValue - previous[h.Id];
                    }
                    previous[h.Id] = h.NetValue;
                }
            }
            while (seen < env.Humans.Count)
            {
                var child = env.Humans[seen++];
                counts.Add(child.Inheritance, child.Attributes);
                novel += System.Numerics.BitOperations.PopCount((ulong)(child.Traits &
                    ~(child.Parents[0].Traits | child.Parents[1].Traits)));
            }
            var living = env.Humans.Where(h => h.Death == HumanDeath.None).ToArray();
            GD.Print("Year ", JsonSerializer.Serialize(new {
                year, alive = living.Length, births = seen - 22, deaths = seen - living.Length,
                fitness = living.Average(h => (double?)HumanGenetics.Fitness(h)),
                carriers = catalog.Select(t => living.Count(h => h.Traits.Has(t.Trait)))
            }));
            if (year % 25 != 0) continue;
            GD.Print("Checkpoint ", JsonSerializer.Serialize(new {
                year, counts, novel, net = samples == 0 ? (double?)null : output * samplesPerYear / samples,
                cohorts = humans.FamilyGenerations().Select(g => new {
                    generation = g["generation"].AsInt32() + 1,
                    size = g["total"].AsInt32(), diversity = g["diversity"].AsDouble()
                })
            }));
            if (year == 150)
                GD.Print("Parents ", JsonSerializer.Serialize(env.Humans.Skip(22).Select(h =>
                    new[] { h.Id, h.Parents[0].Id, h.Parents[1].Id })));
        }
        return true;
    }
}
#endif
