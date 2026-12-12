using System;
using System.Linq;
using Godot;
using Kinfield.People;
using Kinfield.Simulation;
using Kind = Kinfield.People.HumanActionKind;
using T = Kinfield.People.HumanTrait;

namespace Kinfield.Tests;

internal static class HumanTraitChecks
{
    private static readonly HumanAttributes Neutral = HumanAttributes.Neutral;

    internal static void Run()
    {
        CheckDistribution();
        CheckSurvival();
        CheckDecisions();
        CheckGathering();
        CheckWork();
    }

    private static void CheckDistribution()
    {
        var catalog = HumanTraits.Catalog;
        var flags = Enum.GetValues<T>().Where(t => t != T.None).ToArray();
        Check(flags.Distinct().Count() == flags.Length && flags.All(t => System.Numerics.BitOperations.IsPow2((uint)t))
            && flags.Order().SequenceEqual(catalog.Select(d => d.Trait).Order())
            && catalog.Select(d => d.Name).Distinct().Count() == flags.Length, "Invalid trait catalog.");
        var high = new HumanAttributes(100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100);
        const T inverse = T.Tiny | T.Sluggish | T.Frail | T.Coward | T.Greedy | T.Lazy | T.Homebody;
        foreach (var entry in catalog)
        {
            Check(entry.Opposite == T.None || catalog.Any(d => d.Trait == entry.Opposite
                && d.Opposite == entry.Trait && d != entry), $"Broken opposite for {entry.Name}.");
            double rate = (int)entry.Rarity / 100.0;
            double bias = entry.Trait == T.Lucky ? 0 : inverse.Has(entry.Trait) ? -0.75 : 0.75;
            Near(entry.Chance(default), rate * (1 - bias), entry.Name);
            Near(entry.Chance(Neutral), rate, entry.Name);
            Near(entry.Chance(high), rate * (1 + bias), entry.Name);
        }

        const int samples = 32768;
        var counts = new int[catalog.Count];
        var histogram = new int[5];
        var random = new Random(1701);
        for (int i = 0; i < samples; i++)
        {
            int seed = random.Next();
            var traits = HumanTraits.Generate(seed, HumanAttributes.Generate(seed));
            int count = System.Numerics.BitOperations.PopCount((uint)traits);
            Check(count <= 4, "Generated too many traits.");
            histogram[count]++;
            for (int j = 0; j < counts.Length; j++)
                if (traits.Has(catalog[j].Trait))
                {
                    Check(!traits.Has(catalog[j].Opposite), "Conflicting named traits.");
                    counts[j]++;
                }
        }
        for (int j = 0; j < counts.Length; j++)
        {
            // Opposites and the four-slot cap slightly reduce the marginal rates.
            double rate = counts[j] / (double)samples;
            double expected = catalog[j].Chance(Neutral);
            Check(rate >= expected * 0.82 && rate <= expected * 1.12,
                $"{catalog[j].Name} frequency drifted to {rate:P2}.");
        }
        GD.Print($"Trait sample n={samples}, counts for 0..4 traits [{string.Join(", ", histogram)}]");
    }

    private static void CheckSurvival()
    {
        foreach (var (trait, factor) in new[] { (T.Glutton, 1.35), (T.SmallAppetite, 0.75), (T.None, 1.0) })
        {
            var agent = Make(new(_ => true), trait | T.Regenerative);
            var needs = agent.Needs;
            needs.Hunger = 0;
            needs.HP.Damage(20);
            needs.Advance(10, 0, 1, HumanStage.Adult);
            Near(needs.Hunger, 0.11 * factor, trait.ToString());
            Near(needs.HP.Current, 80.8, "Regeneration after delay");
            needs.Hunger = 0.5;
            needs.Advance(1, 0, 1, HumanStage.Adult);
            Near(needs.HP.Current, 80.8, "Regeneration while hungry");
        }

        Kind? Respond(T trait, int damage, int distance = 1)
        {
            var world = new HumanEnvironment(Line)
            {
                Threats = _ => [new(1, HumanMotion.Anchor(Vector2I.Left * distance), false)],
                RepelPredator = (_, _, _) => true,
            };
            var agent = Make(world, trait);
            agent.Needs.HP.Damage(damage);
            agent.Advance(0.05);
            return agent.Action;
        }
        Check(Respond(T.Brave, 45) == Kind.Fight && Respond(T.Brave, 46) == Kind.Flee
            && Respond(T.None, 45) == Kind.Flee && Respond(T.Coward, 0) == Kind.Flee
            && Respond(T.Coward, 0, 3) == Kind.Flee && Respond(T.None, 0, 3) == Kind.Roam,
            "Courage traits did not respect health or caution thresholds.");

        var elder = new HumanAgent(new(Line), Vector2I.Zero, 17, HumanLife.MaximumAge - 0.05,
            attributes: Neutral, traits: T.LongLived | T.LightningFast);
        elder.Advance(0.1);
        Check(elder.Death == HumanDeath.None && elder.Life.Stage == HumanStage.Elder,
            "Long-Lived failed to extend old age.");
        Near(elder.Pace, 0.75 * 1.4, "Elder travel speed");
        elder.Advance(elder.MaximumAge - elder.Life.Age + 0.01);
        Check(elder.Death == HumanDeath.OldAge, "Long-Lived exceeded its maximum age.");

        var hungry = Make(new(Line), T.Workaholic | T.Adventurous | T.Glutton | T.Brave);
        hungry.Inventory.StoreFood(1);
        hungry.Needs.Hunger = 0.9;
        hungry.Advance(0.1);
        Check(hungry.Action == Kind.Eat, "Stacked traits displaced an urgent meal.");
    }

