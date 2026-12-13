using System;
using System.Linq;
using Godot;
using Kinfield.People;
using Kinfield.Simulation;
using Kind = Kinfield.People.HumanActionKind;
using Work = Kinfield.People.HumanWork;

namespace Kinfield.Tests;

internal static class VillageJobChecks
{
    private static HumanAgent Adult(HumanEnvironment world, HumanVillage village, HumanTrait traits = HumanTrait.None) =>
        new(world, Vector2I.Zero, 123 + world.Humans.Count, attributes: HumanAttributes.Neutral, traits: traits)
        { Village = village };

    internal static void Run()
    {
        CheckRoster();
        CheckSkilledWorkers();
        CheckActions();
        CheckSmallShortage();
        CheckBuilderFallback();
        CheckSupplyRuns();
        CheckProvisions();
        CheckTreatment(HumanTrait.Kindhearted, 65);
        CheckTreatment(HumanTrait.Herbalist, 70);
        CheckPastureExpansion();
        CheckProduce(AnimalSpecies.Cow, Kind.MilkCow, 3);
        CheckProduce(AnimalSpecies.Chicken, Kind.CollectEggs, 2);
        GD.Print("Village job checks passed.");
    }

    private static void CheckRoster()
    {
        var world = new HumanEnvironment(_ => true);
        var village = new HumanVillage(Vector2I.Zero);
        var farmer = Adult(world, village, HumanTrait.GreenThumb);
        Require(village.WorkOpen(Work.Construction) && village.WorkOpen(Work.Farming),
            "Small village lost access to unstaffed trades.");
        for (int i = 1; i < 5; i++) Adult(world, village);
        Require(farmer.Job == Work.Farming && world.Humans.Select(h => h.Job).Distinct().Count() == 5,
            "Missing initial trade coverage or farming aptitude.");
        for (int i = 5; i < 20; i++) Adult(world, village);
        var jobs = village.Jobs;
        Require(jobs.Assigned(Work.Farming) == 6 && jobs.Assigned(Work.Foraging) == 4
            && jobs.Assigned(Work.Livestock) == 2 && jobs.Assigned(Work.Materials) == 4
            && jobs.Assigned(Work.Construction) == 4, "Jobs did not scale with the adult roster.");
        var farmers = world.Humans.Where(h => h.Job == Work.Farming).ToArray();
        foreach (var person in farmers)
            Require(village.Claim(Work.Farming, person), "Another farmer blocked a free slot.");
        Require(!village.WorkOpen(Work.Farming) && village.WorkOpen(Work.Livestock)
            && !village.Claim(Work.Livestock, farmers[0]), "Work limits or ownership failed.");
        village.Release(Work.Farming, world.Humans.First(h => h.Job != Work.Farming), false);
        Require(!village.WorkOpen(Work.Farming), "A stranger released a farmer's slot.");
        var destination = new HumanVillage(Vector2I.Right);
        farmer.Village = destination;
        Require(!village.Claim(Work.Farming, farmer), "A former member claimed work remotely.");
        Require(village.WorkOpen(Work.Farming) && jobs.Assigned(Work.Farming) == 6
            && world.Humans.Count(h => h.Job == Work.Farming) == 6 && farmer.Job == Work.Foraging,
            "Move left stale work or a vacancy.");
        farmer.TryTakePredatorHit(10000);
        Require(farmer.Job == null && destination.Jobs.Assigned(Work.Foraging) == 0 && !destination.Claim(Work.Foraging, farmer),
            "Dead worker retained a job.");
        var child = new HumanAgent(world, Vector2I.Zero, 67, HumanLife.AdultAge - 0.01) { Village = destination };
        var retiring = new HumanAgent(world, Vector2I.Zero, 68, HumanLife.ElderAge - 0.01) { Village = destination };
        Require(child.Job == null && retiring.Job != null && !destination.Claim(Work.Foraging, child), "Wrong working ages.");
        child.Advance(0.02);
        retiring.Advance(0.02);
        Require(retiring.Job == null && child.Job == Work.Foraging, "Aging failed to rebalance jobs.");
        child.Village = null;
        Require(child.Job == null, "Unsettled worker retained a job.");

        var grower = Adult(world, destination, HumanTrait.SeedSaver | HumanTrait.Rainmaker);
        var picker = Adult(world, destination, HumanTrait.BerryNose);
        Adult(world, destination);
        Require(grower.Job == Work.Farming && picker.Job == Work.Foraging,
            "Harvesting traits did not influence the opening assignments.");
    }

