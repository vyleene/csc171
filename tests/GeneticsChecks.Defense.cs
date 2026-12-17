#if DEBUG
using Godot;
using System.Linq;
using Kinfield.Entities;
using Kinfield.Simulation;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

public sealed partial class GeneticsChecks
{
    private static void CheckPredatorResponses()
    {
        CheckFoodHunting();
        Vector2I? WoodChoice(HumanAttributes genes)
        {
            var world = new HumanEnvironment(tile => tile.LengthSquared() <= 100)
            {
                HasResource = (kind, tile) => kind == HumanResource.Wood && tile.Y == 0 && Mathf.Abs(tile.X) == 2,
            };
            var worker = new HumanAgent(world, default, 11, attributes: genes);
            _ = new HumanAgent(world, new(4, 0), 12);
            worker.Advance(0.05);
            return worker.Action == Kind.GatherWood ? worker.Destination : null;
        }
        Require(WoodChoice(Genome((Gene.Sociability, 80), (Gene.Discipline, 65))) == new Vector2I(2, 0)
            && WoodChoice(Genome((Gene.Sociability, 20), (Gene.Intelligence, 65))) == new Vector2I(-2, 0),
            "Cooperative and independent workers should pick opposite sites");

        var field = new HumanEnvironment(tile => tile.LengthSquared() <= 400);
        var caller = new HumanAgent(field, default, 1, attributes: Genome((Gene.Sociability, 80), (Gene.Empathy, 70)));
        var guard = new HumanAgent(field, new(7, 0), 2, attributes: Genome((Gene.Courage, 78), (Gene.Empathy, 70)));
        guard.Inventory.Weapon = Weapon.Bow;
        int hits = 0;
        field.RepelPredator = (_, _, _) => { hits++; return true; };
        field.Threats = _ => [new HumanSighting(21, HumanMotion.Anchor(new(1, 0))) { PursuedId = caller.Id }];
        caller.Advance(0.05);
        guard.Advance(0.05);
        Require(caller.Memory.Shaken && caller.Action == Kind.Flee && guard.Action == Kind.Assist && hits == 0,
            "Pursuit should alert an out-of-sight protector, not land a remote hit");
        for (int i = 0; i < 60 && hits == 0; i++) guard.Advance(0.05);
        Require(hits == 1 && guard.Memory.Outcomes.Any(o => o.Action == Kind.Assist
            && o.Status == HumanActionStatus.Success), "Backup should reach the target before fighting");
        var sentry = new HumanAgent(field, new(0, 2), 98, attributes: Genome());
        sentry.Inventory.Weapon = Weapon.Bow;
        field.Threats = _ => [new HumanSighting(22, HumanMotion.Anchor(new(2, 2)), false)];
        sentry.Advance(0.4);
        Require(hits == 1, "Passing wildlife should not be shot at range");
        field.Threats = _ => [];
        var anxious = new HumanAgent(field, new(-5, 0), 3, attributes: Genome((Gene.Courage, 20), (Gene.Memory, 75)));
        var calm = new HumanAgent(field, new(-6, 0), 4, attributes: Genome((Gene.Courage, 75), (Gene.Memory, 70)));
        anxious.TryTakePredatorHit(15);
        calm.TryTakePredatorHit(15);
        Require(anxious.Memory.ShakenUntil > calm.Memory.ShakenUntil && anxious.Memory.Shaken,
            "Fear and courage should change time off hunting");
        field.Prey = p => [new(1, p + Vector2.Right, 5)];
        Require(!anxious.WouldHunt(), "Injured hunter should avoid hunting");
        anxious.Memory.Now = anxious.Memory.ShakenUntil;
        Require(anxious.WouldHunt(), "Recovered hunter should hunt again");
        var archer = new HumanAgent(field, default, 5, attributes: Genome((Gene.Perception, 85), (Gene.Agility, 70)));
        var fighter = new HumanAgent(field, default, 6, attributes: Genome((Gene.Strength, 85), (Gene.Endurance, 70)));
        archer.Inventory.Weapon = fighter.Inventory.Weapon = Weapon.Bow;
        Require(archer.WeaponDamage > fighter.WeaponDamage, "Bow rewards perception");
        archer.Inventory.Weapon = fighter.Inventory.Weapon = Weapon.Sword;
        Require(fighter.WeaponDamage > archer.WeaponDamage, "Sword rewards strength");
        int fresh = fighter.WeaponDamage;
        fighter.Needs.Fatigue = 0.7;
        Require(fighter.WeaponDamage < fresh, "Fatigue reduces damage");

        var town = new HumanEnvironment(_ => true) { StockpileSiteOpen = _ => true };
        var resident = new HumanAgent(town, default, 7, attributes: Genome()) { Village = new(default) };
        town.Advance(0.01);
        var terrain = new GroundAnimalNavigation(_ => true, _ => true);
        var population = new GroundAnimalPopulation("defense", (_, _) => false, (_, _) => false);
        Require(population.TryPlace(WolfProfile.Definition, Vector2I.Right, terrain), "Place wolf");
        var wolf = population.Members[0].Agent;
        void Step(GroundAnimalBehavior predator) =>
            predator.TickWithWildlife(0.05, [], _ => false, _ => false, [], humans: town);
        Step(wolf);
        Require(wolf.Life.IsMature && wolf.PursuingHuman, "Placed wolf attacks an isolated resident");
        for (int i = 0; i < 28; i++) Step(wolf);
        Require(resident.Needs.Health < 1 && wolf.Action == GroundAnimalAction.Flee,
            "Placed wolf must withdraw after striking");
        resident.Inventory.Weapon = Weapon.Spear;
        Require(population.TryPlace(WolfProfile.Definition, Vector2I.Left, terrain), "Place second wolf");
        var cautious = population.Members[1].Agent;
        Step(cautious);
        Require(cautious.Action == GroundAnimalAction.Flee, "Placed wolf flees an armed defender");
        var natural = new GroundAnimalBehavior(AnimalSpecies.Lion, Vector2I.Up, terrain, new System.Random(2), 120);
        Step(natural);
        Require(natural.Action == GroundAnimalAction.Flee, "Natural predator leaves village");
        GD.Print("Field preferences, alarms, backup, recovery, damage and placement checks passed.");
    }

