#if DEBUG
using System;
using System.Linq;
using Godot;
using Kind = Kinfield.People.HumanActionKind;
using T = Kinfield.People.HumanTrait;

namespace Kinfield.People;

// Called by genetics.gd. Keep fixture setup out of the release assembly.
public sealed partial class GeneticsChecks : RefCounted
{
    public void AgeToLimit(Kinfield.Entities.WorldHumans humans, int index)
    {
        var person = humans.Environment.Humans[index];
        person.Life.Advance(person.MaximumAge - person.Life.Age);
    }

    public bool Run()
    {
        try
        {
            CheckRules();
            CheckAttributes();
            CheckInheritance();
            CheckEffects();
            CheckAdaptation();
            CheckLineages();
            CheckCandidates();
            CheckFarming();
            CheckFitness();
            CheckSelection();
            CheckPartnerships();
            return true;
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            return false;
        }
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Expect(double actual, double expected, string label, double tolerance = 1e-9) =>
        Require(Math.Abs(actual - expected) <= tolerance, $"{label}: got {actual}, expected {expected}");

    // Hold the specified genes fixed; distribute the rest of the 600 points over other genes.
    private static HumanAttributes Genome(params (Gene Gene, int Score)[] fixedGenes)
    {
        var scores = new byte[12];
        int remaining = 600, free = 12 - fixedGenes.Length;
        foreach (var (gene, score) in fixedGenes)
        {
            scores[(int)gene] = checked((byte)score);
            remaining -= score;
        }
        foreach (var gene in HumanAttributes.Genes)
        {
            if (fixedGenes.Any(pair => pair.Gene == gene)) continue;
            int score = remaining / free--;
            scores[(int)gene] = checked((byte)score);
            remaining -= score;
        }
        Require(remaining == 0 && scores.Max() <= 100, "Invalid test chromosome");
        return HumanAttributes.Balance(scores, new Random(0));
    }

    private static void CheckRules()
    {
        var catalog = HumanTraits.Catalog;
        Require(catalog.Count == 32 && catalog.Select(t => t.Name).Distinct().Count() == 32, "Trait catalog");
        Require(HumanTraits.Express(Genome()) == T.None, "Neutral chromosome");
        int clauses = 0;
        foreach (var entry in catalog)
        {
            Require(entry.Icon is >= 0 and < 48 && catalog.Count(t => t.Icon == entry.Icon) == 1, $"Icon: {entry.Name}");
            Require(catalog[entry.Index] == entry, $"Trait bit: {entry.Name}");
            var limits = entry.Requirements.Select(r => (r.Gene, r.Threshold)).ToArray();
            var atLimit = HumanTraits.Express(Genome(limits));
            Require(atLimit.Has(entry.Trait) && !atLimit.Has(entry.Opposite), $"Threshold: {entry.Name}");
            for (int i = 0; i < limits.Length; i++)
            {
                var r = entry.Requirements[i];
                int direction = r.Minimum ? 1 : -1;
                foreach (int offset in new[] { -1, 1 })
                {
                    limits[i] = (r.Gene, r.Threshold + direction * offset);
                    var actual = HumanTraits.Express(Genome(limits));
                    Require(actual.Has(entry.Trait) == (offset > 0), $"{entry.Name}: {r}, offset {offset}");
                }
                limits[i] = (r.Gene, r.Threshold);
                clauses++;
            }
            if (entry.Opposite == T.None) continue;
            var opposite = catalog.Single(t => t.Trait == entry.Opposite);
            Require(opposite.Opposite == entry.Trait && entry.Requirements.Any(a =>
                opposite.Requirements.Any(b => a.Gene == b.Gene && a.Minimum != b.Minimum &&
                    (a.Minimum ? a.Threshold > b.Threshold : a.Threshold < b.Threshold))),
                $"Overlapping opposites: {entry.Name} and {opposite.Name}");
        }
        GD.Print($"{catalog.Count} traits: {clauses} thresholds tested at, below and above each boundary.");
    }

    private static void CheckAttributes()
    {
        // Check the continuous effects separately from bonuses for named traits.
        (Gene Gene, Func<HumanAttributes, double> Effect, double AtZero, double AtMax)[] effects =
        [
            (Gene.Curiosity, a => a.Preference(Kind.Roam), 0.8, 1.2),
            (Gene.Endurance, a => a.Stamina(HumanStage.Adult), 0.9, 1.1),
            (Gene.Strength, a => a.WorkRate(Kind.BuildStructure), 0.90, 1.10),
            (Gene.Intelligence, a => a.Preference(Kind.CraftAxe), 0.85, 1.15),
            (Gene.Sociability, a => a.GreetingGain, 0.08, 0.12),
            (Gene.Perception, a => a.ResourceRange(HumanStage.Adult), 14, 22),
            (Gene.Courage, a => a.Preference(Kind.Hunt), 0.85, 1.15),
            (Gene.Discipline, a => a.Preference(Kind.FeedLivestock), 0.85, 1.15),
            (Gene.Memory, a => a.RecallSeconds, 90, 150),
            (Gene.Vitality, a => a.HealingRate(HumanStage.Adult), 0.15, 0.25),
            (Gene.Agility, a => a.WorkRate(Kind.Plant), 0.925, 1.075),
            (Gene.Empathy, a => a.NeighborHunger, 0.68, 0.52),
        ];
        foreach (var (gene, effect, min, max) in effects)
        {
            // Compensate using an unrelated gene to keep the other inputs neutral.
            var offset = gene == Gene.Memory ? Gene.Empathy : Gene.Memory;
            foreach (int score in new[] { 0, 50, 100 })
            {
                var values = Genome((gene, score), (offset, 100 - score));
                Expect(effect(values), min + (max - min) * score / 100, $"{gene} at {score}");
            }
        }
        foreach (byte extreme in new byte[] { 0, 100 })
        {
            var repaired = HumanAttributes.Balance(Enumerable.Repeat(extreme, 12).ToArray(), new Random(171));
            Require(repaired == Genome(), $"Repair from all {extreme}");
        }
        GD.Print("12 attribute effects checked at 0, 50 and 100; both extreme budgets repaired.");
    }

    private static void CheckInheritance()
    {
        const int samples = 100_000;
        var random = new Random(171);
        int[] paternal = new int[12], mutations = new int[12], carriers = new int[HumanTraits.Catalog.Count];
        int positive = 0, noTraits = 0, clipped = 0;
        var mother = new HumanAttributes(0, 100, 0, 100, 0, 100, 0, 100, 0, 100, 0, 100);
        var father = new HumanAttributes(100, 0, 100, 0, 100, 0, 100, 0, 100, 0, 100, 0);
        for (int n = 0; n < samples; n++)
        {
            int founderSeed = random.Next(), seed = random.Next();
            var founder = HumanAttributes.Generate(founderSeed);
            var traits = HumanTraits.Express(founder);
            if (traits == T.None) noTraits++;
            foreach (var entry in HumanTraits.Catalog)
                if (traits.Has(entry.Trait)) carriers[entry.Index]++;

            // Include extremes to force mutation clipping and saturated budget repairs.
            var a = n % 10 == 0 ? mother : founder;
            var b = n % 10 == 0 ? father : HumanAttributes.Generate(random.Next());
            var draws = new HumanGenetics.Inheritance();
            var child = HumanGenetics.InheritAttributes(seed, a, b, draws);
            if (n < 100)
            {
                var repeat = new HumanGenetics.Inheritance();
                Require(founder == HumanAttributes.Generate(founderSeed) &&
                    child == HumanGenetics.InheritAttributes(seed, a, b, repeat) &&
                    repeat.FatherAttributes == draws.FatherAttributes &&
                    (repeat.Steps ?? []).SequenceEqual(draws.Steps ?? []), $"Replay: {seed}");
            }
            int founderTotal = 0, childTotal = 0, lowest = 100, highest = -100;
            foreach (var gene in HumanAttributes.Genes)
            {
                int i = (int)gene, source = (draws.FatherAttributes >> i) & 1;
                paternal[i] += source;
                int step = draws.Steps?[i] ?? 0;
                if (step != 0) mutations[i]++;
                if (step > 0) positive++;
                if (Math.Abs(step) > 10 || ((draws.MutatedAttributes >> i) & 1) != (step == 0 ? 0 : 1))
                    throw new InvalidOperationException($"Invalid mutation: {seed}/{gene}");
                int raw = (source == 0 ? a : b)[gene] + step;
                if (raw is < 0 or > 100) clipped++;
                int correction = child[gene] - Math.Clamp(raw, 0, 100);
                if (child[gene] > 100 || founder[gene] > 100)
                    throw new InvalidOperationException($"Gene cap: {seed}/{gene}");
                if (child[gene] < 100) lowest = Math.Min(lowest, correction);
                if (child[gene] > 0) highest = Math.Max(highest, correction);
                founderTotal += founder[gene];
                childTotal += child[gene];
            }
            Require(founderTotal == 600 && childTotal == 600, $"Budget: {seed}");
            Require(highest - lowest <= 1, $"Uneven redistribution: {seed}");
        }
        for (int i = 0; i < 12; i++)
        {
            Expect(paternal[i] / (double)samples, 0.5, $"Crossover gene {i}", 0.01);
            Expect(mutations[i] / (double)samples, 1.0 / 12, $"Mutation gene {i}", 0.005);
        }
        Expect(positive / (double)mutations.Sum(), 0.5, "Mutation direction", 0.01);
        Require(clipped > 0, "Clipping not exercised");
        GD.Print($"{samples} founders and children: paternal {paternal.Sum() / (12.0 * samples):P3}, " +
            $"mutation {mutations.Sum() / (12.0 * samples):P3}, positive {positive / (double)mutations.Sum():P2}, " +
            $"{clipped} clipped. Founders without traits: {noTraits}, distinct traits: {carriers.Count(c => c > 0)}.");
        double average = carriers.Sum() / (double)samples;
        GD.Print($"Traits per founder: {average:F3}");
        Require(average is >= 2 and <= 3, "Average founder trait count outside target");
        Require(noTraits / (double)samples is >= 0.10 and <= 0.20, "Traitless founder share outside target");
        // Check accessibility on the fixed founder sample, not on evolving populations.
        foreach (var entry in HumanTraits.Catalog)
        {
            double frequency = carriers[entry.Index] / (double)samples;
            Require(frequency is >= 0.005 and <= 0.12, $"{entry.Name}: {frequency:P3} outside founder range");
        }
        GD.Print("Least frequent founder traits: " + string.Join(", ", HumanTraits.Catalog
            .OrderBy(t => carriers[t.Index]).Take(5).Select(t => $"{t.Name}: {carriers[t.Index]}")));
    }

    private static void CheckAdaptation()
    {
        var genes = Genome((Gene.Strength, 90));
        double[] child = [0.55, 0.75, 0.90, 0.85, 0.75, 0.90, 1, 1, 1, 1, 1, 1];
        double[] elder = [0.75, 0.80, 0.70, 0.75, 1, 0.85, 1, 1, 1, 1, 1, 1];
        foreach (var gene in HumanAttributes.Genes)
        {
            Expect(genes.Effective(gene, HumanStage.Child), genes[gene] * child[(int)gene], $"Child {gene}");
            Expect(genes.Effective(gene, HumanStage.Adult), genes[gene], $"Adult {gene}");
            Expect(genes.Effective(gene, HumanStage.Elder), genes[gene] * elder[(int)gene], $"Elder {gene}");
        }
        var region = RegionType.Coast;
        var env = new HumanEnvironment(_ => true) { RegionAt = _ => region };
        var strong = new HumanAgent(env, default, 1, age: 0, attributes: genes);
        double work = strong.TestRate(Kind.BuildStructure);
        Expect(genes.Effective(Gene.Strength, strong.Life.Stage), 49.5, "Child strength");
        strong.Life.Advance(HumanLife.AdultAge);
        Require(strong.TestRate(Kind.BuildStructure) > work, "Adult construction");
        strong.Life.Advance(HumanLife.ElderAge - HumanLife.AdultAge);
        Require(strong.Attributes == genes && strong.Traits.Has(T.Strong), "Age changed inheritance");
        Expect(strong.HungerFactor, 1.08, "Strong hunger");

        var adult = new HumanAgent(env, new(1, 0), 2, attributes: Genome());
        var swift = new HumanAgent(env, new(2, 0), 3, attributes: Genome((Gene.Agility, 75), (Gene.Endurance, 50)));
        var slow = new HumanAgent(env, new(3, 0), 4, attributes: Genome((Gene.Agility, 25), (Gene.Endurance, 50)));
        Require(swift.Pace > adult.Pace && adult.Pace > slow.Pace, "Travel time trade-off");
        Expect(HumanNeeds.TravelFatigue(1, swift.TravelStamina), 0.0275, "Swift cost");
        Expect(HumanNeeds.TravelFatigue(1, slow.TravelStamina), 0.0225, "Sluggish saving");
        double fitness = HumanGenetics.Fitness(adult);
        env.RegionAt = tile => tile == adult.Motion.Tile + Vector2I.Left ? RegionType.Mountain : region;
        Expect(HumanNeeds.TravelFatigue(1, adult.TravelStamina), 0.025 * 1.225, "Mountain fatigue");
        env.RegionAt = _ => region;
        region = RegionType.Tundra;
        Expect(adult.HungerFactor, 1.15, "Cold exposure");
        region = RegionType.Forest;
        Expect(adult.ResourceRange, 14, "Forest visibility");
        region = RegionType.Savanna;
        Require(env.Edible(default) && !env.Edible(Vector2I.Right), "Savanna forage spacing");
        region = RegionType.Beach;
        Expect(adult.WoodYield(default), 3, "Beach wood");
        Expect(adult.TestRate(Kind.GatherStone), 1 / 1.15, "Beach salvage");
        adult.Village = new HumanVillage(default);
        Expect(adult.DeliveryLimit, 4, "Small village");
        for (int i = 4; i < 16; i++)
            _ = new HumanAgent(env, new(i, 0), i + 1) { Village = adult.Village };
        adult.Village.Jobs.Review(adult.Village.Residents, true, false, 0, 1);
        Expect(adult.DeliveryLimit, 2, "Crowded delivery");
        Expect(adult.TreatBelow, 0.92, "Crowded care");
        Expect(adult.TestRate(Kind.TreatWounds), 1 / 1.10, "Care coordination");
        Expect(HumanGenetics.Fitness(adult), fitness, "No direct fitness bonus");
        env.Pressures = Pressure.None;
        Expect(adult.TreatBelow, 0.85, "Control care");
        Expect(adult.WoodYield(default), 4, "Control timber");
        region = RegionType.Savanna;
        Require(env.Edible(Vector2I.Right), "Control forage");
        GD.Print("Life stages, trait costs and six environmental pressures checked.");
    }

    private static void CheckEffects()
    {
        var world = new HumanEnvironment(_ => true);
        var genius = new HumanAgent(world, default, 1, attributes: Genome((Gene.Intelligence, 90)));
        Expect(genius.TestRate(Kind.BuildStructure) / genius.Attributes.WorkRate(Kind.BuildStructure), 1.2, "Genius");
        var worker = new HumanAgent(world, new(1, 0), 2, attributes: Genome());
        foreach (var job in Enum.GetValues<HumanWork>())
            Expect(VillageJobs.Fit(worker, job), 50, $"Neutral {job}");
        var scout = new HumanAgent(world, new(15, 0), 9,
            attributes: Genome((Gene.Perception, 80), (Gene.Memory, 20)));
        var scholar = new HumanAgent(world, new(12, 0), 10,
            attributes: Genome((Gene.Perception, 15), (Gene.Memory, 85)));
        Require(scout.ResourceRange > worker.ResourceRange && worker.ResourceRange > scholar.ResourceRange,
            "Perception should control search range");
        foreach (var person in new[] { scout, scholar })
        {
            person.Memory.Observe(HumanResource.Food, default, true);
            person.Memory.Now = 160;
        }
        Require(!scout.Memory.Remembers(HumanResource.Food, default) && scholar.Memory.Remembers(HumanResource.Food, default),
            "Memory should control retention independently of sight");
        var strong = new HumanAgent(world, new(20, 0), 7,
            attributes: Genome((Gene.Strength, 75), (Gene.Vitality, 90), (Gene.Endurance, 85)));
        Expect(strong.MaximumAge, 117 * HumanLife.SecondsPerYear, "Long-Lived");
        Expect(strong.Inventory.FoodCapacity, 10, "Strong");
        Expect(strong.Stamina, strong.Attributes.Stamina(HumanStage.Adult) / 0.7, "Tireless");
        strong.TryTakePredatorHit(20);
        Expect(strong.Needs.HP.Current, 97, "Iron Body");
        var builder = Genome((Gene.Strength, 80), (Gene.Intelligence, 60), (Gene.Discipline, 40));
        Expect(builder.Aptitude(HumanWork.Construction), 63, "Construction aptitude");
        Expect(builder.WorkRate(Kind.BuildStructure), 1.065, "Construction rate");
        var team = new HumanAgent(world, new(30, 0), 11, attributes: Genome((Gene.Sociability, 65), (Gene.Empathy, 60)));
        Expect(team.TestRate(Kind.Gather) / team.Attributes.WorkRate(Kind.Gather), 0.9, "Working alone");
        _ = new HumanAgent(world, new(32, 0), 12, attributes: Genome());
        Expect(team.TestRate(Kind.Gather) / team.Attributes.WorkRate(Kind.Gather), 1.2, "Team Player");
        Expect(team.TestRate(Kind.Rest), 1, "Rest is not work");

        var leaderTraits = Genome((Gene.Sociability, 80), (Gene.Intelligence, 70), (Gene.Courage, 65),
            (Gene.Endurance, 50));
        var village = new HumanVillage(default);
        var leader = new HumanAgent(world, new(21, 0), 8, attributes: leaderTraits) { Village = village };
        leader.Needs.Fatigue = 0;
        village.UpdatePriority(village.Residents, 0);
        Expect(village.LeaderScore, 0.05 + 0.12 + 0.10 * (215.0 / 300 - 0.5), "Natural Leader", 1e-6);
        var deputy = new HumanAgent(world, new(22, 0), 9, attributes: Genome()) { Village = village };
        leader.Needs.Fatigue = 0.5;
        village.UpdatePriority(village.Residents, 1);
        Expect(village.LeaderScore, 0.025 + 0.12 + 0.10 * (215.0 / 300 - 0.5), "Live incumbent score", 1e-6);
        leader.Needs.HP.Damage(leader.Needs.HP.Maximum * 0.6);
        village.UpdatePriority(village.Residents, 2);
        Require(village.Leader == deputy, "An ineligible leader must be replaced during cooldown");
    }

    private static void CheckFarming()
    {
        var village = new HumanVillage(default);
        var world = new HumanEnvironment(_ => true);
        var farmer = new HumanAgent(world, default, 14, attributes: Genome(
            (Gene.Discipline, 80), (Gene.Perception, 80), (Gene.Intelligence, 80), (Gene.Agility, 80)));
        var farms = world.Farms;
        var tile = Vector2I.Zero;
        var neighbor = Vector2I.Right;
        farms.Till(tile, village, 0, null);
        farms.Till(neighbor, village, 0, farms.Plots[tile].Field);
        Require(farms.Plant(tile, village) && farms.Plant(neighbor, village), "Planting");
        Require(farmer.TestFarmAction(village, Kind.Water) && farms.Plots[tile].Watered
            && !farms.Plots[neighbor].Watered, "Water one plot");
        Require(farms.Tend(tile, village, Kind.Weed), "Weeding");
        farms.Advance(HumanFarms.GrowSeconds);
        Require(farmer.TestFarmAction(village, Kind.Harvest), "Harvest");
        Expect(farmer.Inventory.Food, world.Food.WeededCrop, "Weeded harvest");
        Require(farms.Plots[tile].Stage == FarmStage.Tilled && farmer.TestFarmAction(village, Kind.Plant),
            "Replanting requires a separate action");
        Require(!farms.Plots[tile].Weeded && !farms.Plots[tile].Watered, "Fresh crop needs care");
    }

    private static void CheckFitness()
    {
        var person = new HumanAgent(new(_ => true), default, 1, 45 * HumanLife.SecondsPerYear, attributes: Genome());
        person.Needs.Hunger = person.Needs.Fatigue = 0;
        Expect(HumanGenetics.Fitness(person), 0.6, "Neutral fitness");
        person.Memory.Now = HumanLife.SecondsPerYear;
        person.SetTestValue(8);
        Expect(HumanGenetics.Fitness(person), 0.7, "Positive efficiency");
        person.SetTestValue(-8);
        Expect(HumanGenetics.Fitness(person), 0.5, "Negative efficiency");
        person.Needs.Hunger = person.Needs.Fatigue = 0.5;
        person.Needs.HP.Damage(50);
        Expect(HumanGenetics.Fitness(person), 0.4, "Half health, fullness and energy");
        person.Needs.Hunger = 1;
        Expect(HumanGenetics.Fitness(person), 0.3, "Empty satiety");
        person.Life.Advance(55 * HumanLife.SecondsPerYear);
        Expect(HumanGenetics.Fitness(person), 0.5, "Longevity cap");
        Expect(HumanGenetics.PairFitness(0.25, 1), 0.5, "Pair fitness");
        Expect(HumanGenetics.NetValue(Kind.Gather, 3), 3, "Gather");
        Expect(HumanGenetics.NetValue(Kind.Eat, -1), -1, "Meal");
        Expect(HumanGenetics.NetValue(Kind.TreatWounds, 0), 2, "Care");
        Expect(HumanGenetics.NetValue(Kind.StockPantry, -3), 1.5, "Pantry delivery");
        Expect(HumanGenetics.NetValue(Kind.StockpileWithdraw, 4), 0, "Transfer");
    }

    private static void CheckSelection()
    {
        // Null means there is no social bond, so the pair cannot enter a tournament.
        Require(SelectedPartner(171, null, null) == -1, "No eligible pairs");
        Require(SelectedPartner(171, null, -36) == 1, "Sole eligible pair");

        const int trials = 5000;
        int fitterWins = 0, firstWinsOnTie = 0;
        int[] threeWay = new int[3];
        var seeds = new Random(171);
        for (int i = 0; i < trials; i++)
        {
            int seed = seeds.Next();
            int winner = SelectedPartner(seed, 36, -36);
            Require(winner == SelectedPartner(seed, 0.5, 0), $"Fitness gap changed winner: {seed}");
            if (winner == 0) fitterWins++;
            if (SelectedPartner(seed, 0, 0) == 0) firstWinsOnTie++;
            threeWay[SelectedPartner(seed, -36, 0, 36)]++;
        }
        GD.Print($"Binary tournaments: fitter won {fitterWins}/{trials}, first won {firstWinsOnTie}/{trials} ties. " +
            $"Three eligible pairs (low to high): {string.Join(", ", threeWay)}.");
        Expect(fitterWins / (double)trials, 0.60, "Fitter pair wins", 0.025);
        Expect(firstWinsOnTie / (double)trials, 0.50, "Fair tie break", 0.025);
        // Each pair enters with probability 2/3; the middle pair faces each rival equally often.
        Expect(threeWay[0] / (double)trials, 2.0 / 3 * 0.40, "Lowest-ranked pair", 0.025);
        Expect(threeWay[1] / (double)trials, 1.0 / 3, "Middle-ranked pair", 0.025);
        Expect(threeWay[2] / (double)trials, 2.0 / 3 * 0.60, "Highest-ranked pair", 0.025);
    }

    private static void CheckPartnerships()
    {
        var world = new HumanEnvironment(_ => true, 171);
        var village = new HumanVillage(default);
        village.Homes.Add(new(new(0, 1)) { Tier = 2 });
        var mother = new HumanAgent(world, default, 1, female: true) { Village = village };
        var father = new HumanAgent(world, new(1, 0), 2) { Village = village };
        var other = new HumanAgent(world, new(2, 0), 3) { Village = village };
        foreach (var adult in world.Humans)
            adult.Needs.Hunger = adult.Needs.Fatigue = 0;
        mother.TestBond(father);
        world.Families.Advance(world, 100);
        Require(mother.Partner == father && father.Partner == mother, "Exclusive first partnership");
        var child = world.Humans[3];
        mother.TestBond(other);
        Require(world.Families.Compatible(mother, father) && !world.Families.Compatible(mother, other)
            && !world.Families.Compatible(other, mother), "Only the current partner is eligible");
        father.TryTakePredatorHit(100000);
        Require(mother.Partner == null && father.Partner == null, "Death releases partnership");
        Require(father.Motion == null && father.Needs == null && father.Inventory == null && father.Memory == null
            && father.Death == HumanDeath.Predation, "Death releases active simulation state");
        world.Families.Advance(world, 200);
        Require(mother.Partner == other && other.Partner == mother && child.Parents[1] == father
            && world.Humans[4].Parents[1] == other, "Repartner without changing ancestry");
    }

    private static int SelectedPartner(int seed, params double?[] netValues)
    {
        var world = new HumanEnvironment(_ => true, seed);
        var village = new HumanVillage(default);
        // Two or three potential partners: choose a shelter with exactly one spare bed.
        village.Homes.Add(new(new(0, 1)) { Tier = netValues.Length });
        var mother = new HumanAgent(world, default, 1, female: true) { Village = village };
        for (int i = 0; i < netValues.Length; i++)
        {
            var partner = new HumanAgent(world, new(i + 1, 0), i + 2) { Village = village };
            partner.Needs.Hunger = partner.Needs.Fatigue = 0;
            if (netValues[i] is not double value) continue;
            mother.TestBond(partner);
            partner.SetTestValue(value);
        }
        int before = world.Humans.Count;
        world.Families.Advance(world, 100);
        if (world.Humans.Count == before) return -1;
        Require(world.Humans.Count == before + 1, "Expected one birth");
        return world.Humans[before].Parents[1].Id - 1;
    }
}

internal sealed partial class HumanAgent
{
    internal bool TestFarmAction(HumanVillage village, Kind action) =>
        Commit(new(new Plan(action, Motion.Tile, 1) { Group = village }, Motion.Position));

    internal double TestRate(Kind action) => WorkRate(action, Motion.Position);
    internal void TestBond(HumanAgent other) => RelationshipWith(other).Greetings = 2;
    internal void SetTestValue(double value) => NetValue = value;
}
#endif
