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
        CheckCropCare();
        CheckNearbyHarvest();
        CheckSharedFoodAccess();
        CheckFarmSlots();
        CheckLargeFarm();
        CheckSmallShortage();
        CheckBuilderFallback();
        CheckSupplyRuns();
        CheckProvisions();
        CheckLargeVillageProvisions();
        CheckEmergencyMeals();
        CheckPantrySharing();
        CheckTreatment(HumanTrait.Kindhearted, 65);
        CheckTreatment(HumanTrait.Herbalist, 70);
        CheckPastureExpansion();
        CheckProduce(AnimalSpecies.Cow, Kind.MilkCow, 3);
        CheckProduce(AnimalSpecies.Chicken, Kind.CollectEggs, 2);
        GD.Print("Village job checks passed.");
    }

    private static void CheckNearbyHarvest()
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 100)
        {
            FarmSiteOpen = _ => true,
            HasResource = (kind, tile) => kind == HumanResource.Food && tile == Vector2I.Left * 9,
        };
        var village = new HumanVillage(Vector2I.Zero);
        var hungry = Adult(world, village);
        for (int i = 0; i < 12; i++) Adult(world, village);
        var crop = Vector2I.Right * 3;
        world.Farms.Till(crop, village, 0, null);
        world.Farms.Plant(crop, village);
        world.Farms.Advance(HumanFarms.GrowSeconds);
        hungry.Needs.Hunger = 0.9;
        hungry.Advance(0.1);
        Require(hungry.Action == Kind.Harvest && hungry.Destination == crop && !world.SiteOpen(crop, world.Humans[1]),
            "Urgent hunger ignored a closer ripe crop or left it unclaimed.");
    }

    private static void CheckCropCare()
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 64) { FarmSiteOpen = _ => true };
        var village = new HumanVillage(Vector2I.Zero);
        var tile = Vector2I.Right * 4;
        var farmer = new HumanAgent(world, tile, 1, attributes: HumanAttributes.Neutral,
            traits: HumanTrait.GreenThumb) { Village = village };
        for (int i = 0; i < 12; i++) Adult(world, village);
        village.Shared.StoreFood(village.Shared.FoodCapacity);
        world.Farms.Till(tile, village, 0, null);
        var plot = world.Farms.Plots[tile];
        farmer.Advance(1.6);
        farmer.Advance(1.6);
        Require(farmer.Job == Work.Farming && plot is { Stage: FarmStage.Growing, Weeded: true, Watered: false },
            "A full store stopped planting or the farmer shortened the weeding window.");
        world.Farms.Advance(HumanFarms.GrowSeconds);
        farmer.Advance(0.1);
        Require(farmer.Action is not (Kind.Harvest or Kind.Till) && village.WorkOpen(Work.Farming),
            "A full store triggered unnecessary harvesting or expansion.");
        farmer.EndLeisure();
        while (village.Shared.Food > 14) village.Shared.TakeMeal();
        for (int i = 0; i < 100 && plot.Stage == FarmStage.Ripe; i++) farmer.Advance(0.1);
        Require(farmer.Inventory.Food == 3 && plot.Stage == FarmStage.Tilled, "Harvest bypassed the planting step.");
        farmer.Advance(0.1);
        Require(farmer.Action == Kind.Plant && farmer.Destination == tile && village.Jobs.ClaimedBy(farmer) == Work.Farming,
            "Loaded farmer left an empty plot instead of replanting.");
    }

    private static void CheckSharedFoodAccess()
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 25);
        var village = new HumanVillage(Vector2I.Zero);
        for (int i = 0; i < 13; i++) Adult(world, village);
        village.Shared.StoreFood(1);
        var first = world.Humans[0];
        var second = world.Humans[1];
        first.Needs.Hunger = second.Needs.Hunger = 0.9;
        first.Advance(0.1);
        second.Advance(0.1);
        Require(first.Action == Kind.StockpileWithdraw && second.Action == Kind.StockpileWithdraw,
            "A food pickup locked the store for everyone else.");
        first.Advance(1.4);
        second.Advance(1.4);
        Require(village.Shared.Food == 0 && first.Inventory.Food + second.Inventory.Food == 1,
            "Two withdrawals spent the same meal.");
    }

    private static void CheckFarmSlots()
    {
        var world = new HumanEnvironment(_ => true);
        var village = new HumanVillage(Vector2I.Zero);
        for (int i = 0; i < 5; i++) Adult(world, village);
        for (int i = 5; i < 18; i++)
            _ = new HumanAgent(world, Vector2I.Zero, i, HumanLife.ElderAge) { Village = village };
        var residents = world.Humans.ToArray();
        village.UpdatePriority(residents, 0);
        Require(village.Jobs.Assigned(Work.Farming) == 1 && village.Claim(Work.Farming, residents[0])
            && village.Claim(Work.Farming, residents[1]) && village.Claim(Work.Farming, residents[2])
            && !village.WorkOpen(Work.Farming), "Shortage failed to open two temporary farm slots.");
        village.Shared.StoreFood(residents.Length);
        village.UpdatePriority(residents, 1);
        village.Release(Work.Farming, residents[0], false);
        village.Release(Work.Farming, residents[1], false);
        Require(!village.WorkOpen(Work.Farming) && village.Jobs.ClaimedBy(residents[2]) == Work.Farming,
            "Restocking left extra openings or cancelled ongoing fieldwork.");
    }

    // Isolate crop production and delivery from hunting, foraging and births.
    private static void CheckLargeFarm()
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 121) { FarmSiteOpen = _ => true };
        var village = new HumanVillage(Vector2I.Zero);
        village.Homes.Add(new(new(1, 0)) { Tier = 1 });
        village.Shared.StoreFood(24);
        for (int i = 0; i < 60; i++)
        {
            var person = new HumanAgent(world, new(i % 10 - 5, i / 10 - 3), 123 + i,
                i % 2 == 0 ? HumanLife.AdultAge : HumanLife.ElderAge,
                attributes: HumanAttributes.Neutral, traits: HumanTrait.None) { Village = village };
            person.Needs.Hunger = 0.005 * i;
            person.Inventory.StoreFood(1);
        }
        int hungry = 0, harvested = 0, eaten = 0;
        for (int second = 1; second <= 240; second++)
        {
            double start = world.Time;
            for (int i = 0; i < 10; i++) world.Advance(0.1);
            foreach (var person in world.Humans)
            {
                if (person.Needs.Hunger >= 0.95) hungry++;
                foreach (var result in person.Memory.Outcomes)
                {
                    if (result.EndedAt <= start || result.Status != HumanActionStatus.Success) continue;
                    if (result.Action == Kind.Harvest) harvested += result.InventoryDelta;
                    if (result.Action == Kind.Eat) eaten++;
                }
            }
        }
        GD.Print($"60 residents, crops only, 240s. Harvested {harvested}, ate {eaten}, severe hunger {hungry} person-seconds.");
        Require(village.Jobs.FarmPlotTarget == 20 && village.FarmPlotCount >= 20 && harvested >= 210,
            "Crop capacity fell behind a village with 30 adults and 30 elders.");
        Require(hungry < 144 && world.Humans.All(h => h.Death == HumanDeath.None),
            "Severe hunger reached 1% of the village's time or a resident died.");
        Require(84 + harvested == eaten + village.Shared.Food + village.Homes.Sum(h => h.Stored.Food)
            + world.Humans.Sum(h => h.Inventory.Food),
            "Harvest, transfers and consumption did not conserve food.");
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

    private static void CheckLargeVillageProvisions()
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 100);
        var village = new HumanVillage(Vector2I.Zero);
        var near = new HumanVillage.Shelter(Vector2I.Right) { Tier = 1 };
        var far = new HumanVillage.Shelter(Vector2I.Right * 4) { Tier = 1 };
        village.Homes.AddRange([near, far]);
        var runner = Adult(world, village, HumanTrait.PackRat);
        for (int i = 1; i < 10; i++) Adult(world, village);
        for (int i = 10; i < 70; i++)
            _ = new HumanAgent(world, Vector2I.Zero, i, HumanLife.ElderAge) { Village = village };
        world.Humans[1].Home = near;
        foreach (var resident in world.Humans.Skip(10).Take(3))
        {
            resident.Home = far;
            resident.Needs.Hunger = 0.65;
        }
        village.Shared.StoreFood(37);
        runner.Advance(0.1);
        Require(runner.Action == Kind.FetchProvisions && !world.SiteOpen(far.Access, world.Humans[1])
            && world.SiteOpen(village.Stockpile, world.Humans[1]) && village.WorkOpen(Work.Provisioning),
            "The hungry household did not get first service or blocked the next runner.");
        runner.Advance(1.6);
        Require(village.Shared.Food == 32 && runner.Inventory.Food == 5,
            "Pickup failed above storage capacity or broke the central buffer.");
        runner.Advance(0.1);
        Require(runner.Action == Kind.StockPantry && runner.Destination == far.Access,
            "The runner returned the load to storage or ignored an urgent household.");
        for (int i = 0; i < 100 && runner.Action != null; i++) runner.Advance(0.1);
        Require(far.Stored.Food == 4 && runner.Inventory.Food == 1 && near.Stored.Food == 0,
            "The runner did not deliver four meals and retain one.");

        near.Stored.StoreFood(1);
        village.Shared.StoreFood(10);
        runner.Advance(0.1);
        Require(runner.Action == Kind.FetchProvisions, "A low pantry had to run dry before restocking.");
        world.Humans[1].Home = null;
        for (int i = 0; i < 100 && runner.Action != null; i++) runner.Advance(0.1);
        Require(runner.Inventory.Food == 1 && village.Shared.Food == 42 && world.SiteOpen(near.Access, world.Humans[1]),
            "A vacated home consumed provisions or retained a claim.");
    }

    private static void CheckEmergencyMeals()
    {
        var forage = Vector2I.Right * 9;
        var world = new HumanEnvironment(t => t.LengthSquared() <= 100)
        {
            HasResource = (kind, tile) => kind == HumanResource.Food && tile == forage,
        };
        var village = new HumanVillage(Vector2I.Zero);
        for (int i = 0; i < 12; i++) Adult(world, village);
        var child = new HumanAgent(world, Vector2I.Zero, 20, age: 0) { Village = village };
        child.Needs.Hunger = 0.7;
        village.Shared.StoreFood(2);
        var worker = world.Humans[0];
        world.ClaimSite(village.Stockpile, worker);
        child.Advance(1.4);
        Require(child.Inventory.Food == 1 && village.Shared.Food == 1 && !world.SiteOpen(village.Stockpile, child),
            "A hungry child could not collect one meal independently of a work claim.");
        world.ReleaseSite(village.Stockpile);
        var elder = new HumanAgent(world, Vector2I.Right, 21, HumanLife.ElderAge) { Village = village };
        elder.Needs.Hunger = 0.9;
        worker.Inventory.StoreFood(3);
        worker.Advance(0.7);
        Require(elder.Inventory.Food == 1 && worker.Inventory.Food == 2,
            "A nearby emergency handoff lost to routine work.");
        village.Shared.StoreFood(2);
        var hungry = world.Humans[1];
        hungry.Needs.Hunger = 0.41;
        hungry.Advance(0.1);
        Require(hungry.Action == Kind.StockpileWithdraw,
            "A resident left a stocked store to forage before withdrawals opened.");
        var supplied = world.Humans[2];
        supplied.Inventory.StoreFood(1);
        supplied.Needs.Hunger = 0.41;
        supplied.Advance(0.1);
        Require(supplied.Action != Kind.Gather, "A resident went foraging while carrying a meal.");
        forage = Vector2I.Down * 2;
        var helper = world.Humans[3];
        helper.Needs.Hunger = 0.5;
        helper.Advance(0.1);
        Require(helper.Action == Kind.Gather && helper.Destination == forage,
            "An adult drew down scarce communal meals despite nearby forage.");
    }

    private static void CheckPantrySharing()
    {
        var world = new HumanEnvironment(t => t.LengthSquared() <= 64);
        var village = new HumanVillage(Vector2I.Left * 6);
        var pantry = new HumanVillage.Shelter(Vector2I.Right) { Tier = 1 };
        village.Homes.Add(pantry);
        for (int i = 0; i < 13; i++) Adult(world, village);
        var resident = world.Humans[0];
        resident.Home = pantry;
        var visitor = world.Humans[1];
        visitor.Needs.Hunger = 0.9;
        pantry.Stored.StoreFood(2);
        visitor.Advance(0.1);
        Require(visitor.Action == Kind.HomeWithdraw && visitor.Destination == pantry.Access,
            "A hungry neighbor did not seek a nearby surplus.");
        resident.Needs.Hunger = 0.7;
        resident.Advance(0.1);
        Require(resident.Action == Kind.HomeWithdraw, "A visiting neighbor blocked the household.");
        for (int i = 0; i < 60 && resident.Action != null; i++) resident.Advance(0.1);
        for (int i = 0; i < 60 && visitor.Action != null; i++) visitor.Advance(0.1);
        Require(resident.Inventory.Food == 1 && visitor.Inventory.Food == 0 && pantry.Stored.Food == 1,
            "The visitor spent the household's last meal after a competing withdrawal.");
        pantry.Stored.StoreFood(1);
        visitor.Advance(1.1);
        Require(visitor.Inventory.Food == 1 && pantry.Stored.Food == 1 && world.SiteOpen(pantry.Access, resident),
            "The visitor failed to take just the surplus or kept a stale claim.");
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
