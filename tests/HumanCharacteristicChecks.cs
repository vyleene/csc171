using System;
using System.Linq;
using Godot;
using Kinfield.People;
using Kinfield.Terrain;

namespace Kinfield.Tests;

internal static class HumanCharacteristicChecks
{
    internal static void Run()
    {
        CheckDrawOrder();
        // Keep the same adults and birth site while changing unrelated draws and rejected checks.
        foreach (int seed in new[] { 1, 42, 8 }) // Single, twins, triplets.
        {
            var first = Litter(seed, 0, 0);
            Require(first.SequenceEqual(Litter(seed, 11, 0)), "Placement rolls shifted newborns.");
            Require(first.SequenceEqual(Litter(seed, 0, 2)), "Rejected checks shifted newborns.");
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

    private static (HumanAttributes, HumanTrait, bool, double)[] Litter(int seed, int placements, int rejections)
    {
        bool open = false;
        var world = new HumanEnvironment(tile => open || tile == Vector2I.Zero, seed);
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
        var family = new HumanFamilies(seed);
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
            CheckEntry(child, profiles.NextBirth(), behavior.Next(), behavior.Next(2) == 0);
            Require(child.Parents.SequenceEqual(parents) && child.Life.Age == 0
                && child.Inventory is { Food: 0, Wood: 0, Stone: 0, HasAxe: false }
                && Enum.GetValues<HumanSkill>().All(skill => child.Skills[skill] == 0)
                && child.Memory.Outcomes.Count == 0 && !child.Memory.Remembers(HumanResource.Food, Vector2I.Right)
                && parents.All(p => child.GreetingsWith(p) == 0 && child.AffinityWith(p) == 0),
                "Newborn inherited learned or household state.");
        }
        return children.Select(c => (c.Attributes, c.Traits, c.Female, c.Needs.Hunger)).ToArray();
    }

    internal static void CheckEntry(HumanAgent human, int profileSeed, int behaviorSeed, bool female)
    {
        var attributes = HumanAttributes.Generate(profileSeed);
        Require(human.Attributes == attributes && human.Traits == HumanTraits.Generate(profileSeed, attributes),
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
