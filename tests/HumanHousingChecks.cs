using System;
using System.Linq;
using Godot;
using Kinfield.People;

namespace Kinfield.Tests;

internal static class HumanHousingChecks
{
    internal static void Run()
    {
        for (int beds = 0; beds <= 3; beds++)
        {
            for (int tiles = 0; tiles <= 3; tiles++)
                CheckBirth(beds, tiles);
            CheckDistribution(beds);
        }
        CheckPlanning();
        CheckReserve(residents: 12, ExpansionReserve.Always);
        CheckReserve(residents: 12, ExpansionReserve.Standard);
        CheckReserve(residents: 13, ExpansionReserve.Always);
        CheckReserve(residents: 12, ExpansionReserve.AtCapacity);
        var full = new HumanVillage(Vector2I.Zero);
        while (full.Beds < full.Shared.FoodCapacity)
            full.Homes.Add(new(new Vector2I(full.Homes.Count, 0)) { Tier = 1 });
        Require(!full.CanExpandAtOccupancy(full.Beds, ExpansionReserve.AtCapacity)
            && full.CanExpandAtOccupancy(full.Beds + 1, ExpansionReserve.AtCapacity)
            && !full.CanExpandAtOccupancy(full.Beds, ExpansionReserve.BaseCapacity)
            && full.Shared.StoreFood(full.Shared.FoodCapacity)
            && full.CanExpandAtOccupancy(full.Beds, ExpansionReserve.AtCapacity),
            "Large settlements did not respect the expansion reserve.");
        full.Shared.CombineStorage(new HumanVillage(Vector2I.Right).Shared, 0, 0);
        Require(full.CanExpandAtOccupancy(full.Beds, ExpansionReserve.AtCapacity)
            && !full.CanExpandAtOccupancy(full.Beds, ExpansionReserve.BaseCapacity)
            && full.CanExpandAtOccupancy(full.Beds + 1, ExpansionReserve.BaseCapacity)
            && full.Shared.StoreFood(full.Beds + HumanVillage.FoodReserve - full.Shared.Food)
            && full.CanExpandAtOccupancy(full.Beds, ExpansionReserve.BaseCapacity),
            "Merging storage changed the base threshold or blocked a funded house.");
    }

    private static void CheckReserve(int residents, ExpansionReserve reserve)
    {
        var world = new HumanEnvironment(tile => tile.LengthSquared() <= 100)
        {
            BuildingSiteOpen = tile => tile == new Vector2I(3, 0),
            HousingReserve = reserve,
        };
        var village = new HumanVillage(Vector2I.Down);
        var store = village.Shared;
        store.StoreFood(16);
        store.Wood = 12;
        store.Stone = 6;
        Require(village.PlanTownHall(Vector2I.Zero) && village.BuildStage(village.Pending)
            && village.BuildStage(village.Pending), "Missing hall in reserve fixture.");
        for (int i = 0; i < 4; i++)
            village.Homes.Add(new(new(-3, i)) { Tier = 1 });
        for (int i = 0; i < residents; i++)
            _ = new HumanAgent(world, Vector2I.Zero, i, female: i % 2 == 0) { Village = village };
        while (store.Food > 0) store.TakeMeal();
        var groups = new HumanGroups();
        groups.Advance(world, world.Families, 1);
        if (reserve == ExpansionReserve.Always && residents == village.Beds)
        {
            Require(village.Pending == null, "Empty store allowed discretionary expansion.");
            store.StoreFood(residents + HumanVillage.FoodReserve);
            groups.Advance(world, world.Families, 2);
        }
        Require(village.Pending?.Building is HumanVillage.Shelter && village.Beds == 12,
            "Reserve blocked shelter for existing residents or failed to resume.");
    }

    private static void CheckDistribution(int beds)
    {
        const int samples = 90_000;
        var random = new Random(171);
        var replay = new Random(171);
        int[] counts = new int[4];
        for (int i = 0; i < samples; i++)
        {
            counts[HumanFamilies.DrawLitter(random, beds)]++;
            if (beds > 0) replay.Next();
        }
        Require(random.Next() == replay.Next(), "Unexpected number of litter draws.");
        int[] expected = beds switch
        {
            0 => [samples, 0, 0, 0],
            1 => [0, samples, 0, 0],
            2 => [0, 50000, 40000, 0],
            _ => [0, 45000, 36000, 9000],
        };
        for (int i = 0; i < counts.Length; i++)
            Require(Math.Abs(counts[i] - expected[i]) <= (expected[i] == 0 ? 0 : samples / 100),
                $"Incorrect frequency of litter size {i} for {beds} beds.");
        GD.Print($"Spare beds={beds}, samples={samples}, blocked/single/twin/triplet=[{string.Join(", ", counts)}]");
    }