    private static void CheckDecisions()
    {
        int Roam(T trait)
        {
            var human = Make(new(Line), trait);
            human.Advance(0.05);
            return Math.Abs(human.Destination.Value.X);
        }
        Check(Roam(T.Adventurous) is >= 19 and <= 20 && Roam(T.Homebody) is >= 1 and <= 5,
            "Leisure search ignored trait range.");

        var village = new HumanVillage(Vector2I.Zero);
        var home = new HumanVillage.Shelter(Vector2I.Right * 4) { Tier = 1 };
        village.Homes.Add(new(Vector2I.Left * 4) { Tier = 1 });
        village.Homes.Add(home);
        var resident = Make(new(Line), T.Homebody);
        resident.Village = village;
        resident.Home = home;
        resident.Advance(0.05);
        Check(resident.Destination?.X >= 3, "Homebody wandered to a different family's house.");

        var world = new HumanEnvironment(Line);
        var peer = Make(world, T.None);
        var leader = Make(world, T.NaturalLeader);
        village.UpdatePriority([peer], 0);
        double score = village.LeaderScore;
        village.UpdatePriority([peer, leader], 21);
        Check(village.Leader == leader, "Natural Leader lost an otherwise equal election.");
        Near(village.LeaderScore, score + 0.12, "Leadership bonus");
        leader.Needs.HP.Damage(51);
        village.UpdatePriority([peer, leader], 22);
        Check(village.Leader == peer, "Natural Leader bypassed eligibility.");

        Kind? Choose(T traits, double hunger, bool wood = false, byte curiosity = 50)
        {
            var patch = new HumanEnvironment(Line)
            {
                HasResource = (kind, tile) => wood && kind == HumanResource.Wood && tile == Vector2I.Zero,
            };
            var giver = new HumanAgent(patch, Vector2I.Zero, 17,
                attributes: Neutral with { Curiosity = curiosity }, traits: traits);
            var other = new HumanAgent(patch, Vector2I.Right, 22, attributes: Neutral, traits: T.None);
            giver.Inventory.StoreFood(2);
            other.Needs.Hunger = hunger;
            giver.Advance(0.05);
            return giver.Action;
        }
        Check(Choose(T.Kindhearted, 0.61) == Kind.OfferFood && Choose(T.None, 0.61) == Kind.Roam
            && Choose(T.Greedy, 0.75) == Kind.Roam && Choose(T.None, 0.75) == Kind.OfferFood,
            "Sharing traits failed to change a close decision.");
        Check(Choose(T.Workaholic, 1, true) == Kind.GatherWood && Choose(T.None, 1, true) == Kind.OfferFood
            && Choose(T.Lazy, 0, true, 100) == Kind.Roam && Choose(T.None, 0, true, 100) == Kind.GatherWood,
            "Work and leisure traits failed to change a close decision.");

        var family = new HumanEnvironment(tile => tile == Vector2I.Zero);
        var parent = new HumanAgent(family, Vector2I.Zero, 17, traits: T.Kindhearted,
            attributes: Neutral with { Generosity = 100, Sociability = 100 });
        var neighbor = Make(family, T.None);
        var child = new HumanAgent(family, Vector2I.Zero, 22, age: 0, parents: [parent]);
        parent.Advance(1); // Greet the neighbor before deciding how to share.
        parent.Inventory.StoreFood(3);
        neighbor.Needs.Hunger = 1;
        child.Needs.Hunger = 0.7;
        parent.Advance(0.1);
        Check(child.Action == Kind.ReceiveFood, "Voluntary generosity displaced a dependent's meal.");

        var worksite = new HumanEnvironment(Line)
        {
            HasResource = (kind, tile) => kind == HumanResource.Wood && tile == Vector2I.Zero,
        };
        var worker = new HumanAgent(worksite, Vector2I.Zero, 17, traits: T.Workaholic | T.Greedy,
            attributes: Neutral with { Strength = 100, Endurance = 100, Diligence = 100 });
        worker.Village = new(Vector2I.Left);
        worker.Village.Clearing[Vector2I.Zero] = (HumanResource.Wood, 1);
        worker.Inventory.StoreFood(2);
        var dependent = new HumanAgent(worksite, Vector2I.Right, 19, age: 0, parents: [worker]);
        dependent.Needs.Hunger = 0.7;
        worker.Advance(0.7);
        Check(dependent.Inventory.Food == 1, "Work priority displaced a dependent's meal.");
    }

