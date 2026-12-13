using System;

namespace Kinfield.People;

// The two intermediate modes isolate selection order and inheritance in headless runs.
internal enum GeneticMode { NonGA, RandomSelection, Inheritance, GA }

internal static class HumanGenetics
{
    internal const double AttributeMutation = 0.05;
    internal const double TraitMutation = 0.02;

    // Every eligible parent has a positive weight. Reward meeting needs without
    // scoring any particular job, trait, or number of previous children.
    internal static double Fitness(HumanNeeds needs) =>
        1 + (needs.Health + (1 - needs.Hunger) + (1 - needs.Fatigue)) / 3;

    internal static HumanAttributes InheritAttributes(int seed, HumanAttributes a, HumanAttributes b)
    {
        var random = new Random(seed ^ 0x47415454);
        return new(
            Gene(a.Curiosity, b.Curiosity), Gene(a.Endurance, b.Endurance),
            Gene(a.Strength, b.Strength), Gene(a.Intelligence, b.Intelligence),
            Gene(a.Sociability, b.Sociability), Gene(a.Generosity, b.Generosity),
            Gene(a.Courage, b.Courage), Gene(a.Diligence, b.Diligence),
            Gene(a.Recall, b.Recall), Gene(a.Vitality, b.Vitality),
            Gene(a.Dexterity, b.Dexterity), Gene(a.Empathy, b.Empathy));

        byte Gene(byte first, byte second)
        {
            byte value = random.Next(2) == 0 ? first : second;
            if (random.NextDouble() >= AttributeMutation)
                return value;
            int step = random.Next(1, 11) * (random.Next(2) == 0 ? -1 : 1);
            return (byte)Math.Clamp(value + step, 0, 100);
        }
    }

    internal static HumanTrait InheritTraits(int seed, HumanAttributes attributes, HumanTrait a, HumanTrait b)
    {
        var random = new Random(seed ^ 0x47545254);
        HumanTrait result = HumanTrait.None;
        HumanTrait? fresh = null;
        foreach (var definition in HumanTraits.Catalog)
        {
            // Treat opposing flags and absence as alternatives at one locus.
            if (definition.Opposite != HumanTrait.None && (ulong)definition.Trait > (ulong)definition.Opposite)
                continue;
            var source = random.Next(2) == 0 ? a : b;
            if (random.NextDouble() < TraitMutation)
                source = fresh ??= HumanTraits.Generate(seed, attributes);
            result |= source & (definition.Trait | definition.Opposite);
        }
        return result;
    }
}