    private static void CheckSkilledWorkers()
    {
        var world = new HumanEnvironment(_ => true);
        var village = new HumanVillage(Vector2I.Zero);
        var medic = Adult(world, village);
        var runner = Adult(world, village);
        medic.Skills.Practice(Kind.TreatWounds, medic.Attributes);
        runner.Skills.Practice(Kind.StockPantry, runner.Attributes);
        var hunter = Adult(world, null);
        hunter.Skills.Practice(Kind.Hunt, hunter.Attributes);
        hunter.Village = village;
        for (int i = 3; i < 8; i++) Adult(world, village);
        village.Homes.Add(new(Vector2I.Right) { Tier = 1 });
        hunter.Needs.HP.Damage(30);
        village.UpdatePriority(world.Humans.ToArray(), 0);
        Require(hunter.Job == Work.Foraging && runner.Job == Work.Provisioning && medic.Job == Work.Medicine,
            "New specialists did not get matching openings.");
        Require(medic.Skills.WorkRate(Kind.TreatWounds) > 1 && medic.Skills.WorkRate(Kind.ReceiveCare) == 1
            && runner.Skills.WorkRate(Kind.FetchProvisions) == runner.Skills.WorkRate(Kind.StockPantry)
            && runner.Skills.WorkRate(Kind.StockPantry) > 1 && runner.Skills.WorkRate(Kind.StockpileWithdraw) == 1,
            "Practice did not speed up just the relevant service work.");
    }

    private static void CheckActions()
    {
        var prey = new HumanPrey(1, HumanMotion.Anchor(Vector2I.Right), 4, AnimalSpecies.Chicken);
        bool available = false;
        var world = new HumanEnvironment(t => t.LengthSquared() <= 100)
        {
            HasResource = (r,t) => (r == HumanResource.Food && t == Vector2I.Up)
                || (r == HumanResource.Wood && t == Vector2I.Left),
            FarmSiteOpen = _ => false,
            Prey = _ => available ? [prey] : [], ResolvePrey = _ => prey, AdoptPrey = (_,_) => true,
        };
        var village = new HumanVillage(Vector2I.Down * 3);
        village.Shared.StoreFood(16);
        Require(village.PlanTownHall(Vector2I.Down), "Missing construction site.");
        while (village.Shared.Food > 0) village.Shared.TakeMeal();
        village.Shared.Wood = 4;
        village.Shared.Stone = 2;
        village.Homes.Add(new(Vector2I.Left * 3) { Tier = 1 });
        village.Pastures.Add(new(Vector2I.Right * 4));
        world.Farms.Till(Vector2I.Up * 2, village, 0, null);
        for (int i = 0; i < 5; i++) Adult(world, village);

        void Expect(Work job, Kind action)
        {
            var person = world.Humans.Single(h => h.Job == job);
            person.Advance(0.01);
            Require(person.Action == action && !village.WorkOpen(job),
                $"Expected {job} to claim {action}, got {person.Action}.");
        }
        Expect(Work.Foraging, Kind.Gather);
        Expect(Work.Farming, Kind.Plant);
        Expect(Work.Construction, Kind.BuildStructure);
        available = true;
        Expect(Work.Livestock, Kind.TameLivestock);
        Expect(Work.Materials, Kind.GatherWood);
        var hungry = world.Humans.Single(h => h.Job == Work.Farming);
        hungry.Inventory.StoreFood(1);
        hungry.Needs.Hunger = 0.95;
        hungry.Advance(0.01);
        Require(village.WorkOpen(Work.Farming) && !village.WorkOpen(Work.Foraging),
            "Urgent hunger did not release just the interrupted task.");
    }