    private static void CheckGathering()
    {
        var world = new HumanEnvironment(cell => cell == Vector2I.Zero)
        {
            HasResource = (kind, _) => kind == HumanResource.Food,
            TakeResource = (_, _) => "berries",
        };
        var human = Make(world, T.Lucky);
        int bonuses = 0;
        for (int i = 0; i < 1000; i++)
        {
            human.Needs.Hunger = 0.41;
            human.Advance(1.7);
            Check(human.Inventory.Food is 1 or 2, "Lucky gave an invalid yield.");
            bonuses += human.Inventory.Food - 1;
            while (human.Inventory.TakeMeal()) { }
        }
        Check(bonuses is >= 150 and <= 250, $"Lucky yielded {bonuses} bonuses in 1000 gathers.");
        human.Inventory.StoreFood(human.Inventory.FoodCapacity - 1);
        for (int i = 0; i < 100; i++)
        {
            human.Needs.Hunger = 0.41;
            human.Advance(1.7);
            Check(human.Inventory.Food == human.Inventory.FoodCapacity, "Lucky lost the last slot.");
            human.Inventory.TakeMeal();
        }
    }

    private static void CheckWork()
    {
        var genius = new HumanSkills(genius: true);
        genius.Practice(Kind.Till, Neutral with { Intelligence = 51 });
        Near(genius.WorkRate(Kind.Till), 1 + 0.15 * 4.515 / 100, "Fractional Genius practice");

        int TameTicks(T traits, bool trained)
        {
            var prey = new HumanPrey(1, HumanMotion.Anchor(Vector2I.Right), 4, AnimalSpecies.Chicken);
            var world = new HumanEnvironment(Line)
            {
                Prey = _ => [prey], ResolvePrey = _ => prey, AdoptPrey = (_, _) => true,
            };
            var handler = Make(world, traits);
            handler.Village = new(Vector2I.Zero) { Pasture = new(Vector2I.Right * 4) };
            handler.Village.Homes.Add(new(Vector2I.Left) { Tier = 1 });
            if (trained)
                for (int i = 0; i < 40; i++)
                    handler.Skills.Practice(Kind.FeedLivestock, Neutral);
            for (int tick = 1; tick <= 100; tick++)
            {
                handler.Advance(0.01);
                if (handler.Memory.Outcomes.Any(o => o.Action == Kind.TameLivestock && o.Status == HumanActionStatus.Success))
                    return tick;
            }
            throw new InvalidOperationException($"Taming stalled on {handler.Action}.");
        }
        int normal = TameTicks(T.None, false);
        int friend = TameTicks(T.BeastFriend, false);
        Check(friend < normal && TameTicks(T.None, true) < normal && TameTicks(T.BeastFriend, true) < friend,
            "Taming ignored Husbandry or Beast Friend.");

        bool Water(T traits, bool trained)
        {
            var world = new HumanEnvironment(Line) { FarmSiteOpen = _ => false };
            var village = new HumanVillage(Vector2I.Left * 3);
            world.Farms.Till(Vector2I.Zero, village, 0, null);
            world.Farms.Plant(Vector2I.Zero, village);
            world.Advance(HumanFarms.GrowSeconds - 1.5);
            var farmer = Make(world, traits);
            farmer.Village = village;
            if (trained)
                for (int i = 0; i < 40; i++)
                    farmer.Skills.Practice(Kind.Plant, Neutral);
            for (int i = 0; i < 145; i++)
                world.Advance(0.01);
            return world.Farms.Plots[Vector2I.Zero].Watered;
        }
        Check(!Water(T.None, false) && Water(T.GreenThumb, false) && Water(T.None, true),
            "Crop deadline ignored actual work speed.");
    }

    private static bool Line(Vector2I tile) => tile.Y == 0 && Math.Abs(tile.X) <= 24;
    private static HumanAgent Make(HumanEnvironment world, T traits) =>
        new(world, Vector2I.Zero, 17, attributes: Neutral, traits: traits);

    private static void Near(double actual, double expected, string label) =>
        Check(Math.Abs(actual - expected) < 1e-6, $"{label} expected {expected}, got {actual}.");

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
