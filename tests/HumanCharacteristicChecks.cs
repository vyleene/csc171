using System;
using System.Linq;
using Godot;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Terrain;

namespace Kinfield.Tests;

internal static class HumanCharacteristicChecks
{
    internal static void Run()
    {
        CheckDrawOrder();
        CheckNames();
        CheckCrossover();
        CheckSelection();
        // Keep the same adults and birth site while changing unrelated draws and rejected checks.
        foreach (var mode in Enum.GetValues<GeneticMode>())
        foreach (int seed in new[] { 1, 42, 8 }) // Single, twins, triplets.
        {
            var first = Litter(seed, 0, 0, mode);
            Require(first.SequenceEqual(Litter(seed, 11, 0, mode)), "Placement rolls shifted newborns.");
            Require(first.SequenceEqual(Litter(seed, 0, 2, mode)), "Rejected checks shifted newborns.");
        }
    }

    private static void CheckNames()
    {
        string[] expected = ["Kenji Gloria", "Lex Cabasag", "Francis Gerondio", "Calvyn Adeva",
            "Michael Novela", "Reymark Degamo", "Jericho Villadolid", "Julius Zalsos", "Jeric Balos",
            "Desmond Bongcawel", "Sammy Ditanongun"];
        foreach (var mode in new[] { GeneticMode.NonGA, GeneticMode.GA })
        {
            var simulation = new HumanEnvironment(_ => true, genetics: mode);
            var mother = new HumanAgent(simulation, Vector2I.Zero, 10, female: true);
            for (int i = 0; i < expected.Length; i++)
            {
                var male = new HumanAgent(simulation, Vector2I.Zero, i,
                    origin: i < 4 ? EntryOrigin.Founder : EntryOrigin.Placement);
                Require(male.Name.Full == expected[i], $"Wrong male founder name at {i}.");
                _ = new HumanAgent(simulation, Vector2I.Zero, i, female: true, origin: EntryOrigin.Placement);
                var son = new HumanAgent(simulation, Vector2I.Zero, i, 0, parents: [mother, male]);
                Require(!expected.Contains(son.Name.Full) && son.Parents.Any(p => p.Name.Family == son.Name.Family),
                    "A birth bypassed family naming.");
            }
            var extra = new HumanAgent(simulation, Vector2I.Zero, 74, origin: EntryOrigin.Placement);
            Require(!expected.Contains(extra.Name.Full), "Manual placement restarted the reserved name list.");
        }
        var world = new HumanEnvironment(_ => true);
        var founders = Enumerable.Range(0, 12).Select(i =>
            new HumanAgent(world, Vector2I.Zero, i, female: i % 2 == 0)).ToArray();
        Require(founders.Select(h => h.Name.Family).Distinct().Count() == founders.Length,
            "Founders shared a surname.");
        var first = new HumanAgent(world, Vector2I.Zero, 42, 0, parents: [founders[0], founders[1]]);
        var sibling = new HumanAgent(world, Vector2I.Zero, 42, 0, parents: [founders[1], founders[0]]);
        Require(first.Name.Family == sibling.Name.Family && first.Name.Given != sibling.Name.Given
            && first.Parents.Any(p => p.Name.Family == first.Name.Family), "Sibling naming failed.");
        var grandchild = new HumanAgent(world, Vector2I.Zero, 71, 0, parents: [first, founders[2]]);
        Require(grandchild.Parents.Any(p => p.Name.Family == grandchild.Name.Family),
            "Surname did not carry to the next generation.");
    }

    private static void CheckCrossover()
    {
        HumanAttributes low = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        HumanAttributes high = new(100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100);
        bool mixed = false, mutated = false, newTrait = false;
        for (int seed = 0; seed < 1024; seed++)
        {
            var record = new HumanGenetics.Inheritance(1.8, 1, 1);
            var a = HumanGenetics.InheritAttributes(seed, low, high, record);
            byte[] values = [a.Curiosity, a.Endurance, a.Strength, a.Intelligence, a.Sociability,
                a.Generosity, a.Courage, a.Diligence, a.Recall, a.Vitality, a.Dexterity, a.Empathy];
            Require(values.All(v => v is <= 10 or >= 90 and <= 100), "Mutation exceeded its bounds.");
            for (int i = 0; i < values.Length; i++)
                Require(((record.FatherAttributes >> i) & 1) == (values[i] >= 90 ? 1 : 0),
                    "Family tree attributed a score to the wrong parent.");
            mixed |= values.Min() == 0 && values.Max() == 100;
            mutated |= values.Any(v => v is > 0 and < 100);
            const HumanTrait first = HumanTrait.BigGuy | HumanTrait.LivingMap | HumanTrait.DeepSleeper
                | HumanTrait.Outgoing | HumanTrait.QuickStudy;
            const HumanTrait second = HumanTrait.Tiny | HumanTrait.Scatterbrain | HumanTrait.Camper
                | HumanTrait.Reserved | HumanTrait.LateBloomer;
            var traits = HumanGenetics.InheritTraits(seed, a, first, second, record);
            var inherited = (first & ~record.FatherTraits) | (second & record.FatherTraits);
            Require((traits & ~record.Rerolled) == (inherited & ~record.Rerolled),
                "Family tree attributed a trait to the wrong parent.");
            Require(HumanTraits.Catalog.All(d => !traits.Has(d.Trait) || !traits.Has(d.Opposite)),
                "A child inherited opposing traits.");
            newTrait |= (traits & ~(first | second)) != 0;
        }
        Require(mixed && mutated && newTrait, "Missing crossover or mutation.");
    }

