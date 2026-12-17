using System;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal static class HumanGenetics
{
    // Record the actual draws. Comparing values would be ambiguous when parents match.
    internal sealed class Inheritance
    {
        internal ushort FatherAttributes;
        // Null for legacy and uniform births, where the anchor score was copied exactly.
        [Historical(22)] internal byte[] SbxScores;
        internal ushort MutatedAttributes;
        internal sbyte[] Steps;
    }

    internal static readonly double MutationRate = 1.0 / HumanAttributes.Genes.Length;
    internal const int MaxStep = 10;
    internal const int SbxEta = 2;

    // Only credit completed output or services. Moving existing stock is not production.
    internal static double NetValue(Kind action, int units) => action switch
    {
        Kind.Gather or Kind.GatherStone or Kind.GatherWood or Kind.Chop or Kind.Hunt
            or Kind.Harvest or Kind.HarvestLivestock or Kind.MilkCow or Kind.CollectEggs => units,
        Kind.Eat => -1,
        Kind.BuildStructure or Kind.BuildPasture or Kind.TreatWounds or Kind.TameLivestock => 2,
        Kind.Mine or Kind.Forge or Kind.CraftGear or Kind.CraftAxe or Kind.PlantTree or Kind.OfferFood or Kind.Fight => 1,
        Kind.StockPantry => -0.5 * units, // delivered units have a negative inventory delta
        Kind.Till or Kind.Plant or Kind.Water or Kind.Weed or Kind.FeedLivestock => 0.5,
        _ => 0,
    };

    internal static double Efficiency(HumanAgent person)
    {
        // Use observed years, not pre-spawn age. A year of neutral prior tempers early spikes.
        double annual = person.NetValue / (1 + person.Memory.Now / HumanLife.SecondsPerYear);
        return 0.5 + 0.5 * annual / (4 + Math.Abs(annual));
    }

    internal static double Fitness(HumanAgent person)
    {
        var needs = person.Needs;
        double condition = Math.Cbrt(needs.Health * (1 - needs.Hunger) * (1 - needs.Fatigue));
        // Compare years survived, not fraction of lifespan: a shorter life
        // must not improve a candidate's score at the same age.
        const double ageReference = 90 * HumanLife.SecondsPerYear;
        double longevity = Math.Clamp(person.Life.Age / ageReference, 0, 1);
        return 0.4 * longevity + 0.4 * Efficiency(person) + 0.2 * condition;
    }

    internal static double PairFitness(double motherFitness, double fatherFitness) =>
        Math.Sqrt(motherFitness * fatherFitness);

    // Bounded SBX. Sample only the selected side of the symmetric pair.
    internal static byte BoundedSbx(int anchor, int other, double draw, int eta = SbxEta)
    {
        if (anchor == other) return (byte)anchor;
        double power = eta + 1.0;
        int gap = Math.Abs(anchor - other);
        int room = anchor < other ? anchor : 100 - anchor;
        double limit = 1 + 2.0 * room / gap;
        double scaled = draw * (2 - Math.Pow(limit, -power));
        double spread = Math.Pow(scaled <= 1 ? scaled : 1 / (2 - scaled), 1 / power);
        double score = (anchor + other + (anchor - other) * spread) / 2;
        return (byte)Math.Clamp(Math.Round(score), 0, 100);
    }

    internal static HumanAttributes InheritAttributes(int seed, HumanAttributes mother, HumanAttributes father,
        Inheritance record
#if DEBUG
        , InheritanceTrial trial = null
#endif
    )
    {
        var random = new Random(seed ^ 0x47415454);
        var spread = new Random(seed ^ 0x534258);
        int eta = SbxEta, maxStep = MaxStep;
#if DEBUG
        eta = trial?.Eta ?? eta;
        maxStep = trial?.MaxStep ?? maxStep;
        if (trial?.Uniform == true) spread = null;
        Random extra = null;
#endif
        Span<byte> scores = stackalloc byte[HumanAttributes.Genes.Length];
        record.SbxScores = spread == null ? null : new byte[scores.Length];
        foreach (var gene in HumanAttributes.Genes)
        {
            int i = (int)gene;
            ushort bit = (ushort)(1 << i);
            bool paternal = random.Next(2) != 0;
            if (paternal) record.FatherAttributes |= bit;
            scores[i] = paternal ? father[gene] : mother[gene];
            // The mask identifies the selected side, not an exact parental copy.
            if (spread != null)
            {
                scores[i] = BoundedSbx(scores[i], paternal ? mother[gene] : father[gene], spread.NextDouble(), eta);
                record.SbxScores[i] = scores[i];
            }
            // Always consume exactly the gameplay draws, even when a trial suppresses a hit.
            double draw = random.NextDouble();
            int step = draw < MutationRate ? DrawStep(random, maxStep) : 0;
#if DEBUG
            if (trial != null) step = trial.AdjustStep(seed, draw, step, ref extra);
#endif
            if (step == 0) continue;
            record.MutatedAttributes |= bit;
            (record.Steps ??= new sbyte[scores.Length])[i] = (sbyte)step;
            scores[i] = (byte)Math.Clamp(scores[i] + step, 0, 100);
        }
        return HumanAttributes.Balance(scores, random);
    }

    internal static int DrawStep(Random random, int maximum) =>
        random.Next(1, maximum + 1) * (random.Next(2) == 0 ? -1 : 1);
}
