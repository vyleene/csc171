using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Simulation;
using Kinfield.Structures;
using Kinfield.Terrain;
using Kind = Kinfield.People.HumanActionKind;
using Resource = Kinfield.People.HumanResource;
using Status = Kinfield.People.HumanActionStatus;

namespace Kinfield.Tests;

// No Main scene, renderers, or assets are loaded by these checks.
public partial class HumanSimulationCheck : Node
{
    public override void _Ready()
    {
        try
        {
            CheckAttributes();
            CheckNamedTraits();
            CheckLearning();
            HumanTraitChecks.Run();
            HumanCharacteristicChecks.Run();
            CheckMotion();
            CheckPopulationSpace();
            CheckRoamAndEscape();
            CheckDefense();
            CheckForagingAndClaims();
            CheckRememberedForage();
            CheckResourceResume();
            CheckCraftAndChop();
            CheckHunting();
            CheckLivestockRaising();
            CheckSocial();
            CheckVillage();
            CheckFarming();
            CheckVillageLayout();
            CheckCompactFields();
            CheckSiteClearing();
            CheckGroupFormation();
            CheckFamily();
            CheckFamilyDiagnostics();
            HumanHousingChecks.Run();
            HumanFamilyChecks.Run();
            CheckLifeAndNeeds();
            CheckGeneratedTerrain();
            GD.Print("Human simulation checks passed.");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private static void CheckAttributes()
    {
        var neutral = HumanAttributes.Neutral;
        var low = new HumanAttributes(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        var high = new HumanAttributes(100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100);
        foreach (var action in Enum.GetValues<Kind>())
        {
            Near(neutral.Preference(action), 1, $"Neutral {action}");
            Near(neutral.WorkRate(action), 1, $"Neutral rate {action}");
            Check(low.Preference(action) >= 0.74999 && high.Preference(action) <= 1.25001,
                $"Unbounded preference for {action}.");
        }
        const int samples = 4096;
        var totals = new double[12];
        var squares = new double[12];
        for (int seed = 0; seed < samples; seed++)
        {
            var t = HumanAttributes.Generate(seed);
            Check(t == HumanAttributes.Generate(seed), "Trait rolls changed on replay.");
            byte[] values = [t.Curiosity, t.Endurance, t.Strength, t.Intelligence,
                t.Sociability, t.Generosity, t.Courage, t.Diligence, t.Recall, t.Vitality, t.Dexterity, t.Empathy];
            for (int i = 0; i < values.Length; i++)
            {
                Check(values[i] <= 100, "Trait out of range.");
                totals[i] += values[i];
                squares[i] += values[i] * values[i];
            }
        }
        for (int i = 0; i < totals.Length; i++)
        {
            double mean = totals[i] / samples;
            double deviation = Math.Sqrt(squares[i] / samples - mean * mean);
            Check(Math.Abs(mean - 50) < 1.5 && Math.Abs(deviation - 15) < 1.5, $"Trait distribution {i} drifted.");
        }

        foreach (var attributes in new[] { low, high })
        {
            var world = new HumanEnvironment(_ => true);
            var parent = new HumanAgent(world, Vector2I.Zero, 22, traits: HumanTrait.None, attributes: attributes);
            parent.Skills.Practice(Kind.Plant, attributes);
            var child = new HumanAgent(world, Vector2I.Right, 81, 0, parents: [parent]);
            Check(child.Skills[HumanSkill.Farming] == 0, "A newborn inherited practice.");
            Check(child.Attributes == HumanAttributes.Generate(81), "A parent changed the newborn trait roll.");
            parent.Inventory.StoreFood(1);
            parent.Needs.Hunger = 0.95;
            parent.Advance(0.1);
            Check(parent.Action == Kind.Eat, "Personality displaced urgent food.");
            var danger = new Patch(cell => Math.Abs(cell.X) < 5 && cell.Y == 0)
                { Threats = [new(1, HumanMotion.Anchor(Vector2I.Left))] };
            var runner = new HumanAgent(danger.World, Vector2I.Zero, 42, traits: HumanTrait.None, attributes: attributes);
            runner.Advance(0.1);
            Check(runner.Action == Kind.Flee, "Personality displaced escape.");
        }

        Kind? ChooseWithSurplus(byte generosity)
        {
            var world = new HumanEnvironment(InBounds);
            var giver = new HumanAgent(world, Vector2I.Zero, 7, traits: HumanTrait.None, attributes: neutral with { Generosity = generosity });
            var neighbor = new HumanAgent(world, Vector2I.Right, 8);
            giver.Inventory.StoreFood(2);
            neighbor.Needs.Hunger = 0.61;
            giver.Advance(0.1);
            return giver.Action;
        }
        Check(ChooseWithSurplus(100) == Kind.OfferFood && ChooseWithSurplus(0) == Kind.Roam,
            "Generosity did not change a close sharing decision.");

        int CraftTicks(byte intelligence)
        {
            var human = new HumanAgent(new(cell => cell == Vector2I.Zero), Vector2I.Zero, 5,
                traits: HumanTrait.None, attributes: neutral with { Intelligence = intelligence });
            human.Inventory.Wood = 2;
            human.Inventory.Stone = 3;
            for (int tick = 1; tick <= 100; tick++)
            {
                human.Advance(1.0 / 60);
                if (human.Inventory.HasAxe)
                    return tick;
            }
            throw new InvalidOperationException("Crafting stalled.");
        }
        Check(CraftTicks(100) < CraftTicks(0), "Intelligence did not affect crafting.");
    }

    private static void CheckNamedTraits()
    {
        var neutral = HumanAttributes.Neutral;
        var strong = neutral with { Strength = 100, Vitality = 100 };
        var weak = neutral with { Strength = 0, Vitality = 0 };
        int bigStrong = 0, bigWeak = 0;
        var seen = HumanTrait.None;
        var counts = new HashSet<int>();
        for (int seed = 0; seed < 4096; seed++)
        {
            var traits = HumanTraits.Generate(seed, neutral);
            Check(traits == HumanTraits.Generate(seed, neutral), "Named traits changed on replay.");
            seen |= traits;
            int count = System.Numerics.BitOperations.PopCount((ulong)traits);
            counts.Add(count);
            foreach (var definition in HumanTraits.Catalog)
                Check(!traits.Has(definition.Trait) || !traits.Has(definition.Opposite), "Incompatible traits.");
            if (HumanTraits.Generate(seed, strong).Has(HumanTrait.BigGuy))
                bigStrong++;
            if (HumanTraits.Generate(seed, weak).Has(HumanTrait.BigGuy))
                bigWeak++;
        }
        Check(counts.Contains(0) && counts.Max() > 4 && HumanTraits.Catalog.Count == 36
            && HumanTraits.Catalog.All(entry => seen.Has(entry.Trait)), "Unreachable trait or trait count.");
        Check(bigStrong > bigWeak && bigWeak > 0 && bigStrong < 4096, "Attributes must bias the roll without forcing it.");

        HumanAgent Make(HumanTrait traits) => new(new HumanEnvironment(InBounds), Vector2I.Zero, 9,
            attributes: neutral, traits: traits);
        var big = Make(HumanTrait.BigGuy | HumanTrait.LightningFast | HumanTrait.IronBody | HumanTrait.Tireless);
        var tiny = Make(HumanTrait.Tiny | HumanTrait.Sluggish | HumanTrait.Frail);
        Check(big.Needs.HP.Maximum == 120 && tiny.Needs.HP.Maximum == 60 && big.Attributes == tiny.Attributes,
            "Physical traits changed base scores or used the wrong HP.");
        Near(big.BodyScale, 1.25, "Big Guy scale");
        Near(tiny.BodyScale, 0.8, "Tiny scale");
        big.Advance(0.1);
        tiny.Advance(0.1);
        Near(big.Motion.Position.DistanceTo(HumanMotion.Anchor(Vector2I.Zero)), 0.112, "Fast travel");
        Near(tiny.Motion.Position.DistanceTo(HumanMotion.Anchor(Vector2I.Zero)), 0.06, "Slow travel");
        Near(big.Needs.Fatigue, 0.04 + 0.112 * 0.025 * 0.6, "Tireless exertion");
        big.TryTakePredatorHit(20);
        Near(big.Needs.HP.Current, 105, "Iron Body damage");
        var genius = Make(HumanTrait.Genius | HumanTrait.LongLived);
        genius.Skills.Practice(Kind.Till, neutral);
        genius.Skills.Practice(Kind.Plant, neutral);
        Check(genius.Skills[HumanSkill.Farming] == 9, "Genius learning rate");
        Near(genius.MaximumAge, 117 * HumanLife.SecondsPerYear, "Long lifespan");
        var child = new HumanAgent(new(InBounds), Vector2I.Zero, 81, 0, parents: [big, tiny]);
        Check(child.Traits == HumanTraits.Generate(81, child.Attributes), "Traits depended on parents.");
    }

    private static void CheckLearning()
    {
        var neutral = HumanAttributes.Neutral;
        foreach (byte score in new byte[] { 0, 50, 100 })
        {
            var world = new HumanEnvironment(InBounds);
            var attributes = neutral with { Recall = score, Vitality = score, Dexterity = score, Empathy = score };
            var human = new HumanAgent(world, Vector2I.Zero, 10, traits: HumanTrait.None, attributes: attributes);
            human.Memory.Observe(Resource.Food, Vector2I.Right, true);
            human.Memory.Now = 110;
            Check(human.Memory.Remembers(Resource.Food, Vector2I.Right) == (score >= 50)
                && human.Memory.Remembered(Resource.Food, Vector2I.Zero, 2).Any() == (score >= 50),
                "Resource recall differed between direct lookup and search.");
            human.Needs.HP.Damage(20);
            human.Needs.Advance(8, 0, 1, HumanStage.Adult);
            Near(human.Needs.HP.Current, 80, "Vitality bypassed the recovery delay");
            human.Needs.Advance(10, 0, 1, HumanStage.Adult);
            Near(human.Needs.HP.Current, 81.5 + score / 100.0, "Vitality recovery");
            Near(attributes.WorkRate(Kind.Plant), 0.9 + score / 500.0, "Dexterity planting speed");

            var neighbor = new HumanAgent(world, Vector2I.Right, 11);
            neighbor.Needs.Hunger = 0.59;
            human.Needs.Hunger = 0.1;
            human.Inventory.StoreFood(3);
            human.Advance(0.1);
            Check((human.Action == Kind.OfferFood) == (score == 100), "Empathy did not affect early offers.");
        }

        var learner = new HumanSkills();
        learner.Practice(Kind.Till, neutral);
        Check(learner[HumanSkill.Farming] == 3 && learner[HumanSkill.Construction] == 0,
            "Practice leaked into another skill.");
        learner.Practice(Kind.Harvest, neutral with { Intelligence = 100, Diligence = 100 });
        Check(learner[HumanSkill.Farming] == 7, "Learning aptitude did not increase skill gain.");
        for (int i = 0; i < 100; i++)
            learner.Practice(Kind.Plant, neutral);
        Check(learner[HumanSkill.Farming] == 100, "Practice exceeded the skill cap.");
        Near(learner.WorkRate(Kind.Weed), 1.15, "Farming bonus");
        Near(learner.WorkRate(Kind.Flee), 1, "Practice affected escape");

        int GatherTicks(bool experienced)
        {
            var patch = new Patch(cell => cell == Vector2I.Zero);
            patch.Sites.Add((Resource.Food, Vector2I.Zero), "food_forage_berries");
            var worker = new HumanAgent(patch.World, Vector2I.Zero, 9, traits: HumanTrait.None, attributes: neutral);
            if (experienced)
                for (int i = 0; i < 40; i++)
                    worker.Skills.Practice(Kind.Gather, neutral);
            worker.Needs.Hunger = 0.65;
            for (int tick = 1; tick <= 120; tick++)
            {
                worker.Advance(1.0 / 60);
                if (worker.Inventory.Food > 0)
                    return tick;
            }
            throw new InvalidOperationException("Gathering did not complete.");
        }
        Check(GatherTicks(true) < GatherTicks(false), "Practice did not shorten the actual work phase.");
    }

    private static void CheckMotion()
    {
        HashSet<Vector2I> blocked = [new(1, 0)];
        var motion = new HumanMotion(Vector2I.Zero, cell => InBounds(cell) && !blocked.Contains(cell));
        var search = motion.Search();
        Check(!search.Within(1).Contains(new Vector2I(1, 1)), "Search cut a blocked diagonal.");
        Check(!motion.CanContact(motion.Position, HumanMotion.Anchor(new(1, 1)), 1.5), "Contact cut a blocked diagonal.");
        Check(search.RouteTo(new(1, 1), 3).SequenceEqual(new Vector2I[] { new(0, 1), new(1, 1) }), "Wrong BFS detour.");
        Check(search.Within(2).Contains(new Vector2I(1, 1)), "An early route query corrupted the reusable frontier.");
        blocked.Clear();
        search = motion.Search();
        Check(motion.Travel(new(3, 3), 1, search), "Open diagonal had no route.");
        Near(motion.Advance(0.5), 0.4, "Adult move rate");
        Check(!motion.AtAnchor && motion.StepTarget == new Vector2I(1, 1), "Movement skipped its first waypoint.");
        motion.Cancel();
        Near(motion.Advance(2), Math.Sqrt(2) - 0.4, "Diagonal travel distance");
        Check(motion.AtAnchor && !motion.IsMoving && motion.Tile == new Vector2I(1, 1), "Cancellation did not finish just the in-flight step.");
        var cached = motion.Search();
        cached.Within(1);
        blocked.Add(new(2, 1));
        Check(motion.Travel(new(2, 2), 1, cached) && motion.StepTarget == new Vector2I(1, 2), "Stale route was not replanned.");
        blocked.Add(new(1, 2));
        Check(motion.Advance(1) == 0 && motion.AtAnchor && !motion.IsMoving, "Movement entered a newly blocked waypoint.");
    }

    private static void CheckDefense()
    {
        bool hunting = false;
        var sightings = new HumanEnvironment(InBounds)
        {
            Threats = _ => [new(1, HumanMotion.Anchor(Vector2I.Left * 3), hunting)],
        };
        var observer = new HumanAgent(sightings, Vector2I.Zero, 42, traits: HumanTrait.None, attributes: HumanAttributes.Neutral);
        observer.Advance(0.1);
        Check(!observer.HasThreat, "A passing predator interrupted a distant adult.");
        hunting = true;
        observer.Advance(0.1);
        Check(observer.HasThreat, "An active hunt was ignored.");

        var lion = new GroundAnimalBehavior(AnimalSpecies.Lion, Vector2I.Left,
            new GroundAnimalNavigation(InBounds, _ => true), new Random(4));
        var position = HumanMotion.Anchor(Vector2I.Left);
        int hits = 0;
        var world = new HumanEnvironment(InBounds)
        {
            Threats = _ => [new(12, position)],
            RepelPredator = (id, defender, damage) =>
            {
                Check(id == 12, "Wrong predator targeted.");
                lion.Life.TakeHit(damage, AnimalDeathCause.HumanDefense);
                lion.RepelFrom(defender - HumanMotion.Anchor(Vector2I.Zero));
                hits++;
                return true;
            },
        };
        var adult = new HumanAgent(world, Vector2I.Zero, 3, traits: HumanTrait.None);
        adult.Advance(0.25);
        Check(adult.Fighting is (true, 4) && hits == 0, "Fight windup or facing failed.");
        adult.Advance(0.125);
        Check(hits == 1 && lion.Life.HP.Fraction < 1 && adult.Needs.Fatigue > 0.1, "Fight impact or fatigue failed.");
        lion.Tick(0.1, [], _ => false, _ => false);
        Check(lion.Action == GroundAnimalAction.Flee && lion.StepTarget.X < -1, "Lion did not retreat.");
        RunUntil(() => Done(adult, Kind.Fight), adult);
        adult.Advance(0.1);
        Check(hits == 1 && adult.Action == Kind.Flee, "Defense repeated during recovery.");

        var other = new HumanAgent(world, Vector2I.Zero, 5, female: true, traits: HumanTrait.None);
        other.Advance(0.1);
        Check(other.Action == Kind.Fight, "Female adult did not defend.");
        position = HumanMotion.Anchor(Vector2I.Left * 3);
        other.Advance(0.4);
        Check(hits == 1 && other.Action != Kind.Fight, "Out-of-range predator was hit.");
        position = HumanMotion.Anchor(Vector2I.Left);
        foreach (double age in new[] { 0, HumanLife.ElderAge, HumanLife.AdultAge })
        {
            var vulnerable = new HumanAgent(world, Vector2I.Zero, 6, age);
            if (age == HumanLife.AdultAge)
                vulnerable.Needs.Fatigue = 0.9;
            vulnerable.Advance(0.1);
            Check(vulnerable.Action == Kind.Flee, "Vulnerable human failed to flee.");
        }
    }

    private static void CheckRoamAndEscape()
    {
        HumanSighting[] threats = [];
        var world = new HumanEnvironment(InBounds) { Threats = _ => threats };
        var first = new HumanAgent(world, Vector2I.Zero, 17);
        var sameSeed = new HumanAgent(new(InBounds), Vector2I.Zero, 17);
        first.Advance(0.1);
        sameSeed.Advance(0.1);
        Check(first.Action == Kind.Roam && first.Destination == sameSeed.Destination, "Seeded roaming was not repeatable.");
        var leisureTarget = first.Destination.Value;
        Check(world.HasRoamTarget(leisureTarget) && world.SiteOpen(leisureTarget, null),
            "Leisure travel did not reserve its destination, or blocked normal use of the tile.");
        var peer = new HumanAgent(world, Vector2I.Zero, 17);
        peer.Advance(0.1);
        Check(peer.Action == Kind.Roam && peer.Destination != leisureTarget,
            "Two roamers committed to the same destination.");
        var waypoint = first.Motion.StepTarget;
        var threat = first.Motion.Position - Vector2.Right;
        threats = [new(1, threat)];
        RunUntil(() => first.Action == Kind.Flee, first);
        Check(!world.HasRoamTarget(leisureTarget), "Interrupted travel leaked a leisure destination.");
        Check(first.Motion.Tile == waypoint, "Flee switched course before the in-flight step finished.");
        Near(first.Motion.Position.DistanceTo(HumanMotion.Anchor(waypoint)), 0.128 * first.Pace, "Flee move rate");
        Check(HumanMotion.Anchor(first.Destination.Value).DistanceTo(threat) > first.Motion.Position.DistanceTo(threat),
            "Flight did not choose a position farther from the threat.");
        threats = [];
        first.Advance(0.1);
        Check(first.Motion.HasAvoidance && !first.Motion.IsSafe(Vector2I.Zero), "Lost sight erased the predator memory.");
        for (int tick = 0; tick < 121; tick++)
            first.Advance(0.1);
        Check(!first.Motion.HasAvoidance, "Threat memory did not expire.");
    }

    private static void CheckPopulationSpace()
    {
        var world = new HumanEnvironment(InBounds);
        var start = new Vector2I(-5, 0);
        var target = start + Vector2I.Right;
        var mover = new HumanAgent(world, start, 1);
        var stationary = new HumanAgent(world, start, 2);
        Check(world.HasTraffic(start, mover) && world.HasTraffic(start, stationary),
            "Excluding an agent hid another occupant on the same tile.");
        Check(mover.Motion.Travel(target, 1, mover.Motion.Search()) && world.HasTraffic(target),
            "A planned step did not reserve its target tile.");
        mover.Motion.Cancel();
        Check(!world.HasTraffic(target), "Cancelling at the anchor did not release the target tile.");
        Check(mover.Motion.Travel(target, 1, mover.Motion.Search()), "The cancelled step could not be retried.");
        mover.Motion.Advance(0.9);
        mover.Motion.Cancel();
        Check(world.HasTraffic(target), "Cancelling in flight released the required landing tile.");
        List<HumanAgent> nearby = [];
        world.FindNearby(new Vector2(0, 0.625f), 4, nearby);
        Check(nearby.SequenceEqual(new[] { mover }), "An in-flight agent was missed across a negative bucket boundary.");
        mover.Motion.Advance(0.6);
        world.FindNearby(mover.Motion.Position, 4, nearby);
        Check(nearby.SequenceEqual(new[] { mover, stationary }) && !world.HasTraffic(start, stationary),
            "Crossing a bucket boundary changed encounter order or left stale traffic.");

        var elder = new HumanAgent(world, target, 3, HumanLife.MaximumAge - 0.05);
        var next = target + Vector2I.Right;
        Check(elder.Motion.Travel(next, 1, elder.Motion.Search()), "The elder could not plan its step.");
        elder.Advance(0.1);
        world.FindNearby(mover.Motion.Position, 4, nearby);
        Check(!world.HasTraffic(next) && !world.HasTraffic(target, mover) && world.HasTraffic(target, elder)
            && !nearby.Contains(elder),
            "Death did not clear the agent's own occupancy and social entry.");
    }

    private static void CheckForagingAndClaims()
    {
        var site = new Vector2I(2, 0);
        var patch = new Patch(InBounds);
        patch.Sites.Add((Resource.Food, site), "food_forage_berries");
        var one = new HumanAgent(patch.World, Vector2I.Zero, 11);
        var two = new HumanAgent(patch.World, new(0, 1), 12);
        one.Needs.Hunger = two.Needs.Hunger = 0.82;
        one.Advance(0.1);
        two.Advance(0.1);
        Check(one.Action == Kind.Gather && two.Action != Kind.Gather, "Two agents claimed one food patch.");
        RunUntil(() => Done(one, Kind.Eat), one, two);
        Check(patch.Takes == 1 && one.Inventory.Food == 0 && one.Needs.Hunger < 0.45, "Eating did not consume one meal and relieve hunger.");
        Check(patch.World.SiteOpen(site, two) && !one.Memory.Remembers(Resource.Food, site), "Depleted food stayed claimed or remembered.");
    }

    private static void CheckResourceResume()
    {
        var site = new Vector2I(3, 0);
        var patch = new Patch(cell => cell.Y == 0 && cell.X is >= -12 and <= 5);
        patch.Sites.Add((Resource.Food, site), "food_forage_roots");
        var human = new HumanAgent(patch.World, Vector2I.Zero, 19);
        human.Needs.Hunger = 0.7;
        human.Advance(0.1);
        Check(human.Action == Kind.Gather, "Expected the reachable food goal.");
        patch.Threats = [new(1, HumanMotion.Anchor(site))];
        RunUntil(() => human.Action == Kind.Flee, human);
        Check(human.Skills[HumanSkill.Gathering] == 0, "Interrupted work awarded practice.");
        Check(patch.World.SiteOpen(site, null)
            && human.Memory.Outcomes.Any(outcome => outcome.Action == Kind.Gather && outcome.Status == Status.Cancelled),
            "Predator interruption did not release the work site.");
        patch.Threats = [];
        RunUntil(() => human.Action == Kind.Gather && human.Destination == site, human);
        RunUntil(() => Done(human, Kind.Gather), human);
        Check(patch.Takes == 1, "Resuming a gather goal committed more than once.");
        Check(human.Skills[HumanSkill.Gathering] > 0, "Completed work awarded no practice.");
    }

    private static void CheckRememberedForage()
    {
        var food = new Vector2I(21, 0);
        var patch = new Patch(cell => cell.Y == 0 && cell.X is >= 0 and <= 22);
        patch.Sites.Add((Resource.Food, food), "food_forage_berries");
        var human = new HumanAgent(patch.World, Vector2I.Zero, 1);
        human.Needs.Hunger = 0.8;
        human.Memory.Observe(Resource.Food, food, true);
        human.Advance(0.1);
        Check(human.Action == Kind.Gather && human.Destination == food,
            "A previously observed food site was not reachable beyond the local search limit.");
        RunUntil(() => Done(human, Kind.Gather), human);
        Check(patch.Takes == 1, "The longer memory route did not reach and collect the food.");
    }

    private static void CheckCraftAndChop()
    {
        var tree = new Vector2I(1, 0);
        var patch = new Patch(cell => InBounds(cell) && cell != tree);
        patch.Sites.Add((Resource.Tree, tree), "log");
        var human = new HumanAgent(patch.World, Vector2I.Zero, 5);
        human.Inventory.Wood = 2;
        human.Inventory.Stone = 3;
        RunUntil(() => Done(human, Kind.CraftAxe), human);
        Check(human.Inventory.HasAxe && human.Inventory.Wood == 0 && human.Inventory.Stone == 0, "Crafting did not pay the axe recipe.");
        RunUntil(() => Done(human, Kind.Chop), human);
        Check(human.Inventory.Wood == 4 && patch.Takes == 1 && human.Motion.Tile != tree,
            "Chopping did not work from a cardinal neighbor or yield four wood.");
    }

    private static void CheckHunting()
    {
        var prey = new HumanPrey(1, HumanMotion.Anchor(new(3, 0)), 8);
        int captures = 0;
        int strikes = 0;
        var world = new HumanEnvironment(InBounds)
        {
            Prey = _ => captures == 0 ? [prey] : [],
            ResolvePrey = _ => captures == 0 ? prey : null,
            StrikePrey = (_, _, _) => ++strikes == 1 ? HuntResult.Wounded
                : ++captures == 1 ? HuntResult.Captured : HuntResult.Miss,
        };
        var hunter = new HumanAgent(world, Vector2I.Zero, 10);
        hunter.Needs.Hunger = 0.75;
        RunUntil(() => strikes == 1, hunter);
        Check(hunter.Inventory.Food == 0 && !world.PreyOpen(1), "Wounding prey yielded food or lost the claim.");
        RunUntil(() => Done(hunter, Kind.Hunt), hunter);
        var result = hunter.Memory.Outcomes.Last(outcome => outcome.Action == Kind.Hunt);
        Near(result.AttemptFatigue, 0.13 / hunter.Stamina, "Hunt contact fatigue");
        Check(result.Distance > 0 && captures == 1 && hunter.Inventory.Food == 8 && world.PreyOpen(1),
            "A successful livestock pursuit did not move, award its full yield, and release its prey claim.");
        var village = new HumanVillage(Vector2I.Zero);
        Check(village.Shared.StoreFood(60)
            && village.Transfer(hunter.Inventory, HumanTransfer.DepositFood, 1) == -4
            && village.Shared.Food == 64 && hunter.Inventory.Food == 4,
            "Depositing livestock food did not respect free stockpile capacity.");
        Check(village.Transfer(hunter.Inventory, HumanTransfer.WithdrawFood, 1) == 1
            && village.Transfer(hunter.Inventory, HumanTransfer.DepositFood, 1) == -1
            && village.Shared.Food == 64 && hunter.Inventory.Food == 4,
            "A withdrawal and deposit did not conserve food units.");

        captures = 0;
        var other = new HumanAgent(world, new(4, 0), 35);
        other.Needs.Hunger = 0.75;
        other.Advance(0.1);
        Check(other.Action == Kind.Hunt, "Expected contact attempt.");
        prey = prey with { Position = HumanMotion.Anchor(new(-4, 0)) };
        RunUntil(() => other.Memory.Outcomes.Any(outcome => outcome.Action == Kind.Hunt), other);
        Check(captures == 0 && world.PreyOpen(1), "A lost target was captured or stayed reserved.");
    }

    private static void CheckLivestockRaising()
    {
        var center = new Vector2I(5, 0);
        var bounds = new Rect2I(center - Vector2I.One, new Vector2I(3, 3));
        var ledger = new PopulationLedger();
        bool grazing = true;
        var animals = new GroundAnimalPopulation("pasture-check", (_, _) => grazing, (_, _) => grazing, ledger);
        var chicken = EntityProfiles.Get(AnimalSpecies.Chicken);
        var habitat = new GroundAnimalPopulation.HabitatMap(new(InBounds, InBounds), [new(2, 0)]);
        animals.SeedProfile(chicken, habitat, habitat, staggerAges: true);
        var founders = animals.Members.ToArray();
        var world = new HumanEnvironment(InBounds)
        {
            PastureSiteOpen = tile => bounds.HasPoint(tile) && !animals.IsOccupied(tile),
            Prey = _ => founders.Where(member => member.Agent.Pasture == null).Select(Sighting),
            ResolvePrey = id => Array.Find(founders, member => member.Id == id && member.Agent.Pasture == null) is { } prey
                ? Sighting(prey) : null,
            AdoptPrey = (id, pasture) => animals.TryAdopt(founders.Single(member => member.Id == id), pasture),
        };
        var village = new HumanVillage(Vector2I.Zero);
        village.Homes.Add(new(Vector2I.Left) { Tier = 1 });
        var farmer = new HumanAgent(world, center, 18) { Village = village };

        StepHumans(() => founders.All(member => member.Agent.Pasture != null));
        var pasture = village.Pasture;
        Check(pasture is { Center: var tile } && tile == center && world.IsAgriculturalSite(center + Vector2I.One)
            && Done(farmer, Kind.BuildPasture) && Done(farmer, Kind.TameLivestock)
            && founders.All(member => world.PreyOpen((int)member.Id))
            && ledger.Events.Count == 2 && pasture.Harvest(farmer.Inventory) == 0,
            "Founders were not tamed into a reserved pasture, or the breeding pair could be harvested.");

        bool sawEgg = false;
        for (int tick = 0; tick < 3_000 && !pasture.CanHarvest(farmer.Inventory); tick++)
        {
            animals.Advance(0.1);
            sawEgg |= animals.Eggs.Any(egg => egg.Pasture == pasture && bounds.HasPoint(egg.Tile));
        }
        Check(sawEgg && pasture.CanHarvest(farmer.Inventory) && animals.Members.Count == 3
            && animals.Members.All(member => member.Agent.Pasture == pasture && bounds.HasPoint(member.Agent.Tile)),
            "Managed chickens did not lay eggs, hatch and raise a mature offspring inside the pasture.");

        var full = new HumanInventory(foodCapacity: 3);
        Check(pasture.Harvest(full) == 0, "Harvest consumed an animal without enough inventory space.");
        StepHumans(() => Done(farmer, Kind.HarvestLivestock));
        animals.Advance(0.1);
        Check(farmer.Inventory.Food == 4 && animals.Members.Count == 2
            && founders.All(member => member.Agent.Life.DeathCause == null)
            && ledger.Events.Count(entry => entry.Detail == "LivestockHarvest") == 1
            && pasture.Harvest(farmer.Inventory) == 0,
            "Harvest did not supply food exactly once, preserve the breeders, and retire the animal.");

        grazing = false;
        for (int tick = 0; tick < 1_000 && !pasture.NeedsFeed; tick++)
            animals.Advance(0.1);
        StepHumans(() => Done(farmer, Kind.FeedLivestock));
        Check(!pasture.NeedsFeed && farmer.Inventory.Food == 3,
            "Tending did not feed hungry livestock using one food unit.");

        static HumanPrey Sighting(AnimalMember<GroundAnimalBehavior> member) =>
            new((int)member.Id, HumanMotion.Anchor(member.Agent.Tile), 4, AnimalSpecies.Chicken, member.IsFemale);

        void StepHumans(Func<bool> complete)
        {
            for (int tick = 0; tick < 600 && !complete(); tick++)
            {
                farmer.Needs.Hunger = 0.1;
                world.Advance(0.1);
            }
            Check(complete(), $"Livestock action did not complete. Last action: {farmer.Action}.");
        }
    }

    private static void CheckSocial()
    {
        var world = new HumanEnvironment(InBounds);
        var adult = new HumanAgent(world, new(3, 0), 5);
        var child = new HumanAgent(world, Vector2I.Zero, 5, 1) { Guardian = adult };
        child.Advance(0.1);
        Check(child.Action == Kind.FollowGuardian, "A child did not prefer following its guardian.");
        Near(child.Motion.Position.DistanceTo(HumanMotion.Anchor(Vector2I.Zero)), 0.8 * child.Pace * 0.1, "Child move rate");

        var donor = new HumanAgent(world, new(2, 4), 7);
        var dependent = new HumanAgent(world, new(3, 4), 6, 1) { Guardian = donor };
        donor.Needs.Hunger = 0.1;
        donor.Inventory.StoreFood(1);
        dependent.Needs.Hunger = 0.82;
        donor.Advance(0.1);
        Check(dependent.Action == Kind.ReceiveFood && dependent.Inventory.Food == 0, "Handoff did not wait for contact time.");
        RunUntil(() => Done(donor, Kind.OfferFood), donor, dependent);
        Check(donor.Inventory.Food == 0 && Done(dependent, Kind.ReceiveFood) && dependent.AffinityWith(donor) >= 0.2,
            "Guardian did not share their last meal with an unfed dependent.");

        var friends = new HumanEnvironment(cell => cell == Vector2I.Zero);
        var left = new HumanAgent(friends, Vector2I.Zero, 2, 1);
        var right = new HumanAgent(friends, Vector2I.Zero, 4, 1);
        RunUntil(() => left.GreetingsWith(right) == 2, left, right);
        Near(right.AffinityWith(left), 2 * right.Attributes.GreetingGain, "Reciprocal childhood affinity");
    }

    private static void CheckVillage()
    {
        var world = new HumanEnvironment(InBounds);
        var group = new HumanVillage(Vector2I.Right) { Specialization = true };
        var human = new HumanAgent(world, Vector2I.Zero, 2) { Village = group };
        Check(!group.PlanShelter(Vector2I.Zero, 1), "Housing was available without a town hall.");
        Check(group.Shared.StoreFood(15) && !group.PlanTownHall(Vector2I.Left),
            "The first town hall was available below 16 food.");
        group.Shared.StoreFood(1);
        Check(group.PlanTownHall(Vector2I.Left), "The first town hall wasn't available.");
        Check(group.Stockpile == group.FoundingSite && world.Layout.Roads.Count == 0,
            "A planned hall moved the temporary stockpile or laid paths too early.");
        Check(group.Shortfall == new Vector2I(8, 4), "The first hall had the wrong total cost.");
        FundProject(group);
        RunUntil(() => group.Pending.Stages == 1, human);
        Check(!group.PlanShelter(Vector2I.Zero, 1), "An unfinished town hall unlocked housing.");
        RunUntil(() => group.TownHall.Complete, human);
        Check(group.Shared.Wood == 0 && group.Shared.Stone == 0 && group.Shared.Food == 16,
            "Building the first hall did not pay its materials or preserve food.");
        Check(group.Stockpile == group.TownHall.Access && world.Layout.IsRoad(group.TownHall.Access)
            && !world.Layout.IsRoad(group.FoundingSite), "The completed hall did not replace the stockpile as the village hub.");
        Check(group.PlanShelter(Vector2I.Zero, 1), "The finished town hall did not unlock housing.");
        Check(group.Shortfall == new Vector2I(4, 2), "The first house had the wrong total cost.");
        FundProject(group);
        RunUntil(() => group.Beds == 3, human);
        Check(group.Shared.Wood == 0 && group.Shared.Stone == 0 && group.Homes[0].Tier == 1,
            "Housing did not pay for both build stages.");
        while (group.Shared.TakeMeal()) { }
        group.UpdatePriority([human], 0);
        Check(group.Leader == human && group.Priority == HumanPriority.FoodSecurity
            && group.WorkPreference(HumanWork.Food) > 1, "Village did not elect its eligible adult or prioritize food.");

        for (int tier = 2; tier <= 3; tier++)
        {
            int houses = tier == 2 ? 4 : 8;
            int food = tier == 2 ? 32 : 64;
            var hallCost = tier == 2 ? new Vector2I(16, 8) : new Vector2I(32, 16);
            var houseCost = tier == 2 ? new Vector2I(8, 4) : new Vector2I(16, 8);
            group.Shared.StoreFood(food - group.Shared.Food);
            Check(!group.PlanUpgrade(), "A hall upgrade ignored its completed house requirement.");
            while (group.Homes.Count < houses)
            {
                Check(group.PlanShelter(new(0, group.Homes.Count), 1),
                    "Housing prerequisites stalled because the village already had spare beds.");
                FinishProject(group);
                if (tier == 3)
                {
                    Check(group.PlanUpgrade() && group.Pending.Building == group.Homes[^1],
                        "A newly built house did not upgrade before the hall.");
                    FinishProject(group);
                }
            }
            group.Shared.TakeMeal();
            Check(!group.PlanUpgrade(), "A hall upgrade ignored its food threshold.");
            group.Shared.StoreFood(1);
            Check(group.PlanUpgrade() && group.Pending.Building == group.TownHall && group.Pending.Tier == tier,
                "A hall upgrade did not unlock after meeting its requirements.");
            Check(group.Shortfall == hallCost && !group.BuildStage(group.Pending), "A hall upgrade had the wrong cost.");
            FundProject(group);
            Check(group.BuildStage(group.Pending) && group.TownHall.Tier == tier - 1,
                "An unfinished hall upgrade changed a completed tier.");
            Check(group.BuildStage(group.Pending) && group.TownHall.Tier == tier && group.Shared.Food == food,
                "The town hall upgrade did not finish or spent food.");
            foreach (var home in group.Homes)
            {
                Check(group.PlanUpgrade() && group.Pending.Building == home && group.Pending.Tier == tier
                    && group.Shortfall == houseCost, "The new hall tier did not unlock the expected house upgrade.");
                int previousBeds = group.Beds;
                FundProject(group);
                Check(group.BuildStage(group.Pending) && group.Beds == previousBeds,
                    "The house lost beds during its upgrade.");
                Check(group.BuildStage(group.Pending) && home.Tier == tier && group.Beds > previousBeds,
                    "The house upgrade didn't add beds in place.");
            }
        }
        Check(!group.PlanUpgrade() && group.Shared.Wood == 0 && group.Shared.Stone == 0,
            "A max-tier village offered another upgrade or failed to charge for construction.");

        while (group.Shared.TakeMeal()) { }
        group.Shared.StoreFood(1);
        human.Needs.Hunger = 0.9;
        RunUntil(() => Done(human, Kind.StockpileWithdraw), human);
        Check(group.Shared.Food == 0 && human.Inventory.Food == 1 && human.Motion.Tile == group.TownHall.Access,
            "The villager did not withdraw a meal from the hall.");
        RunUntil(() => Done(human, Kind.Eat), human);
        world.Advance(0.1);
        Check(human.Home == group.Homes[0], "The villager was not assigned a home.");
        group.Shared.StoreFood(2);
        human.Inventory.StoreFood(4);
        human.Needs.Hunger = 0.2;
        human.Needs.Fatigue = 0.7;
        RunUntil(() => human.IsIndoors, human);
        Check(human.Action == Kind.ShelterRest && human.Motion.Tile == human.Home.Access
            && !world.HasTraffic(human.Home.Access) && human.Needs.Fatigue > 0.09,
            "The villager did not enter their home and rest gradually.");
        RunUntil(() => Done(human, Kind.ShelterRest), human);
        Check(human.Needs.Fatigue < 0.1 && !human.IsIndoors && world.HasTraffic(human.Home.Access)
            && human.Home.Stored.Food == 2 && group.Shared.Food == 2,
            "Rest did not restore energy, store surplus separately, or return the villager to the world.");
        while (human.Inventory.TakeMeal()) { }
        human.Needs.Hunger = 0.85;
        RunUntil(() => Done(human, Kind.HomeWithdraw), human);
        Check(human.Inventory.Food == 1 && human.Home.Stored.Food == 1 && group.Shared.Food == 2,
            "A resident did not retrieve food from their home without withdrawing from the hall.");

        static void FundProject(HumanVillage village)
        {
            var shortage = village.Shortfall;
            village.Shared.Wood += shortage.X;
            village.Shared.Stone += shortage.Y;
        }

        static void FinishProject(HumanVillage village)
        {
            FundProject(village);
            Check(village.BuildStage(village.Pending) && village.BuildStage(village.Pending),
                "Could not finish a funded prerequisite house.");
        }
    }

    private static void CheckFamily()
    {
        bool sitesOpen = false;
        var world = new HumanEnvironment(cell => sitesOpen ? InBounds(cell) : cell == Vector2I.Zero, 42);
        var village = new HumanVillage(Vector2I.Right);
        var mother = new HumanAgent(world, Vector2I.Zero, 1, HumanLife.AdultAge - 3.5, female: true) { Village = village };
        var father = new HumanAgent(world, Vector2I.Zero, 2, HumanLife.AdultAge - 3.5) { Village = village };
        CompleteFirstHall(village, Vector2I.Left);
        village.Shared.Wood = 4;
        village.Shared.Stone = 2;
        Check(village.PlanShelter(Vector2I.Zero, 2), "Test family had no home site.");
        Check(village.BuildStage(village.Pending) && village.BuildStage(village.Pending), "Test home did not finish.");
        for (int tick = 0; tick < 50; tick++)
            world.Advance(0.1);
        Check(mother.GreetingsWith(father) == 2 && world.Humans.Count == 2,
            "Bonding failed or a birth occurred without three open sites.");
        sitesOpen = true;
        for (int tick = 0; tick < 20 && world.Humans.Count == 2; tick++)
            world.Advance(0.1);
        var children = world.Humans.Skip(2).ToArray();
        Check(children.Length is >= 1 and <= 3 && children.All(child => child.Life.Age == 0
            && child.Village == village && child.Parents.SequenceEqual(new[] { mother, father })
            && child.FindGuardian() != null), "Family birth did not produce eligible newborns with parents and guardians.");
        Check(children.Select(child => child.Motion.Tile).Distinct().Count() == children.Length
            && children.All(child => child.Motion.Tile != mother.Motion.Tile && child.Motion.Tile != father.Motion.Tile),
            "Newborns overlapped other agents.");
        for (int tick = 0; tick < 150; tick++)
            world.Advance(0.1);
        Check(world.Humans.Count == children.Length + 2, "Birth cooldown allowed immediate repeat births.");
    }

    private static void CheckFamilyDiagnostics()
    {
        var empty = new HumanEnvironment(_ => true);
        var census = new PopulationDiagnostics(empty);
        empty.RecordFamilyCheck = census.Observe;
        empty.Advance(0.1);
        _ = new HumanAgent(empty, Vector2I.Zero, 77);
        empty.Advance(3.1);
        Check(census.Checks is [{ VillageX: null, Living: 0 }, { VillageX: null, Living: 1, Members: 0 }],
            "Missing empty or unsettled family check.");

        foreach (int adults in new[] { 2, 4 })
        {
            var observed = Run(adults, true);
            var control = Run(adults, false);
            Check(observed.Events.SequenceEqual(control.Events) && observed.Profiles.SequenceEqual(control.Profiles),
                "Exhaustive family diagnostics changed the litter or the draw sequence.");
        }

        static (PopulationLedger.Event[] Events, PopulationDiagnostics.Profile[] Profiles) Run(int count, bool observe)
        {
            bool open = false;
            var world = new HumanEnvironment(cell => open || cell == Vector2I.Zero, 42) { Ledger = new() };
            var village = new HumanVillage(Vector2I.Right);
            village.Homes.Add(new(Vector2I.Zero) { Tier = 1 });
            village.Homes.Add(new(Vector2I.Left) { Tier = 2 });
            var adults = Enumerable.Range(0, count).Select(i => new HumanAgent(world, Vector2I.Zero, 123 + i,
                HumanLife.AdultAge - 3.9, female: i % 2 == 0) { Village = village }).ToArray();
            var trace = new PopulationDiagnostics(world);
            if (observe)
                world.RecordFamilyCheck = trace.Observe;
            trace.CaptureEntries();

            // Two greetings before adulthood, then a check with no open birth tiles.
            for (int tick = 0; tick < 70; tick++)
                world.Advance(0.1);
            int pairs = count / 2 * (count / 2);
            Check(world.Humans.Count == count && double.IsNegativeInfinity(village.LastBirth)
                && village.Homes.All(h => h.Family == null) && adults.All(h => double.IsNegativeInfinity(h.LastBirth)),
                "Rejected pairs changed family reservations or cooldowns.");
            if (observe)
                Check(trace.Checks[^1].Home == pairs && trace.Checks[^1].FeasiblePairs == 0,
                    "Blocked tiles were not distinguished from missing homes.");

            open = true;
            for (int tick = 0; tick < 35 && world.Humans.Count == count; tick++)
                world.Advance(0.1);
            trace.CaptureEntries();
            Check(world.Humans.Count > count && world.Humans.Skip(count).All(h => h.Parents.SequenceEqual(adults.Take(2)))
                && adults.Skip(2).All(h => double.IsNegativeInfinity(h.LastBirth)), "Wrong first feasible pair.");
            if (observe)
            {
                trace.VerifyLitters();
                var check = trace.Checks[^1];
                Check(check.Members == count && check.Beds == 7 && check.ReadyFemales == count / 2
                    && check.ReadyMales == count / 2 && check.AdultPairs == pairs && check.Housing == pairs
                    && check.VillageCooldown == pairs && check.Needs == pairs && check.ParentCooldown == pairs
                    && check.Ancestry == pairs && check.Bond == pairs && check.Proximity == pairs
                    && check.Dependents == pairs && check.Home == pairs && check.FeasiblePairs == pairs
                    && check.LitterSize == world.Humans.Count - count, "Repeated homes inflated pair counts.");
            }
            world.Advance(3.1);
            if (observe)
                Check(trace.Checks[^1] is { Housing: > 0, VillageCooldown: 0, FeasiblePairs: 0 },
                    "Village cooldown did not block a second litter.");
            return (world.Ledger.Events.ToArray(), trace.Profiles());
        }
    }

    private static void CheckFarming()
    {
        var field = new Vector2I(3, 0);
        HumanSighting[] threats = [];
        var world = new HumanEnvironment(InBounds)
        {
            FarmSiteOpen = tile => tile == field,
            Threats = _ => threats,
        };
        var village = new HumanVillage(Vector2I.Zero);
        var farmer = new HumanAgent(world, field, 123) { Village = village };
        StepUntil(() => farmer.Action == Kind.Till && farmer.IsWorking);
        Check(!world.SiteOpen(field, null), "Tilling did not reserve the plot.");
        threats = [new(1, farmer.Motion.Position)];
        world.Advance(0.1);
        Check(world.SiteOpen(field, null) && !world.IsFarmSite(field), "Fleeing left a claim or an unfinished plot.");
        threats = [];

        // Keep the fixture focused on village work rather than running out of wild food.
        StepUntil(() => world.Farms.Plots.TryGetValue(field, out var plot) && plot.Stage == FarmStage.Growing);
        var wheat = world.Farms.Plots[field];
        double originalDeadline = wheat.ReadyAt;
        StepUntil(() => Done(farmer, Kind.Water));
        Near(wheat.ReadyAt, originalDeadline - HumanFarms.WaterBonusSeconds, "Watering time bonus");
        Check(!world.Farms.Tend(field, village, Kind.Water), "Watering stacked.");
        StepUntil(() => Done(farmer, Kind.Weed));
        Check(wheat.Weeded && !world.Farms.Tend(field, village, Kind.Weed), "Weeding stacked.");
        while (world.Time + 0.11 < wheat.ReadyAt)
            world.Advance(0.1);
        Check(wheat.Stage == FarmStage.Growing && farmer.Inventory.Food == 0, "Wheat was harvestable before maturity.");

        StepUntil(() => Done(farmer, Kind.Harvest));
        Check(wheat.Stage == FarmStage.Tilled && farmer.Inventory.Food == 3, "Harvest did not produce three portions and free the plot for replanting.");
        StepUntil(() => village.Shared.Food == 2);
        StepUntil(() => wheat.Stage == FarmStage.Growing);
        Check(!wheat.Watered && !wheat.Weeded, "Care carried over to a new crop.");
        Check(village.FarmPlotCount == 1, "Replanting created a second plot.");

        // Leave the second crop alone, including past the original pre-watering deadline.
        world.Farms.Advance(wheat.ReadyAt - 0.1);
        Check(wheat.Stage == FarmStage.Growing, "An obsolete deadline ripened the next planting.");
        world.Farms.Advance(wheat.ReadyAt);
        Check(world.Farms.Harvest(field, village, farmer.Inventory) == 2,
            "Untended wheat must still produce two portions.");

        void StepUntil(Func<bool> condition)
        {
            for (int tick = 0; tick < 600 && !condition(); tick++)
            {
                farmer.Needs.Hunger = 0.1;
                world.Advance(0.1);
            }
            Check(condition(), $"Farm action did not complete. Last action: {farmer.Action}.");
        }
    }

    private static void CheckSiteClearing()
    {
        var site = Vector2I.Right;
        var patch = new Patch(InBounds);
        patch.Sites.Add((Resource.Wood, site), "log");
        var group = new HumanVillage(Vector2I.Zero);
        CompleteFirstHall(group, Vector2I.Left);
        group.Shared.Wood = 2;
        group.Shared.Stone = 1;
        Check(group.PlanShelter(site, 1), "Expected a housing site that needs clearing.");
        group.Clearing.Add(site, (Resource.Wood, 2));
        var builder = new HumanAgent(patch.World, Vector2I.Zero, 2) { Village = group };
        RunUntil(() => Done(builder, Kind.GatherWood), builder);
        Check(group.Clearing.Count == 0 && group.Pending.Stages == 0, "The builder did not clear the approach before construction.");
        RunUntil(() => Done(builder, Kind.BuildStructure), builder);
        Check(group.Pending.Stages == 1 && group.Shared.Wood == 0 && group.Shortfall.X == 2,
            "Construction did not distinguish first-stage affordability from the total material shortfall.");
    }

    private static void CheckVillageLayout()
    {
        var openLot = new Vector2I(0, -3);
        var tree = new Vector2I(1, -2);
        bool available = true;
        bool treeStanding = true;
        var layoutWorld = new HumanEnvironment(cell => InBounds(cell) && (cell != tree || !treeStanding))
        {
            BuildingSiteOpen = cell => cell == openLot && available,
            HasResource = (kind, cell) => kind == Resource.Tree && cell == tree && treeStanding,
            TakeResource = (kind, cell) =>
            {
                if (kind != Resource.Tree || cell != tree || !treeStanding)
                    return null;
                treeStanding = false;
                return "wood";
            },
        };
        var village = new HumanVillage(Vector2I.Zero);
        var layout = layoutWorld.Layout;
        CompleteFirstHall(village, Vector2I.Down);
        layout.EnsureHub(layoutWorld, village);
        var routes = layout.FindRoutes(layoutWorld, village);
        Check(layout.FindLot(layoutWorld, village, routes, house: true) is { ClearTree: false, Access: var chosen }
            && chosen == openLot, "The layout cut a tree instead of using a nearby open lot.");
        layout.Connect(village, routes, openLot);
        Check(!layout.IsRoad(tree) && layout.IsDecorativeTree(layoutWorld, tree),
            "The path did not route around and preserve the roadside tree.");
        available = false;
        routes = layout.FindRoutes(layoutWorld, village);
        Check(layout.FindLot(layoutWorld, village, routes, house: true) is { ClearTree: true, Access: var blocked }
            && blocked == tree, "A tree was not marked for clearing when no nearby open lot remained.");
        var builder = new HumanAgent(layoutWorld, Vector2I.Zero, 11) { Village = village };
        builder.Inventory.Wood = 2;
        builder.Inventory.Stone = 3;
        Check(builder.Inventory.Craft(), "The builder did not have an axe for clearing.");
        village.Clearing.Add(tree, (Resource.Tree, 2));
        RunUntil(() => Done(builder, Kind.Chop), builder);
        Check(!treeStanding && layoutWorld.Walkable(tree) && village.Clearing.Count == 0,
            "Clearing the selected tree did not open the site for construction.");

        var first = new Vector2I(3, 0);
        var extension = new Vector2I(4, 0);
        var separate = new Vector2I(3, 2);
        var farmingWorld = new HumanEnvironment(InBounds)
        {
            FarmSiteOpen = tile => tile == first || tile == extension || tile == separate,
        };
        var farmVillage = new HumanVillage(Vector2I.Zero);
        var farmer = new HumanAgent(farmingWorld, first, 123) { Village = farmVillage };
        for (int tick = 0; tick < 900 && farmVillage.FarmPlotCount < 3; tick++)
        {
            farmer.Needs.Hunger = 0.1;
            farmingWorld.Advance(0.1);
            Check(!farmingWorld.IsFarmSite(separate) || farmingWorld.IsFarmSite(extension),
                "A separate field was started before using the available adjacent plot.");
        }
        var farms = farmingWorld.Farms;
        Check(farmVillage.FarmPlotCount == 3 && farms.SharedEdges(first, farms.Plots[first].Field) == 2
            && farms.SharedEdges(separate, farms.Plots[separate].Field) == 0,
            "The farm did not expand and then start a separate field.");
        Check(farmingWorld.Layout.Roads.Count == 0, "Farms laid paths to a temporary stockpile.");
        CompleteFirstHall(farmVillage, new(1, 0));
        farmingWorld.Layout.EnsureHub(farmingWorld, farmVillage);
        Check(!farmingWorld.Layout.IsRoad(farmVillage.FoundingSite),
            "The new hall routed paths back to the temporary stockpile.");
        foreach (var tile in new[] { first, separate })
            Check(VillageLayout.Sides.Any(side => farmingWorld.Layout.IsRoad(tile + side))
                && !farmingWorld.Layout.IsRoad(tile), "A field lacked path access or overlapped a path.");
        Check(farms.Fields.Count == 2 && farms.Plots.Values.Count(plot => plot.Gate != 0) == 2,
            "The paths did not give each field exactly one entrance.");
        foreach (var road in farmingWorld.Layout.Roads.Keys)
            for (int side = 0; side < VillageLayout.Sides.Length; side++)
            {
                if (!farms.Plots.TryGetValue(road + VillageLayout.Sides[side], out var plot))
                    continue;
                int back = (side + 2) % VillageLayout.Sides.Length;
                Check(((farmingWorld.Layout.PathMask(road) >> side) & 1) == ((plot.Gate >> back) & 1),
                    "A road opened onto a field outside its designated entrance.");
            }
    }

    private static void CheckCompactFields()
    {
        var strip = new Vector2I(3, 0);
        var cliff = new Vector2I(5, -1);
        HashSet<Vector2I> fertile = [strip, cliff, new(5, 0), new(6, 0), new(7, 0), new(8, 0), new(5, 1), new(6, 1)];
        var world = new HumanEnvironment(InBounds)
        {
            FarmSiteOpen = fertile.Contains,
            FarmElevation = tile => tile == cliff ? 1 : 0,
        };
        var village = new HumanVillage(Vector2I.Zero);
        var farmer = new HumanAgent(world, strip, 123) { Village = village };
        for (int tick = 0; tick < 900 && village.FarmPlotCount < 4; tick++)
        {
            farmer.Needs.Hunger = 0.1;
            world.Advance(0.1);
        }
        Check(village.FarmPlotCount == 4 && world.Farms.Fields.Count == 1
            && world.Farms.Fields[0].Bounds == new Rect2I(5, 0, 2, 2),
            "Farmers did not prefer the open square or fill it before extending a long strip.");
        Check(!world.TryTill(cliff, village, farmer), "A field expanded across a terrace edge.");
        Check(world.TryTill(new(7, 0), village, farmer) && world.TryTill(new(8, 0), village, farmer),
            "A field could not use nearby space within its bounds.");
        fertile.Add(new(9, 0));
        Check(!world.TryTill(new(9, 0), village, farmer), "A field grew beyond its four-tile limit.");
    }

    private static void CompleteFirstHall(HumanVillage village, Vector2I site)
    {
        village.Shared.StoreFood(16);
        village.Shared.Wood = 8;
        village.Shared.Stone = 4;
        Check(village.PlanTownHall(site) && village.BuildStage(village.Pending) && village.BuildStage(village.Pending),
            "Could not set up a finished town hall.");
    }

    private static void CheckGroupFormation()
    {
        bool open = false;
        var site = Vector2I.Right;
        var world = new HumanEnvironment(cell => open ? InBounds(cell) : cell == Vector2I.Zero)
        {
            StockpileSiteOpen = cell => cell == site,
        };
        var first = new HumanAgent(world, Vector2I.Zero, 8, HumanLife.AdultAge - 3.5, female: true);
        var second = new HumanAgent(world, Vector2I.Zero, 9, HumanLife.AdultAge - 3.5);
        for (int tick = 0; tick < 45; tick++)
            world.Advance(0.1);
        Check(first.Village == null && first.ChildhoodFriend(second), "Childhood bond or closed village constraint was lost.");
        open = true;
        for (int tick = 0; tick < 20 && first.Village == null; tick++)
            world.Advance(0.1);
        Check(first.Village == second.Village && first.Village is { IndependentFamily: true }
            && first.Village.Stockpile == site && !first.Life.SeekingFamily && !second.Life.SeekingFamily,
            "Mature childhood friends did not start a family at the valid shared site.");
    }

    private static void CheckLifeAndNeeds()
    {
        var needs = new HumanNeeds { Hunger = 0.95, Fatigue = 0.1 };
        needs.Advance(10, 2, 1, HumanStage.Adult);
        Near(needs.Health, 0.92, "Deprivation damage");
        Near(needs.Fatigue, 0.15, "Distance-based fatigue");
        needs.Hunger = 0;
        needs.Advance(10, 0, 1, HumanStage.Child);
        Near(needs.Hunger, 0.0803, "Child hunger rate");
        Near(needs.Health, 0.94, "Health recovery");
        var world = new HumanEnvironment(_ => false);
        var mature = new HumanAgent(world, Vector2I.Zero, 2, HumanLife.AdultAge - 0.05);
        mature.Advance(0.1);
        Check(mature.Life.Stage == HumanStage.Adult && mature.Life.SeekingFamily, "Child did not mature.");
        var elder = new HumanAgent(world, Vector2I.Zero, 2, HumanLife.MaximumAge - 0.05);
        Near(elder.Life.Pace, 0.75, "Elder pace");
        elder.Advance(0.1);
        Check(elder.Death == HumanDeath.OldAge, "Elder did not age out.");
        mature.Needs.Hunger = 1;
        int starvationTicks = (int)Math.Ceiling(mature.Needs.HP.Maximum / (0.8 * 0.1)) + 1;
        RunUntil(() => mature.Death != HumanDeath.None, mature, ticks: starvationTicks);
        Check(mature.Death == HumanDeath.Deprivation, "Starvation did not kill the agent.");
    }

    private static void CheckGeneratedTerrain()
    {
        var terrain = new TerrainKernel("kinfield", new(64, 48));
        bool Walkable(Vector2I cell) => (RegionType)terrain.RegionTypeAt(cell)
            is RegionType.Forest or RegionType.Savanna or RegionType.Tundra or RegionType.BirchWoods or RegionType.Beach;
        var start = Enumerable.Range(0, terrain.Grid.CellCount).Select(terrain.Grid.CellAt)
            .First(cell => Walkable(cell) && Walkable(cell + Vector2I.Right));
        var human = new HumanAgent(new(Walkable), start, 22);
        bool moved = false;
        for (int tick = 0; tick < 500; tick++)
        {
            human.Advance(0.1);
            var from = human.Motion.Tile;
            var to = human.Motion.StepTarget;
            moved |= from != start;
            Check(Walkable(from) && Walkable(to), "An agent entered blocked generated terrain.");
            var offset = (to - from).Abs();
            Check(offset.X <= 1 && offset.Y <= 1, "An agent skipped a tile on generated terrain.");
            if (offset.X == 1 && offset.Y == 1)
                Check(Walkable(new(to.X, from.Y)) && Walkable(new(from.X, to.Y)), "An agent cut a corner on generated terrain.");
        }
        Check(moved, "The agent never moved on generated terrain.");
    }

    private static bool Done(HumanAgent human, Kind action) =>
        human.Memory.Outcomes.Any(outcome => outcome.Action == action && outcome.Status == Status.Success);

    private static void RunUntil(Func<bool> complete, HumanAgent human, HumanAgent other = null, int ticks = 500)
    {
        for (int tick = 0; tick < ticks && !complete(); tick++)
        {
            human.Advance(0.1);
            other?.Advance(0.1);
        }
        Check(complete(), $"Simulation did not reach its expected state. Tile: {human.Motion.Tile}, action: {human.Action}, outcomes: {string.Join(", ", human.Memory.Outcomes)}");
    }

    private static bool InBounds(Vector2I cell) => Math.Abs(cell.X) <= 20 && Math.Abs(cell.Y) <= 20;
    private static void Near(double actual, double expected, string label) =>
        Check(Math.Abs(actual - expected) < 0.0001, $"{label}: expected {expected}, got {actual}.");

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class Patch
    {
        internal readonly Dictionary<(Resource Kind, Vector2I Cell), string> Sites = [];
        internal HumanSighting[] Threats = [];
        internal int Takes { get; private set; }
        internal HumanEnvironment World { get; }

        internal Patch(Func<Vector2I, bool> walkable)
        {
            World = new(walkable)
            {
                HasResource = (kind, cell) => Sites.ContainsKey((kind, cell)),
                TakeResource = (kind, cell) =>
                {
                    if (!Sites.Remove((kind, cell), out string item))
                        return null;
                    Takes++;
                    return item;
                },
                Threats = _ => Threats,
            };
        }
    }
}