    private static void CheckFoodHunting()
    {
        var world = new HumanEnvironment(tile => tile.LengthSquared() < 225);
        var village = new HumanVillage(default);
        village.Homes.Add(new(new(0, 3)) { Tier = 1 });
        var hunter = new HumanAgent(world, default, 10, attributes: Genome()) { Village = village };
        HumanPrey Prey(int id, AnimalSpecies species) =>
            new(id, HumanMotion.Anchor(new(id, 0)), world.Food.Meat(species), species);
        var chicken = Prey(1, AnimalSpecies.Chicken);
        var rabbit = Prey(2, AnimalSpecies.MeadowBunny);
        foreach (var (species, meals) in new[] { (AnimalSpecies.Doe, 6), (AnimalSpecies.Stag, 7), (AnimalSpecies.Gazelle, 5) })
        {
            var game = Prey(3, species);
            world.Prey = _ => [chicken, rabbit, game];
            Require(game.FoodUnits == meals && hunter.FoodTargets().Hunt == game.Id, $"Prefer {species}");
        }
        world.ClaimPrey(3, hunter);
        Require(hunter.FoodTargets().Hunt == rabbit.Id, "Claimed game must not hide a rabbit");
        world.ReleasePrey(3);
        village.Pastures.Add(new(new(2, 2)));
        world.AdoptPrey = (_, _) => true;
        world.Prey = _ => [chicken];
        Require(hunter.FoodTargets() == (null, chicken.Id), "Prefer taming livestock");
        hunter.Needs.Hunger = 0.9;
        Require(hunter.FoodTargets().Hunt == chicken.Id, "Urgent hunger allows livestock fallback");
        Require(world.Food.Meat(AnimalSpecies.Wolf) == 0 && world.Food.Meat(AnimalSpecies.Lion) == 0,
            "Predators are not food");
    }
}

internal sealed partial class HumanAgent
{
    internal (int? Hunt, int? Tame) FoodTargets()
    {
        System.Collections.Generic.List<Plan> plans = [];
        var search = Motion.Search();
        AddLivestock(plans, search, Village, true, true);
        AddHunt(plans, search, true);
        return (System.Linq.Enumerable.SingleOrDefault(plans, p => p.Kind == Kind.Hunt)?.Prey,
            plans.Find(p => p.Kind == Kind.TameLivestock)?.Prey);
    }

    internal bool WouldHunt()
    {
        System.Collections.Generic.List<Plan> plans = [];
        AddHunt(plans, Motion.Search(), true);
        return plans.Exists(plan => plan.Kind == Kind.Hunt);
    }
}
#endif