    private static void CheckSmallShortage()
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 36)
        {
            HasResource = (r, t) => (r == HumanResource.Food && t == Vector2I.Left)
                || (r == HumanResource.Wood && t == Vector2I.Right),
        };
        var village = new HumanVillage(Vector2I.Down);
        village.Shared.StoreFood(14);
        var forager = Adult(world, village);
        Adult(world, village);
        forager.Advance(0.01);
        Require(forager.Action == Kind.Gather && village.Jobs.ClaimedBy(forager) == Work.Foraging,
            "A small remaining food deficit lost out to collecting personal supplies.");
    }

    private static void CheckBuilderFallback()
    {
        foreach (bool available in new[] { true, false })
        {
            var world = new HumanEnvironment(t => t.LengthSquared() <= 36);
            var village = new HumanVillage(Vector2I.Left);
            village.Shared.StoreFood(16);
            Require(village.PlanTownHall(Vector2I.Right), "Missing construction site.");
            village.Shared.Wood = 8;
            village.Shared.Stone = 4;
            var helper = Adult(world, village);
            Adult(world, village);
            Adult(world, village);
            var builder = Adult(world, village);
            if (!available) builder.Needs.Fatigue = 0.9;
            helper.Advance(0.01);
            builder.Advance(0.01);
            var chosen = available ? builder : helper;
            Require(chosen.Action == Kind.BuildStructure && village.Jobs.ClaimedBy(chosen) == Work.Construction,
                "A ready local builder should go first, with immediate cover when exhausted.");
        }
    }

    private static void CheckSupplyRuns()
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 36)
        {
            HasResource = (r, t) => r == HumanResource.Wood && t == Vector2I.Left,
        };
        var village = new HumanVillage(Vector2I.Zero);
        village.Shared.StoreFood(16);
        Require(village.PlanTownHall(Vector2I.Right), "Missing construction site.");
        village.Shared.Wood = 2;
        village.Shared.Stone = 4;
        var helper = Adult(world, village);
        // Both options exceed 1 with Workaholic. The higher delivery score must win.
        var gatherer = Adult(world, village, HumanTrait.Workaholic);
        foreach (var person in world.Humans)
        {
            person.Inventory.Wood = 2;
            person.Inventory.Stone = 3;
            Require(person.Inventory.Craft(), "Missing tools.");
        }
        gatherer.Inventory.Wood = 2;
        gatherer.Advance(0.01);
        Require(gatherer.Action == Kind.StockpileDeposit && village.Jobs.ClaimedBy(gatherer) == Work.Hauling,
            "Gatherer kept collecting despite carrying enough for the next stage.");
        gatherer.Advance(2);
        Require(village.CanAffordStage && village.WorkOpen(Work.Hauling), "Delivery did not unlock construction.");

        Require(village.BuildStage(village.Pending) && !village.CanAffordStage, "Missing second-stage shortage.");
        Require(village.Claim(Work.Materials, gatherer), "Missing materials slot.");
        helper.Advance(0.01);
        Require(helper.Action != Kind.GatherWood, "Helper bypassed a full materials crew.");
    }

    private static void CheckProvisions()
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 64);
        var village = new HumanVillage(Vector2I.Zero);
        var pantry = new HumanVillage.Shelter(Vector2I.Right) { Tier = 1 };
        village.Homes.Add(pantry);
        var runner = Adult(world, village, HumanTrait.PackRat);
        for (int i = 1; i < 6; i++) Adult(world, village);
        world.Humans[1].Home = pantry;
        village.Shared.StoreFood(19);
        runner.Advance(0.1);
        Require(runner.Job == Work.Provisioning && runner.Action == Kind.FetchProvisions
            && runner.ServiceFrame != null && !village.WorkOpen(Work.Provisioning), "No assigned pantry run.");
        runner.Advance(1.6);
        Require(runner.Skills[HumanSkill.Provisioning] == 3, "Pickup did not train Provisioning once.");
        Require(village.Shared.Food == 16 && runner.Inventory.Food == 3, "Pickup bypassed the village reserve.");
        runner.Advance(0.1);
        Require(runner.Action == Kind.StockPantry && runner.Destination == pantry.Access, "Food did not travel.");
        for (int i = 0; i < 60 && runner.Action != null; i++) runner.Advance(0.1);
        Require(pantry.Stored.Food == 2 && runner.Inventory.Food == 1 && village.Shared.Food == 16
            && village.WorkOpen(Work.Provisioning), "Pantry delivery lost or duplicated supplies.");
        Require(runner.Skills[HumanSkill.Provisioning] == 9, "Delivery missed its Provisioning bonus.");
        runner.Village = null;
        Require(village.Jobs.Assigned(Work.Provisioning) == 0 && village.Jobs.Assigned(Work.Farming) == 1,
            "Shrinking village lost a core trade.");
    }

    private static void CheckTreatment(HumanTrait trait, int healed)
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 64);
        var village = new HumanVillage(Vector2I.Zero);
        var medic = Adult(world, village, trait);
        for (int i = 1; i < 7; i++) Adult(world, village);
        var patient = new HumanAgent(world, Vector2I.Right, 143, attributes: HumanAttributes.Neutral,
            traits: HumanTrait.None) { Village = village };
        patient.Needs.HP.Damage(50);
        medic.Advance(0.1);
        Require(medic.Job == Work.Medicine && medic.Action == Kind.TreatWounds && patient.Action == Kind.ReceiveCare
            && !village.WorkOpen(Work.Medicine), "Medic did not reserve a patient.");
        patient.Needs.Hunger = 0.9;
        medic.Advance(0.1);
        Require(patient.Action == null && patient.Needs.HP.Current == 50 && village.WorkOpen(Work.Medicine),
            "A hungry patient could not break away.");
        Require(medic.Skills[HumanSkill.Medicine] == 0, "Interrupted care trained Medicine.");
        patient.Needs.Hunger = 0.1;
        medic.EndLeisure();
        // A cancelled walk finishes its current tile step before replanning.
        for (int i = 0; i < 60 && patient.Needs.HP.Current == 50; i++) medic.Advance(0.1);
        Require(patient.Needs.HP.Current == healed && patient.Action == null, "Treatment failed or leaked a reservation.");
        Require(medic.Skills[HumanSkill.Medicine] == 9 && patient.Skills[HumanSkill.Medicine] == 0,
            "Only the medic should practice after treatment.");
        medic.Advance(0.1);
        Require(medic.Action != Kind.TreatWounds, "Treatment bypassed its cooldown.");
        patient.Needs.HP.Heal(35);
        village.UpdatePriority(world.Humans.ToArray(), 20);
        Require(village.Jobs.Assigned(Work.Medicine) == 1, "Temporary care post ended too early.");
        village.UpdatePriority(world.Humans.ToArray(), 61);
        Require(village.Jobs.Assigned(Work.Medicine) == 0 && village.Jobs.Assigned(Work.Materials) == 2,
            "Temporary care post survived recovery.");
    }

    private static void CheckPastureExpansion()
    {
        var prey = new HumanPrey(1, HumanMotion.Anchor(Vector2I.Right), 4, AnimalSpecies.Chicken, true);
        var world = new HumanEnvironment(t => t.LengthSquared() <= 144)
        {
            PastureSiteOpen = _ => true, Prey = _ => [prey], ResolvePrey = _ => prey, AdoptPrey = (_, _) => true,
        };
        var village = new HumanVillage(Vector2I.Zero);
        var first = new LivestockPasture(Vector2I.Left * 4);
        village.Pastures.Add(first);
        village.Homes.Add(new(Vector2I.Up) { Tier = 1 });
        var cow = new GroundAnimalBehavior(AnimalSpecies.Cow, first.Center, first.Navigation, new Random(1), 90);
        cow.SetPasture(first, first.Center);
        first.Add(new(cow, true, false));
        Require(!world.CanExpandHerd(village), "Second pasture opened before housing.");
        village.Homes.Add(new(Vector2I.Down) { Tier = 1 });
        var keeper = Adult(world, village, HumanTrait.BeastFriend);
        for (int i = 1; i < 5; i++) Adult(world, village);
        keeper.Advance(0.1);
        Require(keeper.Action == Kind.BuildPasture, "No second enclosure for a new species.");
        for (int i = 0; i < 150 && keeper.Action != null; i++) keeper.Advance(0.1);
        Require(village.Pastures.Count == 2 && !world.CanExpandHerd(village),
            "Second enclosure failed or allowed unlimited expansion.");
    }

    private static void CheckProduce(AnimalSpecies species, Kind action, int units)
    {
        var pen = new LivestockPasture(Vector2I.Right);
        var world = new HumanEnvironment(t => t.LengthSquared() <= 64);
        var village = new HumanVillage(Vector2I.Zero);
        village.Pastures.Add(pen);
        var keeper = Adult(world, village, HumanTrait.BeastFriend);
        for (int i = 1; i < 5; i++) Adult(world, village);
        var animal = new GroundAnimalBehavior(species, pen.Center, pen.Navigation, new Random(123), 90);
        animal.SetPasture(pen, pen.Center);
        pen.Add(new(animal, true, false));
        var male = new GroundAnimalBehavior(species, pen.Center, pen.Navigation, new Random(123), 90);
        male.SetPasture(pen, pen.Center);
        pen.Add(new(male, false, false));
        bool animated = false;
        var herd = new[] { animal, male };
        for (int i = 0; i < 900; i++)
        {
            foreach (var stock in herd)
            {
                stock.Feed(0.01);
                stock.Tick(0.1, [], _ => false, _ => false);
            }
            animated |= animal.Action == GroundAnimalAction.Produce;
        }
        Require(animated && animal.HasProduce && !male.HasProduce && !pen.CanCollect(new HumanInventory(1))
            && pen.Collect(new HumanInventory(1)) == 0, "Invalid produce eligibility or capacity.");
        keeper.Advance(0.1);
        Require(keeper.Job == Work.Livestock && keeper.Action == action && !village.WorkOpen(Work.Livestock),
            "Keeper ignored ready produce.");
        for (int i = 0; i < 60 && keeper.Action != null; i++) keeper.Advance(0.1);
        Require(keeper.Inventory.Food == units && !animal.HasProduce && animal.Life.DeathCause == null
            && pen.Collect(keeper.Inventory) == 0 && keeper.Skills[HumanSkill.Husbandry] > 0,
            "Collection failed, repeated or consumed breeding stock.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