    private static void CheckSelection()
    {
        var needs = new HumanNeeds(maximum: 200) { Hunger = 0, Fatigue = 0 };
        Require(HumanGenetics.Fitness(needs) == 2, "Healthy, fed and rested fitness must be two.");
        needs.HP.Damage(50, combat: false);
        needs.Hunger = 0.5;
        needs.Fatigue = 0.25;
        Require(Math.Abs(HumanGenetics.Fitness(needs) - (1 + 2.0 / 3)) < 1e-12,
            "Fitness must average fractional health, satiety and rest.");
        double previous = 0;
        for (int i = 0; i <= 100; i++)
        {
            double weight = HumanGenetics.SelectionWeight(1 + i / 100.0);
            Require(weight is >= 1 and <= 4 && weight > previous, "Pair weights must increase and stay bounded.");
            previous = weight;
        }
        Require(HumanGenetics.SelectionWeight(1.8) == 2.5, "Unexpected selection midpoint.");
        // Two eligible fathers, same draw. Compare both weighting rules with uniform selection.
        int linearChanges = 0, tunedChanges = 0;
        for (int seed = 0; seed < 128; seed++)
        {
            bool uniform = SecondFather(seed, GeneticMode.Inheritance);
            bool linear = SecondFather(seed, GeneticMode.LinearGA);
            bool weighted = SecondFather(seed, GeneticMode.GA);
            Require((!uniform || linear) && (!linear || weighted), "Fitness selection favored the hungrier, more tired parent.");
            if (uniform != linear) linearChanges++;
            if (uniform != weighted) tunedChanges++;
        }
        Require(linearChanges > 0 && tunedChanges > linearChanges, "Tuning did not strengthen selection.");
        GD.Print($"Parent changes vs uniform over 128 draws: linear={linearChanges}, tuned={tunedChanges}");

        static bool SecondFather(int seed, GeneticMode mode)
        {
            bool open = false;
            var world = new HumanEnvironment(tile => open || tile == Vector2I.Zero, seed, genetics: mode);
            var village = new HumanVillage(Vector2I.Right);
            village.Homes.Add(new(Vector2I.Zero) { Tier = 3 });
            var adults = Enumerable.Range(0, 3).Select(i => new HumanAgent(world, Vector2I.Zero,
                123 + i, HumanLife.AdultAge - 3.9, female: i == 0) { Village = village }).ToArray();
            for (int i = 0; i < 50; i++) world.Advance(0.1);
            adults[1].Needs.Hunger = adults[1].Needs.Fatigue = 0.59;
            adults[2].Needs.Hunger = adults[2].Needs.Fatigue = 0;
            open = true;
            world.Families.Advance(world, 7);
            return world.Humans[3].Parents[1] == adults[2];
        }
    }

    private static void CheckDrawOrder()
    {
        const int samples = 10_000;
        int siblings = 0, seedMatches = 0, profileMatches = 0;
        for (int i = 0; i < samples; i++)
        {
            int seed = unchecked((int)TerrainMath.TextSeed(FormattableString.Invariant($"humans:{i}")));
            var founders = new Random(seed);
            int first = founders.Next(), second = founders.Next(), third = founders.Next(), fourth = founders.Next();
            var legacyPlacement = new Random(seed);
            var legacyFamily = new Random(seed);
            Require(legacyPlacement.Next() == first, "Missing legacy placement collision.");
            legacyPlacement.Next(2);
            Require(legacyPlacement.Next() == third, "Legacy placement order changed.");
            bool multiple = legacyFamily.Next(100) >= 50;
            Require(legacyFamily.Next() == second, "Missing legacy first-child collision.");
            legacyFamily.Next(2);

            var streams = new HumanCharacteristicSeeds(seed);
            int placed = streams.NextPlacement(), child = streams.NextBirth();
            int placedAgain = streams.NextPlacement(), sibling = streams.NextBirth();
            Require(placed != child || placedAgain != sibling, "Placements and newborns reused one sequence.");
            var replay = new HumanCharacteristicSeeds(seed);
            Require(child == replay.NextBirth() && sibling == replay.NextBirth()
                && placed == replay.NextPlacement() && placedAgain == replay.NextPlacement(),
                "Characteristic streams depend on draw interleaving.");
            Compare(placed, first);
            Compare(placedAgain, third);
            Compare(child, second);
            if (multiple)
            {
                Require(legacyFamily.Next() == fourth, "Legacy sibling order changed.");
                siblings++;
                Compare(sibling, fourth);
            }
        }
        // Chance coincidences are possible. A shared sequence reproduces thousands of matches.
        Require(seedMatches < 10 && profileMatches < 10, "Systematic founder profile reuse.");
        GD.Print($"Characteristic seeds={samples}, first litters with siblings={siblings}, " +
            $"founder comparisons={3 * samples + siblings}, seed matches={seedMatches}, profile matches={profileMatches}");

        void Compare(int actual, int founder)
        {
            if (actual == founder) seedMatches++;
            var a = HumanAttributes.Generate(actual);
            var b = HumanAttributes.Generate(founder);
            if (a == b && HumanTraits.Generate(actual, a) == HumanTraits.Generate(founder, b))
                profileMatches++;
        }
    }

