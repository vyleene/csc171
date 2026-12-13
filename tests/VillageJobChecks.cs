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
        CheckActions();
        CheckSmallShortage();
        CheckBuilderFallback();
        CheckSupplyRuns();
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

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