    private static void CheckBirth(int beds, int tiles)
    {
        const int seed = 8; // First unrestricted draw gives triplets.
        Vector2I[] sites = [Vector2I.Up, Vector2I.Left, Vector2I.Right];
        int open = 0;
        var world = new HumanEnvironment(tile => open > 0 || tile == Vector2I.Zero, seed)
        {
            BirthSiteOpen = tile => sites.AsSpan(0, open).Contains(tile),
        };
        var village = new HumanVillage(Vector2I.Down);
        var home = new HumanVillage.Shelter(Vector2I.Zero) { Tier = Math.Max(1, beds) };
        village.Homes.Add(home);
        var parents = Enumerable.Range(0, 2).Select(i => new HumanAgent(world, Vector2I.Zero, 123 + i,
            HumanLife.AdultAge - 3.9, female: i == 0) { Village = village }).ToArray();
        if (beds == 0)
            _ = new HumanAgent(world, Vector2I.Zero, 125, HumanLife.ElderAge) { Village = village };
        for (int tick = 0; tick < 50; tick++)
            world.Advance(0.1);
        int initial = world.Humans.Count;
        Require(village.Beds - initial == beds, "Fixture has the wrong capacity.");
        open = tiles;
        var families = new HumanFamilies(seed);
        double now = 6;
        families.Advance(world, now);
        if (beds == 0 || tiles < 3)
        {
            Require(world.Humans.Count == initial && home.Family == null && double.IsNegativeInfinity(village.LastBirth)
                && parents.All(p => double.IsNegativeInfinity(p.LastBirth)), "Blocked litter changed family state.");
            if (beds == 0) home.Tier++;
            open = 3;
            now += 3;
            families.Advance(world, now);
        }
        var children = world.Humans.Skip(initial).ToArray();
        Require(children.Length == Math.Max(1, beds) && world.Humans.Count <= village.Beds
            && children.All(c => sites.Contains(c.Motion.Tile) && c.Parents.SequenceEqual(parents))
            && children.Select(c => c.Motion.Tile).Distinct().Count() == children.Length,
            "Birth exceeded capacity, used a blocked tile or lost a sibling.");
        var behavior = new Random(seed);
        behavior.Next(100);
        var profiles = new HumanCharacteristicSeeds(seed);
        foreach (var child in children)
            HumanCharacteristicChecks.CheckEntry(child, profiles.NextBirth(), behavior.Next(), behavior.Next(2) == 0);
        families.Advance(world, now + 3);
        Require(home.Family == (parents[0], parents[1]) && village.LastBirth == now
            && parents.All(p => p.LastBirth == now) && world.Humans.Count == initial + children.Length,
            "Reservation or cooldown was not applied once.");
    }

    private static void CheckPlanning()
    {
        bool available = false;
        var lot = new Vector2I(3, 0);
        var world = new HumanEnvironment(tile => tile.LengthSquared() <= 100)
        {
            BuildingSiteOpen = tile => available && tile == lot,
        };
        var village = new HumanVillage(Vector2I.Down);
        var store = village.Shared;
        store.StoreFood(16);
        store.Wood = 8;
        store.Stone = 4;
        Require(village.PlanTownHall(Vector2I.Zero) && village.BuildStage(village.Pending)
            && village.BuildStage(village.Pending), "Missing hall.");
        for (int i = 0; i < 4; i++)
            village.Homes.Add(new(new(-3, i)) { Tier = 1 });
        for (int i = 0; i < 10; i++)
            _ = new HumanAgent(world, Vector2I.Zero, i, female: i % 2 == 0) { Village = village };
        var groups = new HumanGroups();
        groups.Advance(world, world.Families, 1);
        Require(!village.CanExpandForFamily(10) && village.Pending == null, "Missing supplies were ignored.");
        store.Wood = 4;
        store.Stone = 2;
        Require(!village.CanExpandForFamily(9) && village.CanExpandForFamily(10)
            && !village.CanExpandForFamily(16), "Spare beds or food reserve was ignored.");
        groups.Advance(world, world.Families, 2);
        Require(village.Pending == null && village.Homes.Count == 4, "Reserved a blocked lot.");
        available = true;
        groups.Advance(world, world.Families, 3);
        var project = village.Pending;
        Require(project?.Access == lot && village.Homes.Count == 5 && village.Beds == 12,
            "Did not retry an open lot or counted unfinished beds.");
        store.Stone = 0;
        groups.Advance(world, world.Families, 4);
        Require(!village.BuildStage(project) && project == village.Pending && village.Homes.Count == 5,
            "A stalled build lost its reservation or created duplicate plans.");
        store.Stone = 2;
        Require(village.BuildStage(project) && village.Beds == 12 && village.BuildStage(project)
            && village.Beds == 15 && village.Pending == null, "Construction did not resume after restocking.");
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
