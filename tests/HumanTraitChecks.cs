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
        CheckDiplomacy();
        CheckHunting();
        CheckGathering();
        CheckWork();
        CheckTravelAndRest();
        CheckGreetingTraits();
        CheckFarmTraits();
        CheckCompany();
        CheckSpecialties();
    }

    private static void CheckDistribution()
    {
        var catalog = HumanTraits.Catalog;
        var flags = Enum.GetValues<T>().Where(t => t != T.None).ToArray();
        Check(flags.Length == 48 && catalog.Select(d => d.Icon).SequenceEqual(Enumerable.Range(0, flags.Length))
            && flags.Distinct().Count() == flags.Length && flags.All(t => System.Numerics.BitOperations.IsPow2((ulong)t))
            && flags.Order().SequenceEqual(catalog.Select(d => d.Trait).Order())
            && catalog.Select(d => d.Name).Distinct().Count() == flags.Length, "Invalid trait catalog.");
        var high = new HumanAttributes(100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100);
        const T inverse = T.Tiny | T.Sluggish | T.Frail | T.Coward | T.Greedy | T.Lazy | T.Homebody
            | T.LoneWolf | T.Scatterbrain | T.Reserved;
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

        const int samples = 131072;
        var counts = new int[catalog.Count];
        var histogram = new int[catalog.Count + 1];
        var originalHistogram = new int[5];
        var random = new Random(1701);
        for (int i = 0; i < samples; i++)
        {
            int seed = random.Next();
            var traits = HumanTraits.Generate(seed, HumanAttributes.Generate(seed));
            int count = System.Numerics.BitOperations.PopCount((ulong)traits);
            histogram[count]++;
            // Fold 4+ into the last bucket to compare with the old capped sample.
            if (i < 32768)
                originalHistogram[Math.Min(4, System.Numerics.BitOperations.PopCount((ulong)traits & 0xFFFFFF))]++;
            for (int j = 0; j < counts.Length; j++)
                if (traits.Has(catalog[j].Trait))
                {
                    Check(!traits.Has(catalog[j].Opposite), "Conflicting named traits.");
                    counts[j]++;
                }
        }
        Check(originalHistogram.SequenceEqual([7231, 11628, 8557, 3950, 1402]), "Original trait distribution changed.");
        for (int j = 0; j < counts.Length; j++)
        {
            // Opposites slightly reduce the marginal rates.
            double rate = counts[j] / (double)samples;
            double expected = catalog[j].Chance(Neutral);
            Check(rate >= expected * 0.82 && rate <= expected * 1.12,
                $"{catalog[j].Name} frequency drifted to {rate:P2}.");
        }
        int maximum = Array.FindLastIndex(histogram, n => n > 0);
        GD.Print($"Trait sample n={samples}, counts for 0..{maximum} traits [{string.Join(", ", histogram[..(maximum + 1)])}]");
    }

    private static void CheckSurvival()
    {
        var survivor = Make(new(Line), T.SecondChance | T.IronBody);
        survivor.TryTakePredatorHit(100);
        Check(!survivor.SecondChanceSpent && survivor.Needs.HP.Current == 25, "Protection ran before armor.");
        survivor.TryTakePredatorHit(40);
        Check(survivor.SecondChanceSpent && survivor.Needs.HP.Current == 1 && survivor.CanBeHunted,
            "Second Chance failed to prevent a fatal hit.");
        survivor.TryTakePredatorHit(2);
        Check(survivor.Death == HumanDeath.Predation, "Second Chance fired twice.");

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

    private static void CheckDiplomacy()
    {
        var world = new HumanEnvironment(Line);
        var peer = Make(world, T.None);
        var natural = Make(world, T.NaturalLeader);
        var village = new HumanVillage(Vector2I.Zero);
        natural.Village = village;
        const HumanSkill skill = HumanSkill.Diplomacy;
        village.UpdatePriority([natural], 0);
        village.UpdatePriority([natural], 90);
        Check(natural.Skills[skill] == 0, "A lone resident trained Diplomacy.");
        peer.Village = village;
        village.UpdatePriority([peer, natural], 90);
        Check(village.Leader == natural && natural.Skills[skill] == 30 && peer.Skills[skill] == 0,
            "Leading other residents did not recognize Natural Leader.");
        for (int i = 0; i < 100; i++)
            village.UpdatePriority([peer, natural], 101);
        Check(natural.Skills[skill] == 30, "Repeated decisions generated leadership practice.");
        village.UpdatePriority([peer, natural], 126);
        Check(natural.Skills[skill] == 39, "A year in office missed Natural Leader practice.");
        natural.Needs.HP.Damage(51);
        village.UpdatePriority([peer, natural], 127);
        village.UpdatePriority([peer, natural], 163);
        Check(village.Leader == peer && peer.Skills[skill] == 16 && natural.Skills[skill] == 39,
            "Leadership practice did not follow the new incumbent.");
        natural.Needs.HP.Heal(51);
        village.UpdatePriority([peer, natural], 164);
        Check(village.Leader == natural && natural.Skills[skill] == 39, "Re-election changed earned Diplomacy.");
        village.UpdatePriority([peer, natural], 600);
        Check(natural.Skills[skill] == 100, "Leadership practice missed the cap.");

        var novice = Make(world, T.None);
        var trained = Make(world, T.Genius);
        trained.Skills.Practice(skill, Neutral);
        var next = new HumanVillage(Vector2I.Right);
        novice.Village = trained.Village = next;
        next.UpdatePriority([novice, trained], 0);
        Check(next.Leader == trained, "Diplomacy did not break a local tie ahead of seniority.");
        next.UpdatePriority([novice, trained], 36);
        Check(next.Leader == trained && trained.Skills[skill] == 19, "Genius missed leadership practice.");
        var host = new HumanVillage(Vector2I.Left);
        var first = Make(world, T.None);
        var second = Make(world, T.None);
        first.Village = second.Village = host;
        host.UpdatePriority([first, second], 45);
        host.Absorb(next, trained, 50);
        novice.Village = trained.Village = host;
        host.UpdatePriority([first, second, novice, trained], 54);
        Check(host.Leader == trained && trained.Skills[skill] == 23 && first.Skills[skill] == 10,
            "The merger did not preserve the winner's practice schedule.");
    }

    private static void CheckHunting()
    {
        (HumanAgent Hunter, HumanOutcome Outcome) Hunt(bool trained, HuntResult result, T traits = T.TeamPlayer)
        {
            var prey = new HumanPrey(1, HumanMotion.Anchor(Vector2I.Right), 2);
            var world = new HumanEnvironment(Line)
            {
                Prey = _ => [prey], ResolvePrey = _ => prey, StrikePrey = (_, _, _) => result,
            };
            var hunter = Make(world, traits);
            hunter.Needs.Hunger = 0.7;
            if (trained)
                for (int i = 0; i < 40; i++) hunter.Skills.Practice(Kind.Hunt, Neutral);
            for (int i = 0; i < 50 && hunter.Memory.Outcomes.Count == 0; i++) hunter.Advance(0.05);
            return (hunter, hunter.Memory.Outcomes.Single(o => o.Action == Kind.Hunt));
        }
        var novice = Hunt(false, HuntResult.Captured);
        var expert = Hunt(true, HuntResult.Captured);
        Check(novice.Hunter.Skills[HumanSkill.Hunting] == 9 && expert.Hunter.Skills[HumanSkill.Hunting] == 100
            && Hunt(false, HuntResult.Miss).Hunter.Skills[HumanSkill.Hunting] == 0,
            "Only successful hunts should train Hunting once.");
        Near(expert.Outcome.AttemptFatigue, novice.Outcome.AttemptFatigue * 0.85, "Hunting effort");
        Near(Hunt(true, HuntResult.Captured, T.Tracker).Outcome.AttemptFatigue,
            expert.Outcome.AttemptFatigue * 0.8, "Tracker with Hunting practice");
        Near(expert.Outcome.Duration, novice.Outcome.Duration, "Hunting animation duration");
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
        var genius = new HumanSkills(T.Genius);
        genius.Practice(Kind.Till, Neutral with { Intelligence = 51 });
        Near(genius.WorkRate(Kind.Till), 1 + 0.15 * 4.515 / 100, "Fractional Genius practice");
        genius.Practice(Kind.BuildStructure, Neutral with { Intelligence = 51 });
        Near(genius.WorkRate(Kind.BuildPasture), 1 + 0.15 * 9.03 / 100, "Weighted Genius practice");
        var legacy = new HumanSkills();
        legacy.Practice(Kind.BuildStructure, Neutral, legacyWork: true);
        legacy.Practice(Kind.Hunt, Neutral, legacyWork: true);
        Check(legacy[HumanSkill.Construction] == 3 && legacy[HumanSkill.Hunting] == 0,
            "Skill tuning changed historical replay practice.");

        int TameTicks(T traits, bool trained)
        {
            var prey = new HumanPrey(1, HumanMotion.Anchor(Vector2I.Right), 4, AnimalSpecies.Chicken);
            var world = new HumanEnvironment(Line)
            {
                Prey = _ => [prey], ResolvePrey = _ => prey, AdoptPrey = (_, _) => true,
            };
            var handler = Make(world, traits);
            handler.Village = new(Vector2I.Zero) { Pastures = { new(Vector2I.Right * 4) } };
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

    private static void CheckTravelAndRest()
    {
        var carrier = Make(new(Line), T.PackRat | T.Tireless);
        Check(carrier.Inventory is { FoodCapacity: 12, WoodCapacity: 12, StoneCapacity: 5 },
            "Pack Rat capacities");
        carrier.Inventory.StoreFood(9);
        carrier.Advance(0.1);
        Near(carrier.Needs.Fatigue, 0.04 + 0.08 * 0.025 * 0.6 * 1.2, "Loaded travel fatigue");
        carrier.Inventory.TakeMeal();
        Near(carrier.TravelStamina, carrier.Stamina, "Unloaded travel fatigue");

        var napper = Make(new(Line), T.Catnapper | T.Scatterbrain);
        napper.Memory.Observe(HumanResource.Food, Vector2I.Right, true);
        napper.Memory.Block(Vector2I.Left);
        napper.Needs.Fatigue = 0.7;
        napper.Advance(1);
        Check(napper.Action == Kind.Rest && napper.Memory.Remembers(HumanResource.Food, Vector2I.Right),
            "Rest cleared a memory too early.");
        napper.Advance(0.5);
        Check(napper.Action == null && !napper.Memory.Remembers(HumanResource.Food, Vector2I.Right)
            && napper.Memory.IsBlocked(Vector2I.Left), "Scatterbrain forgot the wrong memories.");
        Near(napper.Needs.Fatigue, 0.205, "Catnap recovery");

        Kind? Seek(T traits, int distance)
        {
            var world = new HumanEnvironment(tile => tile.Y == 0 && Math.Abs(tile.X) <= 30)
            {
                HasResource = (kind, tile) => kind == HumanResource.Food && tile.X == distance,
            };
            var forager = Make(world, traits);
            forager.Needs.Hunger = 0.65;
            forager.Advance(0.1);
            return forager.Action;
        }
        Check(Seek(T.None, 26) == Kind.Roam && Seek(T.BerryNose, 26) == Kind.Gather
            && Seek(T.BerryNose, 27) == Kind.Roam, "Berry Nose search range.");
    }

    private static void CheckGreetingTraits()
    {
        var world = new HumanEnvironment(tile => tile == Vector2I.Zero);
        var guide = Make(world, T.Mentor | T.LivingMap | T.Storyteller);
        guide.Skills.Practice(Kind.Till, Neutral);
        guide.Memory.Observe(HumanResource.Food, Vector2I.Right * 22, true);
        guide.Memory.Observe(HumanResource.Wood, Vector2I.Left, true);
        guide.Memory.Now = 110;
        var student = Make(world, T.None);
        student.Needs.Fatigue = 0.4;
        student.Memory.Observe(HumanResource.Wood, Vector2I.Left, true);
        student.Memory.Observe(HumanResource.Wood, Vector2I.Left, false);
        guide.Advance(0.1);
        Check(student.Skills[HumanSkill.Farming] == 1 && student.Skills[HumanSkill.Gathering] == 0,
            "Mentor did not teach their best skill.");
        Check(student.Memory.Remembers(HumanResource.Food, Vector2I.Right * 22)
            && !student.Memory.Remembers(HumanResource.Wood, Vector2I.Left), "Shared map ignored fresher knowledge.");
        Make(world, T.Storyteller).Advance(0.1);
        Near(student.Needs.Fatigue, 0.32, "Stacking stories");
        student.Memory.Now = 11;
        Check(!student.Memory.Remembers(HumanResource.Food, Vector2I.Right * 22), "Shared sighting age was reset.");
        Make(world, T.Storyteller).Advance(0.1);
        Near(student.Needs.Fatigue, 0.24, "Story cooldown");
        for (int i = 0; i < 5; i++)
            guide.Skills.Teach(student.Skills);
        Check(student.Skills[HumanSkill.Farming] == 3, "Mentoring exceeded teacher skill.");
    }

    private static void CheckFarmTraits()
    {
        var world = new HumanEnvironment(Line) { FarmSiteOpen = _ => false };
        var village = new HumanVillage(Vector2I.Left * 3);
        var farmer = Make(world, T.SeedSaver | T.Rainmaker);
        farmer.Village = village;
        var plots = world.Farms.Plots;
        foreach (var tile in new[] { Vector2I.Zero, Vector2I.Right, Vector2I.Left, Vector2I.Up, Vector2I.One })
        {
            var owner = tile == Vector2I.Up ? new HumanVillage(Vector2I.Up * 5) : village;
            world.Farms.Till(tile, owner, 0, null);
            world.Farms.Plant(tile, owner);
        }
        world.ClaimSite(Vector2I.Left, new HumanAgent(world, Vector2I.Left, 13, traits: T.None));
        farmer.Advance(1.6);
        Check(plots[Vector2I.Zero].Watered && plots[Vector2I.Right].Watered
            && !plots[Vector2I.Left].Watered && !plots[Vector2I.Up].Watered && !plots[Vector2I.One].Watered,
            "Rainmaker ignored village, claim or adjacency boundaries.");
        Check(farmer.Skills[HumanSkill.Farming] == 3, "Rainmaker awarded duplicate practice.");
        farmer.Advance(1.6);
        Check(plots[Vector2I.Zero].Weeded, "Seed Saver setup failed.");
        world.Farms.Advance(HumanFarms.GrowSeconds);
        farmer.Advance(1.6);
        Check(farmer.Inventory.Food == 3 && plots[Vector2I.Zero] is
            { Stage: FarmStage.Growing, Weeded: false, Watered: false }, "Seed Saver did not start a fresh crop.");
        Check(world.Farms.Harvest(Vector2I.Right, village, farmer.Inventory, replantWeeded: true) == 2
            && plots[Vector2I.Right].Stage == FarmStage.Tilled, "Untended crop replanted itself.");
    }

    private static void CheckCompany()
    {
        bool Gather(T traits, int distance)
        {
            var world = new HumanEnvironment(Line)
            {
                HasResource = (kind, tile) => kind == HumanResource.Food && tile == Vector2I.Zero,
                TakeResource = (_, _) => "berries",
            };
            var worker = Make(world, traits);
            _ = new HumanAgent(world, Vector2I.Right * distance, 1, traits: T.None);
            worker.Needs.Hunger = 0.65;
            worker.Advance(1.4);
            return worker.Inventory.Food == 1;
        }
        Check(Gather(T.TeamPlayer, 3) && !Gather(T.TeamPlayer, 4)
            && !Gather(T.LoneWolf, 3) && Gather(T.LoneWolf, 4), "Company bonus range or direction.");
    }

    private static void CheckSpecialties()
    {
        var traveler = Make(new(Line), T.Tiny | T.Sluggish | T.Tireless);
        Near(1 / traveler.TravelStamina, 0.9 * 0.85 * 0.6, "Stacked travel savings");
        Near(1 / traveler.Stamina, 0.6, "Travel savings outside travel");
        var legacy = Make(new(Line) { LegacyTraits = true }, T.Tiny | T.Sluggish | T.Tracker);
        Near(legacy.TravelStamina, 1, "Legacy travel effort");
        Check(legacy.Traits == (T.Tiny | T.Sluggish), "New trait in an old world.");
        var diner = Make(new(Line), T.Glutton);
        diner.Needs.Hunger = 0.9;
        diner.Needs.Fatigue = 0.2;
        diner.Inventory.StoreFood(1);
        diner.Advance(1.5);
        Near(diner.Needs.Fatigue, 0.12, "Glutton meal recovery");

        foreach (var (traits, action, rate) in new[]
        {
            (T.Woodworker, Kind.GatherWood, 1.25), (T.Woodworker, Kind.Chop, 1.25),
            (T.Woodworker, Kind.CraftAxe, 1.25), (T.Prospector, Kind.GatherStone, 1.15),
            (T.MasterBuilder, Kind.BuildStructure, 1.25), (T.MasterBuilder, Kind.BuildPasture, 1.25),
            (T.Quartermaster, Kind.FetchProvisions, 1.25), (T.Quartermaster, Kind.StockPantry, 1.25),
            (T.Quartermaster, Kind.StockpileWithdraw, 1.25), (T.Quartermaster, Kind.HomeDeposit, 1.25),
            (T.Woodworker | T.Prospector | T.Quartermaster | T.MasterBuilder, Kind.Gather, 1.0),
        })
            Near(traits.Productivity(action), rate, $"{traits} on {action}");

        Kind? Seek(T traits, int distance, bool stone)
        {
            var site = Vector2I.Right * distance;
            var world = new HumanEnvironment(t => t.Y == 0 && Math.Abs(t.X) <= 30)
            {
                HasResource = (r, tile) => stone && r == HumanResource.Stone && tile == site,
                Prey = _ => [new(1, HumanMotion.Anchor(site), 2)],
                ResolvePrey = _ => new(1, HumanMotion.Anchor(site), 2),
            };
            var seeker = Make(world, traits);
            if (!stone) seeker.Needs.Hunger = 0.75;
            seeker.Advance(0.05);
            return seeker.Action;
        }
        Check(Seek(T.None, 26, true) != Kind.GatherStone && Seek(T.Prospector, 26, true) == Kind.GatherStone
            && Seek(T.Prospector, 27, true) != Kind.GatherStone, "Prospector range.");
        Check(Seek(T.None, 8, false) != Kind.Hunt && Seek(T.Tracker, 8, false) == Kind.Hunt
            && Seek(T.Tracker, 9, false) != Kind.Hunt, "Tracker range.");

        Near((T.Camper | T.Catnapper).RestRate(false), 0.33 * 1.25, "Camping nap");
        Near(T.DeepSleeper.RestRate(false), 0.22 * 0.9, "Sleeping outside");
        Near(T.Camper.RestRate(true), 0.32 * 0.9, "Camper indoors");
        Near(T.DeepSleeper.RestRate(true), 0.32 * 1.25, "Sleeping at home");

        var meeting = new HumanEnvironment(tile => tile == Vector2I.Zero);
        var outgoing = new HumanAgent(meeting, Vector2I.Zero, 1, 0, attributes: Neutral, traits: T.Outgoing);
        var reserved = new HumanAgent(meeting, Vector2I.Zero, 2, 0, attributes: Neutral, traits: T.Reserved);
        outgoing.Advance(0.1);
        Near(outgoing.AffinityWith(reserved), 0.13, "Outgoing first greeting");
        Near(reserved.AffinityWith(outgoing), 0.08, "Reserved first greeting");
        reserved.Advance(3.1);
        outgoing.Advance(3.1);
        Near(outgoing.AffinityWith(reserved), 0.23, "Outgoing repeat greeting");
        Near(reserved.AffinityWith(outgoing), 0.21, "Reserved repeat greeting");

        var quick = new HumanSkills(T.QuickStudy);
        var late = new HumanSkills(T.LateBloomer);
        for (int i = 0; i < 11; i++)
        {
            quick.Practice(Kind.Till, Neutral);
            late.Practice(Kind.Till, Neutral);
        }
        Near(quick.WorkRate(Kind.Till), 1 + 0.15 * 39 / 100, "Quick Study until 30");
        Near(late.WorkRate(Kind.Till), 1 + 0.15 * 33.75 / 100, "Late Bloomer from 30");
        var bright = new HumanSkills(T.QuickStudy | T.Genius);
        bright.Practice(Kind.Till, Neutral with { Intelligence = 51 });
        Near(bright.WorkRate(Kind.Till), 1 + 0.15 * 4.515 * 1.25 / 100, "Stacked fractional practice");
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
