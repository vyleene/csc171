#if DEBUG
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Simulation;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

public sealed partial class GeneticsChecks
{
    private static void CheckFieldWork()
    {
        var world = new HumanEnvironment(t => t.X is >= -10 and <= 90 && t.Y is >= -5 and <= 5);
        var village = new HumanVillage(Vector2I.Left);
        village.Shared.StoreFood(50);
        village.Shared.Wood = 16;
        village.Shared.Stone = 12;
        Require(village.PlanTownHall(default) && village.BuildStage(village.Pending)
            && village.BuildStage(village.Pending), "Expedition hall");
        _ = new HumanAgent(world, default, 1, attributes: Genome()) { Village = village };
        var miner = new HumanAgent(world, default, 2, attributes: Genome()) { Village = village };
        miner.Inventory.Pick = Pickaxe.Stone;
        string deposit = "Iron";
        world.OreAt = tile => tile == new Vector2I(36, 0) ? deposit : "";
        world.TakeOre = tile => { string ore = world.OreAt(tile); deposit = ""; return ore; };
        Require(miner.StartFieldTrip(Kind.Mine), "Survey beyond local radius");
        int camps = 0;
        for (int i = 0; i < 4800 && village.Shared.Forge == null; i++)
        {
            miner.Advance(1.0 / 30);
            if (miner.Camping) camps++;
        }
        Require(camps > 0 && village.Shared.Forge?.Iron == 1 && miner.Inventory.Cargo == null
            && village.IsStorage(miner.Motion.Tile) && village.Shared.Food < 50, "Provision, rest, mine, return");

        // Let two acquaintances establish a registered remote camp, then leave it.
        var cacheWorld = new HumanEnvironment(t => t.X is >= -10 and <= 90 && t.Y is >= -5 and <= 5)
            { StockpileSiteOpen = _ => true };
        var first = new HumanAgent(cacheWorld, new(64, 0), 10);
        var second = new HumanAgent(cacheWorld, new(65, 0), 11);
        first.KnowForSettlement(second);
        cacheWorld.Advance(0.01);
        var camp = cacheWorld.Villages.Single();
        camp.Shared.Forge = new() { Copper = 1 };
        // Use a separate home village so job assignments stay managed by VillageJobs.
        var home = new HumanVillage(Vector2I.Left);
        home.Shared.StoreFood(50);
        home.Shared.Wood = 16;
        home.Shared.Stone = 12;
        Require(home.PlanTownHall(default) && home.BuildStage(home.Pending)
            && home.BuildStage(home.Pending), "Salvage hall");
        _ = new HumanAgent(cacheWorld, default, 13, attributes: Genome()) { Village = home };
        var scavenger = new HumanAgent(cacheWorld, default, 3, attributes: Genome()) { Village = home };
        scavenger.Inventory.Pick = Pickaxe.Stone;
        home.NextSurvey = 0;
        cacheWorld.OreAt = _ => "";
        Require(!scavenger.StartFieldTrip(Kind.Salvage), "Occupied stores are off limits");
        first.Village = second.Village = null;
        home.NextSurvey = 0;
        Require(scavenger.StartFieldTrip(Kind.Salvage), "Reach abandoned stores beyond 48 steps");
        for (int i = 0; i < 9000 && home.Shared.Forge == null; i++) scavenger.Advance(1.0 / 30);
        Require(camp.Shared.Forge.Copper == 0 && home.Shared.Forge?.Copper == 1,
            "Abandoned ore physically returned once");

        miner.Inventory.Pick = Pickaxe.Iron;
        miner.Inventory.Weapon = Weapon.Sword;
        miner.TryTakePredatorHit(1000);
        var stock = village.Shared.Forge;
        var next = new HumanInventory();
        Require(stock.IronPicks == 1 && stock.Swords == 1 && stock.Equip(next, true, true)
            && stock.Equip(next, true, true) && next.Pick == Pickaxe.Iron && next.Weapon == Weapon.Sword
            && stock.Swords == 0 && stock.IronPicks == 0, "Recover and reissue equipment once");

        var field = new HumanEnvironment(_ => true);
        var lead = new HumanAgent(field, default, 9, attributes: Genome()) { Village = new(default) };
        var escort = new HumanAgent(field, Vector2I.Up, 8, attributes: Genome((Gene.Sociability, 75), (Gene.Discipline, 65)));
        lead.Inventory.Weapon = escort.Inventory.Weapon = Weapon.Bow;
        var game = new HumanPrey(4, HumanMotion.Anchor(new(12, 0)), 6, AnimalSpecies.Doe);
        field.Prey = _ => [game];
        field.ResolvePrey = _ => game;
        Require(lead.WouldHunt(), "Armed tracker locates distant deer");
        game = game with { Position = HumanMotion.Anchor(new(2, 0)) };
        int damage = 0;
        field.StrikePrey = (_, _, power) =>
        {
            damage += power;
            field.Prey = _ => [];
            field.ResolvePrey = _ => null;
            return HuntResult.Captured;
        };
        escort.Village = lead.Village;
        lead.StartTrialHunt(game);
        Require(escort.Action == Kind.Accompany, "Hunter recruited a willing partner");
        for (int i = 0; i < 48; i++) { lead.Advance(1.0 / 30); escort.Advance(1.0 / 30); }
        Require(damage > lead.WeaponDamage && lead.Inventory.Food == 6 && escort.Inventory.Food == 0
            && field.PreyOpen(game.Id), $"Party hit={damage}, food={lead.Inventory.Food}/{escort.Inventory.Food}, open={field.PreyOpen(game.Id)}");
        GD.Print("Field surveys, cache recovery, inheritance and hunting party checks passed.");
    }
}

internal sealed partial class HumanAgent
{
    internal void KnowForSettlement(HumanAgent other)
    {
        RelationshipWith(other).Greetings = 2;
        other.RelationshipWith(this).Greetings = 2;
    }

    internal bool StartFieldTrip(Kind kind)
    {
        var search = Motion.Search();
        List<Plan> options = [];
        AddExpedition(options, search, Village);
        if (options.Find(p => p.Kind == kind) is not { } trip) return false;
        Start(trip, search);
        return Action == kind;
    }

    internal void StartTrialHunt(HumanPrey prey) =>
        Start(new(Kind.Hunt, HumanMotion.Cell(prey.Position), 1) { Prey = prey.Id }, Motion.Search());
}
#endif