    private static (HumanAttributes, HumanTrait, bool, double)[] Litter(int seed, int placements, int rejections,
        GeneticMode mode)
    {
        bool open = false;
        var world = new HumanEnvironment(tile => open || tile == Vector2I.Zero, seed, genetics: mode);
        var village = new HumanVillage(Vector2I.Left);
        village.Homes.Add(new(Vector2I.Zero) { Tier = 3 });
        var parents = Enumerable.Range(0, 2).Select(i => new HumanAgent(world, Vector2I.Zero,
            123 + i, HumanLife.AdultAge - 3.9, female: i == 0) { Village = village }).ToArray();
        for (int tick = 0; tick < 50; tick++)
            world.Advance(0.1);
        foreach (var parent in parents)
        {
            parent.Inventory.StoreFood(1);
            parent.Skills.Practice(HumanActionKind.Gather, parent.Attributes);
            parent.Memory.Observe(HumanResource.Food, Vector2I.Right, true);
        }
        for (int i = 0; i < placements; i++)
            world.CharacteristicSeeds.NextPlacement();

        // Drive just the family clock to keep all other agent state fixed.
        var family = new HumanFamilies(seed, genetics: mode);
        for (int i = 0; i < rejections; i++)
            family.Advance(world, i * 3);
        Require(world.Humans.Count == 2, "A blocked site accepted a birth.");
        open = true;
        family.Advance(world, 6);
        var children = world.Humans.Skip(2).ToArray();
        var behavior = new Random(seed);
        var profiles = new HumanCharacteristicSeeds(seed);
        for (int i = 0; i < placements; i++)
            profiles.NextPlacement();
        Require(world.CharacteristicSeeds.NextPlacement() == profiles.NextPlacement(),
            "A family check consumed a placement roll.");
        int roll = behavior.Next(100);
        Require(children.Length == (roll < 50 ? 1 : roll < 90 ? 2 : 3), "Litter size changed.");
        foreach (var child in children)
        {
            CheckEntry(child, profiles.NextBirth(), behavior.Next(), behavior.Next(2) == 0, mode);
            Require(child.Parents.SequenceEqual(parents) && child.Life.Age == 0
                && child.Inventory is { Food: 0, Wood: 0, Stone: 0, HasAxe: false }
                && Enum.GetValues<HumanSkill>().All(skill => child.Skills[skill] == 0)
                && child.Memory.Outcomes.Count == 0 && !child.Memory.Remembers(HumanResource.Food, Vector2I.Right)
                && parents.All(p => child.GreetingsWith(p) == 0 && child.AffinityWith(p) == 0),
                "Newborn inherited learned or household state.");
        }
        return children.Select(c => (c.Attributes, c.Traits, c.Female, c.Needs.Hunger)).ToArray();
    }

    internal static void CheckEntry(HumanAgent human, int profileSeed, int behaviorSeed, bool female,
        GeneticMode mode = GeneticMode.NonGA)
    {
        bool inherit = mode is GeneticMode.Inheritance or GeneticMode.LinearGA or GeneticMode.GA;
        var attributes = inherit ? HumanGenetics.InheritAttributes(profileSeed,
            human.Parents[0].Attributes, human.Parents[1].Attributes) : HumanAttributes.Generate(profileSeed);
        var traits = inherit ? HumanGenetics.InheritTraits(profileSeed, attributes,
            human.Parents[0].Traits, human.Parents[1].Traits) : HumanTraits.Generate(profileSeed, attributes);
        Require(human.Attributes == attributes && human.Traits == traits,
            "Profile did not come from the expected characteristic stream.");
        var behavior = new Random(behaviorSeed);
        behavior.NextDouble();
        double hunger = new HumanNeeds().Hunger + (0.08 * behavior.NextDouble() - 0.04);
        Require(human.Female == female && human.Needs.Hunger == hunger, "Sex or initial hunger draw changed.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
