using System;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal static class HumanGenetics
{
    // Record the actual draws. Comparing values would be ambiguous when parents match.
    internal sealed class Inheritance
    {
        internal ushort FatherAttributes;
        internal ushort MutatedAttributes;
        internal sbyte[] Steps;
    }

    internal static readonly double MutationRate = 1.0 / HumanAttributes.Genes.Length;

    // Only credit completed output or services. Moving existing stock is not production.
    internal static double NetValue(Kind action, int units) => action switch
    {
        Kind.Gather or Kind.GatherStone or Kind.GatherWood or Kind.Chop or Kind.Hunt
            or Kind.Harvest or Kind.HarvestLivestock or Kind.MilkCow or Kind.CollectEggs => units,
        Kind.Eat => -1,
        Kind.BuildStructure or Kind.BuildPasture or Kind.TreatWounds or Kind.TameLivestock => 2,
        Kind.CraftAxe or Kind.PlantTree or Kind.OfferFood or Kind.Fight => 1,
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
        double longevity = Math.Clamp(person.Life.Age / HumanLife.MaximumAge, 0, 1);
        return 0.4 * longevity + 0.4 * Efficiency(person) + 0.2 * condition;
    }

    internal static double PairFitness(double motherFitness, double fatherFitness) =>
        Math.Sqrt(motherFitness * fatherFitness);

    internal static HumanAttributes InheritAttributes(int seed, HumanAttributes mother, HumanAttributes father,
        Inheritance record)
    {
        var random = new Random(seed ^ 0x47415454);
        Span<byte> scores = stackalloc byte[HumanAttributes.Genes.Length];
        foreach (var gene in HumanAttributes.Genes)
        {
            int i = (int)gene;
            ushort bit = (ushort)(1 << i);
            bool paternal = random.Next(2) != 0;
            if (paternal) record.FatherAttributes |= bit;
            scores[i] = paternal ? father[gene] : mother[gene];
            if (random.NextDouble() >= MutationRate) continue;

            int step = random.Next(1, 11) * (random.Next(2) == 0 ? -1 : 1);
            record.MutatedAttributes |= bit;
            (record.Steps ??= new sbyte[scores.Length])[i] = (sbyte)step;
            scores[i] = (byte)Math.Clamp(scores[i] + step, 0, 100);
        }
        return HumanAttributes.Balance(scores, random);
    }
}
