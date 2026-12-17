#if DEBUG
using System;
using System.Linq;
using System.Text.Json;
using Godot;
using Record = Kinfield.People.HumanGenetics.Inheritance;

namespace Kinfield.People;

public sealed partial class MutationChecks
{
    private static readonly int[] Indices = [2, 5, 10, 20, 50];

    private sealed class GapStats
    {
        public int N { get; private set; }
        public long Distance { get; private set; }
        public int Parent { get; private set; }
        public int Outside { get; private set; }
        public int Boundary { get; private set; }
        public long Repair { get; private set; }

        public void Add(int anchor, int other, int score, int correction)
        {
            N++;
            Distance += Math.Abs(score - anchor);
            if (score == anchor || score == other) Parent++;
            if (score < Math.Min(anchor, other) || score > Math.Max(anchor, other)) Outside++;
            if (score is 0 or 100) Boundary++;
            Repair += Math.Abs(correction);
        }
    }

    public bool ValidateEta()
    {
        const int samples = 100_000;
        Span<byte> raw = stackalloc byte[12];
        foreach (int eta in Indices)
        {
            var rng = new Random(171);
            var trial = new InheritanceTrial(Eta: eta);
            var gaps = new GapStats[] { new(), new(), new(), new() };
            var counts = new Counts();
            for (int a = 0; a <= 100; a++)
            for (int b = 0; b <= 100; b++)
            foreach (double draw in new[] { 0.0, 0.2, 0.5, 0.95, Math.BitDecrement(1.0) })
            {
                int value = HumanGenetics.BoundedSbx(a, b, draw, eta);
                if (value > 100 || (a == b && value != a) ||
                    value + HumanGenetics.BoundedSbx(100 - a, 100 - b, draw, eta) != 100)
                    throw new InvalidOperationException($"SBX boundary: {eta}/{a}/{b}/{draw}");
            }
            for (int n = 0; n < samples; n++)
            {
                var mother = HumanAttributes.Generate(rng.Next());
                var father = HumanAttributes.Generate(rng.Next());
                int seed = rng.Next();
                var control = new Record();
                var original = HumanGenetics.InheritAttributes(seed, mother, father, control);
                var record = new Record();
                var child = HumanGenetics.InheritAttributes(seed, mother, father, record, trial);
                counts.Add(record, child);
                if (control.FatherAttributes != record.FatherAttributes ||
                    control.MutatedAttributes != record.MutatedAttributes ||
                    !(control.Steps ?? []).SequenceEqual(record.Steps ?? []) ||
                    (eta == HumanGenetics.SbxEta && (original != child || !control.SbxScores.SequenceEqual(record.SbxScores))) ||
                    child != HumanGenetics.InheritAttributes(seed, mother, father, new(), trial))
                    throw new InvalidOperationException($"Unmatched draws: {eta}/{n}");
                var replay = new Random(seed ^ 0x47415454);
                foreach (var gene in HumanAttributes.Genes)
                {
                    int i = (int)gene;
                    bool paternal = replay.Next(2) != 0;
                    int anchor = paternal ? father[gene] : mother[gene];
                    int other = paternal ? mother[gene] : father[gene];
                    int score = record.SbxScores[i];
                    int step = replay.NextDouble() < HumanGenetics.MutationRate
                        ? replay.Next(1, 11) * (replay.Next(2) == 0 ? -1 : 1) : 0;
                    int gap = Math.Abs(anchor - other);
                    if (score > 100 || (gap == 0 && score != anchor) || step != (record.Steps?[i] ?? 0))
                        throw new InvalidOperationException("Invalid gene or mutation");
                    raw[i] = (byte)Math.Clamp(score + step, 0, 100);
                    gaps[gap == 0 ? 0 : gap <= 5 ? 1 : gap <= 20 ? 2 : 3]
                        .Add(anchor, other, score, child[gene] - raw[i]);
                }
                if (HumanAttributes.Balance(raw, replay) != child)
                    throw new InvalidOperationException("Repair stream changed");
            }
            GD.Print("Validation ", JsonSerializer.Serialize(new { eta, samples, gaps, counts }));
        }
        return true;
    }
}
#endif
