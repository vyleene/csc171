using System;

namespace Kinfield.People;

// Headless controls isolate ordering, inheritance and the original linear weighting.
internal enum GeneticMode { NonGA, RandomSelection, Inheritance, GA, LinearGA }

internal static class HumanGenetics
{
    // Record the actual draws. Comparing values would be ambiguous when parents match.
    internal sealed class Inheritance(double fitness, double probability, int pairs)
    {
        internal double Fitness => fitness;
        internal double Probability => probability;
        internal int Pairs => pairs;
        internal ushort FatherAttributes;
        internal HumanTrait FatherTraits;
        internal HumanTrait Rerolled;
    }

    internal const double AttributeMutation = 0.05;
    internal const double TraitMutation = 0.02;

    // Every eligible parent has a positive weight. Reward meeting needs without
    // scoring any particular job, trait, or number of previous children.
    internal static double Fitness(HumanNeeds needs) =>
        1 + (needs.Health + (1 - needs.Hunger) + (1 - needs.Fatigue)) / 3;

    internal static double PairFitness(HumanAgent mother, HumanAgent father) =>
        (Fitness(mother.Needs) + Fitness(father.Needs)) / 2;

    // Ready pairs clustered around 1.8 in the development worlds. A sigmoid
    // responds most near that score and bounds the odds between pairs at 4:1.
    private const double Midpoint = 1.8;
    private const double Slope = 20;
    internal static double SelectionWeight(double fitness) =>
        1 + 3 / (1 + Math.Exp(Slope * (Midpoint - fitness)));

    internal static HumanAttributes InheritAttributes(int seed, HumanAttributes a, HumanAttributes b,
        Inheritance record = null)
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
            if (record != null && father) record.FatherAttributes |= (ushort)(1 << index);
            index++;
            byte value = father ? second : first;
            if (random.NextDouble() >= AttributeMutation)
                return value;
            int step = random.Next(1, 11) * (random.Next(2) == 0 ? -1 : 1);
            return (byte)Math.Clamp(value + step, 0, 100);
        }
    }

    internal static HumanTrait InheritTraits(int seed, HumanAttributes attributes, HumanTrait a, HumanTrait b,
        Inheritance record = null)
    {
        var random = new Random(seed ^ 0x47545254);
        HumanTrait result = HumanTrait.None;
        HumanTrait? fresh = null;
        foreach (var definition in HumanTraits.Catalog)
        {
            // Treat opposing flags and absence as alternatives at one locus.
            if (definition.Opposite != HumanTrait.None && (ulong)definition.Trait > (ulong)definition.Opposite)
                continue;
            var locus = definition.Trait | definition.Opposite;
            bool father = random.Next(2) != 0;
            var source = father ? b : a;
            if (record != null && father) record.FatherTraits |= locus;
            if (random.NextDouble() < TraitMutation)
            {
                if (record != null) record.Rerolled |= locus;
                source = fresh ??= HumanTraits.Generate(seed, attributes);
            }
            result |= source & locus;
        }
        return result;
    }
}
