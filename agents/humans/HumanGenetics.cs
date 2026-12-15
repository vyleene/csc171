using System;
using System.Linq;

namespace Kinfield.People;

// LinearGA is the historical linear control. LegacyGA replays version 1/2 saves.
internal enum GeneticMode { NonGA, RandomSelection, Inheritance, GA, LinearGA, LegacyGA }

// Derivations, assumptions and sources by operator: docs/methodology.md#ga-operators.
internal static class HumanGenetics
{
    // Record the actual draws. Comparing values would be ambiguous when parents match.
    internal sealed class Inheritance(double fitness, double probability, int pairs)
    {
        internal double Fitness => fitness;
        internal double Probability => probability;
        internal int Pairs => pairs;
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
    internal readonly record struct Mutation(double AttributeRate, double TraitRate, bool ConditionalSteps = false);
    internal static readonly Mutation Current = new(MutationRate, MutationRate);
    internal static readonly Mutation Version3 = new(MutationRate, MutationRate, ConditionalSteps: true);
    internal static readonly Mutation Legacy = new(0.05, 0.02, ConditionalSteps: true);

    // Derringer & Suich (1980), equal linear desirabilities. This measures
    // condition at selection time, not lifetime reproductive success (Orr, 2009).
    internal static double Fitness(HumanNeeds needs) =>
        Math.Cbrt(needs.Health * (1 - needs.Hunger) * (1 - needs.Fatigue));

    // Equivalent to the geometric mean of all six condition components.
    internal static double PairFitness(HumanNeeds mother, HumanNeeds father) =>
        PairFitness(Fitness(mother), Fitness(father));

    internal static double PairFitness(double motherFitness, double fatherFitness) =>
        Math.Sqrt(motherFitness * fatherFitness);

    // Historical rules only. Keep the original arithmetic order and RNG draws.
    internal static double LegacyPairFitness(HumanNeeds mother, HumanNeeds father)
    {
        static double Score(HumanNeeds n) => 1 + (n.Health + (1 - n.Hunger) + (1 - n.Fatigue)) / 3;
        return (Score(mother) + Score(father)) / 2;
    }

    internal static double LegacyWeight(double fitness) => 1 + 3 / (1 + Math.Exp(20 * (1.8 - fitness)));

    // Uniform crossover and a signed integer step of 1–10, clipped to [0, 100] (Eiben & Smith, 2015, ch. 4).
    internal static HumanAttributes InheritAttributes(int seed, HumanAttributes a, HumanAttributes b,
        Inheritance record = null, Mutation? mutation = null)
    {
        var random = new Random(seed ^ 0x47415454);
        var rules = mutation ?? Current;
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
            if (record != null && father) record.FatherAttributes |= bit;
            byte value = father ? second : first;
            bool mutate = random.NextDouble() < rules.AttributeRate;
            // Reserve the same draws per locus across mutation-rate experiments.
            // Versions 1–3 consumed the step draws only on a successful gate.
            if (!mutate && rules.ConditionalSteps)
                return value;
            int step = random.Next(1, 11) * (random.Next(2) == 0 ? -1 : 1);
            if (!mutate) return value;
            if (record != null)
            {
                record.MutatedAttributes |= bit;
                (record.Steps ??= new sbyte[AttributeCount])[index - 1] = (sbyte)step;
            }
            return (byte)Math.Clamp(value + step, 0, 100);
        }
    }

    // Uniform crossover and random resetting (Eiben & Smith, 2015, ch. 4).
    // Reset from Kinfield's founder distribution to respect rarity and exclusions.
    internal static HumanTrait InheritTraits(int seed, HumanAttributes attributes, HumanTrait a, HumanTrait b,
        Inheritance record = null, Mutation? mutation = null)
    {
        var random = new Random(seed ^ 0x47545254);
        double rate = (mutation ?? Current).TraitRate;
        HumanTrait result = HumanTrait.None;
        HumanTrait? fresh = null;
        foreach (var locus in TraitLoci)
        {
            bool father = random.Next(2) != 0;
            var source = father ? b : a;
            if (record != null && father) record.FatherTraits |= locus;
            if (random.NextDouble() < rate)
            {
                if (record != null) record.Rerolled |= locus;
                source = fresh ??= HumanTraits.Generate(seed, attributes);
            }
            result |= source & locus;
        }
        return result;
    }
}
