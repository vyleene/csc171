#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Entities;
using Kinfield.Simulation;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

public sealed partial class GeneticsChecks
{
    private static void CheckArmament()
    {
        Require(!HumanAgent.CanMine(Pickaxe.None, "Copper") && HumanAgent.CanMine(Pickaxe.Stone, "Iron")
            && !HumanAgent.CanMine(Pickaxe.Stone, "Gold") && HumanAgent.CanMine(Pickaxe.Copper, "Gold")
            && !HumanAgent.CanMine(Pickaxe.Copper, "Diamond") && HumanAgent.CanMine(Pickaxe.Iron, "Diamond"),
            "Mining gates");

        var world = new HumanEnvironment(cell => cell.LengthSquared() < 100);
        var village = new HumanVillage(new(-3, 0));
        village.Shared.StoreFood(32);
        village.Shared.Wood = 32;
        village.Shared.Stone = 16;
        var crew = Enumerable.Range(0, 7).Select(i => new HumanAgent(world, default, i + 1, attributes: Genome())
            { Village = village }).ToArray();
        HumanAgent Worker(HumanWork job) => crew.First(h => h.Job == job);
        Require(village.PlanTownHall(new(-2, 0)) && village.BuildStage(village.Pending)
            && village.BuildStage(village.Pending) && !village.PlanSmithy(default), "Early smithy");
        village.Shared.Forge = new() { Copper = 1, Iron = 1 };
        village.TownHall.Tier = 2;
        Require(!village.PlanSmithy(default), "Tier 2 must not unlock a smithy");
        village.TownHall.Tier = 3;
        village.Shared.Forge.Iron = 0;
        village.Shared.Forge.Gold = 2;
        Require(!village.PlanSmithy(default), "Gold cannot substitute for starter ore");
        village.Shared.Forge.Gold = 0;
        village.Shared.Forge.Iron = 1;
        Require(village.PlanSmithy(default) && village.BuildStage(village.Pending)
            && village.Jobs.Assigned(HumanWork.Blacksmith) == 0, "Smithy frame");
        village.Shared.Forge.Iron = 0;
        Require(!village.BuildStage(village.Pending) && village.Shared.Stone == 6
            && village.Shared.Wood == 22, "Missing ore must not spend other materials");
        village.Shared.Forge.Iron = 1;
        Require(village.BuildStage(village.Pending) && village.Smithy.Tier == 1
            && village.Shared.Wood == 20 && village.Shared.Stone == 0 && village.Shared.Forge.Raw == 0
            && village.Jobs.Assigned(HumanWork.Blacksmith) == 1, "Tier 1 smithy cost and staffing");

        var miner = Worker(HumanWork.Materials);
        var hunter = Worker(HumanWork.Foraging);
        var smith = Worker(HumanWork.Blacksmith);
        foreach (var person in crew)
        {
            person.Inventory.Wood = 2;
            person.Inventory.Stone = 3;
        }
        Require(!Worker(HumanWork.Farming).TryGearAction(Kind.CraftGear)
            && hunter.TryGearAction(Kind.CraftGear) && hunter.Inventory.Weapon == Weapon.Bow
            && !hunter.TryGearAction(Kind.CraftGear) && miner.TryGearAction(Kind.CraftGear)
            && miner.Inventory.Pick == Pickaxe.Stone && miner.TryGearAction(Kind.CraftGear)
            && miner.Inventory.Weapon == Weapon.Spear, "Job-specific gear");
        string deposit = "Iron";
        world.OreAt = tile => tile == Vector2I.Right ? deposit : "";
        world.TakeOre = tile => { var ore = world.OreAt(tile); deposit = ""; return ore; };
        Require(miner.TryGearAction(Kind.Mine) && deposit == "" && miner.Inventory.Cargo == "Iron"
            && miner.TryGearAction(Kind.DeliverOre) && !miner.TryGearAction(Kind.Forge)
            && !miner.TryGearAction(Kind.CollectGear) && smith.TryGearAction(Kind.Forge)
            && miner.TryGearAction(Kind.CollectGear) && miner.Inventory.Pick == Pickaxe.Iron
            && village.Shared.Forge.Raw == 0, "Mine, deliver, forge and collect");
        deposit = "Diamond";
        Require(miner.TryGearAction(Kind.Mine) && miner.TryGearAction(Kind.DeliverOre)
            && smith.TryGearAction(Kind.Forge) && miner.TryGearAction(Kind.CollectGear)
            && miner.Inventory.Pick == Pickaxe.Diamond, "Diamond upgrade");

        village.Shared.Forge.Deposit("Iron");
        village.Shared.Forge.Deposit("Iron");
        Require(smith.TryGearAction(Kind.Forge) && smith.TryGearAction(Kind.Forge)
            && miner.TryGearAction(Kind.CollectGear) && miner.Inventory.Weapon == Weapon.Sword
            && !hunter.TryGearAction(Kind.CollectGear), "Smith-made sword");

        int hits = 0;
        world.Threats = _ => [new(1, HumanMotion.Anchor(new(3, 0)))];
        world.RepelPredator = (_, _, damage) => { hits++; return damage > hunter.Attributes.StrikeDamage; };
        hunter.Advance(0.4);
        Require(hits == 1 && hunter.Action == Kind.Fight, "Bow defense at range");
        smith.Advance(0.1);
        Require(smith.Action == Kind.Flee, "Unarmed retreat");

        var wild = new HumanEnvironment(_ => true);
        var target = new HumanAgent(wild, new(1, 0), 30);
        var navigation = new GroundAnimalNavigation(_ => true, _ => true);
        var profile = WolfProfile.Definition;
        var hungry = profile with { Rates = profile.Rates with { InitialHunger = 0.7 } };
        var wolf = new GroundAnimalBehavior(hungry, default, navigation, new Random(1), 120);
        var hunt = new PredatorHunt(navigation, new(default, 1), profile.Hunt);
        Require(hunt.FindPlan(wolf, [], wild)?.Prey.Human == target, "Wolf targets lone human");
        _ = new HumanAgent(wild, new(2, 0), 31);
        Require(hunt.FindPlan(wolf, [], wild) == null, "Wolf avoids groups");
        GD.Print("Armament, mining, smithy and wolf checks passed.");
    }
}

internal sealed partial class HumanAgent
{
    internal bool TryGearAction(Kind kind)
    {
        List<Plan> options = [];
        var search = Motion.Search();
        AddGear(options, search, Village);
        var plan = options.Find(p => p.Kind == kind);
        if (plan == null || plan.Target != Motion.Tile) return false;
        Start(plan, search);
        if (_active == null) return false;
        var result = TickAction(_active, 10);
        Finish(result ?? HumanActionStatus.Failure);
        return result == HumanActionStatus.Success;
    }
}
#endif
