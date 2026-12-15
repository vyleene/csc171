using System;
using System.Linq;

namespace Kinfield.People;

internal static class HumanGenetics
{
    // Record the actual draws. Comparing values would be ambiguous when parents match.
    internal sealed class Inheritance
    {
        internal ushort FatherAttributes;
        internal ushort MutatedAttributes;
        internal sbyte[] Steps;
        internal HumanTrait FatherTraits;
        internal HumanTrait Rerolled;
    }

    // A categorical locus has two or three states, including absence. Keep catalog
    // order and take the lower flag of each opposing pair for deterministic replay.
    internal static readonly HumanTrait[] TraitLoci = HumanTraits.Catalog
        .Where(d => d.Opposite == HumanTrait.None || (ulong)d.Trait < (ulong)d.Opposite)
        .Select(d => d.Trait | d.Opposite).ToArray();
    internal const int AttributeCount = 12;
    // Ochoa (2002): adapt the 1/L bit-string heuristic to independent loci.
    internal static readonly double MutationRate = 1.0 / (AttributeCount + TraitLoci.Length);

    // Derringer & Suich (1980), equal linear desirabilities. This measures
    // condition at selection time, not lifetime reproductive success (Orr, 2009).
    internal static double Fitness(HumanNeeds needs) =>
        Math.Cbrt(needs.Health * (1 - needs.Hunger) * (1 - needs.Fatigue));

    // Equivalent to the geometric mean of all six condition components.
    internal static double PairFitness(HumanNeeds mother, HumanNeeds father) =>
        PairFitness(Fitness(mother), Fitness(father));

    internal static double PairFitness(double motherFitness, double fatherFitness) =>
        Math.Sqrt(motherFitness * fatherFitness);

    // Uniform crossover and a signed integer step of 1–10, clipped to [0, 100] (Eiben & Smith, 2015, ch. 4).
    internal static HumanAttributes InheritAttributes(int seed, HumanAttributes a, HumanAttributes b,
        Inheritance record)
    {
        var random = new Random(seed ^ 0x47415454);

        int index = 0;
        return new(
            Gene(a.Curiosity, b.Curiosity), Gene(a.Endurance, b.Endurance),
            Gene(a.Strength, b.Strength), Gene(a.Intelligence, b.Intelligence),
            Gene(a.Sociability, b.Sociability), Gene(a.Generosity, b.Generosity),
            Gene(a.Courage, b.Courage), Gene(a.Diligence, b.Diligence),
            Gene(a.Recall, b.Recall), Gene(a.Vitality, b.Vitality),
            Gene(a.Dexterity, b.Dexterity), Gene(a.Empathy, b.Empathy));

        byte Gene(byte first, byte second)
        {
            bool father = random.Next(2) != 0;
            ushort bit = (ushort)(1 << index++);
            if (father) record.FatherAttributes |= bit;
            byte value = father ? second : first;
            bool mutate = random.NextDouble() < MutationRate;

            int step = random.Next(1, 11) * (random.Next(2) == 0 ? -1 : 1);
            if (!mutate) return value;
            record.MutatedAttributes |= bit;
            (record.Steps ??= new sbyte[AttributeCount])[index - 1] = (sbyte)step;
            return (byte)Math.Clamp(value + step, 0, 100);
        }
    }

    // Uniform crossover and random resetting (Eiben & Smith, 2015, ch. 4).
    // Reset from Kinfield's founder distribution to respect rarity and exclusions.
    internal static HumanTrait InheritTraits(int seed, HumanAttributes attributes, HumanTrait a, HumanTrait b,
        Inheritance record)
    {
        var random = new Random(seed ^ 0x47545254);

        HumanTrait result = HumanTrait.None;
        HumanTrait? fresh = null;
        foreach (var locus in TraitLoci)
        {
            bool father = random.Next(2) != 0;
            var source = father ? b : a;
            if (father) record.FatherTraits |= locus;
            if (random.NextDouble() < MutationRate)
            {
                record.Rerolled |= locus;
                source = fresh ??= HumanTraits.Generate(seed, attributes);
            }
            result |= source & locus;
        }
        return result;
    }
}
