using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Entities;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal enum Weapon { None, Spear, Sword, Bow }
internal enum Pickaxe { None, Stone, Copper, Iron, Diamond }

// Raw stock and finished goods belong to the settlement, never to the smith.
internal sealed class ForgeStock
{
    internal int Copper, Iron, Gold, Diamond;
    internal int CopperPicks, IronPicks, DiamondPicks, Swords;
    internal int Raw => Copper + Iron + Gold + Diamond;
    internal int StarterOre => Copper + Iron;

    internal void SpendStarterOre(int loads)
    {
        if (loads > StarterOre) throw new InvalidOperationException("Insufficient copper or iron.");
        // Keep iron for pickaxes when copper is available.
        int copper = Math.Min(Copper, loads);
        Copper -= copper;
        Iron -= loads - copper;
    }

    internal void Merge(ForgeStock other)
    {
        Copper += other.Copper;
        Iron += other.Iron;
        Gold += other.Gold;
        Diamond += other.Diamond;
        CopperPicks += other.CopperPicks;
        IronPicks += other.IronPicks;
        DiamondPicks += other.DiamondPicks;
        Swords += other.Swords;
    }

    internal void Deposit(string ore)
    {
        switch (ore)
        {
            case "Copper": Copper++; break;
            case "Iron": Iron++; break;
            case "Gold": Gold++; break;
            case "Diamond": Diamond++; break;
            default: throw new ArgumentException(nameof(ore));
        }
    }

    // Reserve the first iron for mining. A copper blade with gold fittings
    // is the alternative sword recipe when iron is scarce.
    internal bool Produce(bool commit)
    {
        if (Iron > 0 && IronPicks == 0)
        {
            if (commit) { Iron--; IronPicks++; }
        }
        else if (Diamond > 0 && DiamondPicks == 0)
        {
            if (commit) { Diamond--; DiamondPicks++; }
        }
        else if (Iron > 0 && Swords < 2)
        {
            if (commit) { Iron--; Swords++; }
        }
        else if (Gold > 0 && Copper > 0 && Swords < 2)
        {
            if (commit) { Gold--; Copper--; Swords++; }
        }
        else if (Copper > 0 && CopperPicks == 0)
        {
            if (commit) { Copper--; CopperPicks++; }
        }
        else return false;
        return true;
    }

    internal bool Equip(HumanInventory bag, bool miner, bool commit)
    {
        if (miner && bag.Pick >= Pickaxe.Iron && bag.Pick < Pickaxe.Diamond && DiamondPicks > 0)
        {
            if (commit) { DiamondPicks--; bag.Pick = Pickaxe.Diamond; }
        }
        else if (miner && bag.Pick >= Pickaxe.Stone && bag.Pick < Pickaxe.Iron && IronPicks > 0)
        {
            if (commit) { IronPicks--; bag.Pick = Pickaxe.Iron; }
        }
        else if (miner && bag.Pick == Pickaxe.Stone && CopperPicks > 0)
        {
            if (commit) { CopperPicks--; bag.Pick = Pickaxe.Copper; }
        }
        else if (Swords > 0 && bag.Weapon == Weapon.Spear)
        {
            if (commit) { Swords--; bag.Weapon = Weapon.Sword; }
        }
        else return false;
        return true;
    }
}

internal sealed partial class HumanAgent
{
    internal Vector2I? MiningSite => _active is { Plan.Kind: Kind.Mine } mine ? mine.Plan.Site : null;
    internal HumanClip ArmedClip => Inventory.Weapon switch
    {
        Weapon.Spear => HumanClip.Spear, Weapon.Sword => HumanClip.Sword,
        Weapon.Bow => HumanClip.Bow, _ => HumanClip.Fight,
    };
    internal HumanClip MiningClip => Inventory.Pick switch
    {
        Pickaxe.Copper => HumanClip.CopperPick, Pickaxe.Iron => HumanClip.IronPick,
        Pickaxe.Diamond => HumanClip.DiamondPick, _ => HumanClip.StonePick,
    };
    internal string GearDescription => Inventory == null ? "" :
        (Inventory.Weapon == Weapon.None ? "" : $"{Inventory.Weapon}. ") +
        (Inventory.Pick == Pickaxe.None ? "" : $"{Inventory.Pick} pickaxe. ") +
        (Inventory.Cargo == null ? "" : $"Carrying {Inventory.Cargo} ore. ");

    private int WeaponDamage => Attributes.StrikeDamage + (Inventory.Weapon switch
    {
        Weapon.Sword => 28, Weapon.Spear => 14, Weapon.Bow => 8, _ => 0,
    });

    internal static bool CanMine(Pickaxe pick, string ore) => ore switch
    {
        "Copper" or "Iron" => pick >= Pickaxe.Stone,
        "Gold" => pick >= Pickaxe.Copper,
        "Diamond" => pick >= Pickaxe.Iron,
        _ => false,
    };

    private (int Wood, int Stone, Weapon Weapon) Recipe => Job switch
    {
        HumanWork.Materials when Inventory.Pick == Pickaxe.None => (1, 2, Weapon.None),
        HumanWork.Foraging when Inventory.Weapon == Weapon.None && Attributes.Perception >= Attributes.Strength
            => (2, 0, Weapon.Bow),
        HumanWork.Materials or HumanWork.Foraging when Inventory.Weapon == Weapon.None => (1, 1, Weapon.Spear),
        _ => default,
    };

    private bool MakeGear(bool commit)
    {
        var recipe = Recipe;
        if (recipe == default || Inventory.Wood < recipe.Wood || Inventory.Stone < recipe.Stone) return false;
        if (commit)
        {
            Inventory.Wood -= recipe.Wood;
            Inventory.Stone -= recipe.Stone;
            if (recipe.Weapon == Weapon.None) Inventory.Pick = Pickaxe.Stone;
            else Inventory.Weapon = recipe.Weapon;
        }
        return true;
    }

    private void AddGear(List<Plan> options, HumanReachability search, HumanVillage group)
    {
        var stock = group.Shared.Forge;
        var forge = group.Smithy;
        bool ready = forge is { Complete: true };
        if (Inventory.Cargo != null)
        {
            var destination = ready ? forge.Access : group.NearestStorage(this);
            if (ready && !search.Within(48).Contains(destination))
                destination = group.NearestStorage(this);
            if (search.Within(48).Contains(destination))
                options.Add(new(Kind.DeliverOre, destination, 0.92, 0.6) { Group = group });
            return;
        }
        if (group.Specialization && Job == HumanWork.Blacksmith && ready && stock?.Produce(false) == true
            && group.WorkOpen(HumanWork.Blacksmith) && search.Within(48).Contains(forge.Access))
            options.Add(new(Kind.Forge, forge.Access, 0.86, 3) { Group = group, Work = HumanWork.Blacksmith });

        if (Job is not (HumanWork.Materials or HumanWork.Foraging)) return;
        bool miner = Job == HumanWork.Materials;
        if (MakeGear(false))
            options.Add(new(Kind.CraftGear, Motion.Tile, 0.88, 1.4) { Group = group });
        if (ready && stock?.Equip(Inventory, miner, false) == true && search.Within(48).Contains(forge.Access))
            options.Add(new(Kind.CollectGear, forge.Access, 0.94, 0.5) { Group = group });
        if (!group.Specialization || !miner || Inventory.Pick == Pickaxe.None || _world.OreAt == null
            || (stock?.Raw ?? 0) >= (ready ? 32 : 4) || !group.WorkOpen(HumanWork.Materials)
            || group.DistanceToStorage(this) > group.WorkRadius) return;

        foreach (var stand in search.Within(18))
        {
            if (Memory.IsBlocked(stand)) continue;
            foreach (var offset in Cardinal)
            {
                var site = stand + offset;
                if (!CanMine(Inventory.Pick, _world.OreAt(site)) || !_world.SiteOpen(site, this)) continue;
                options.Add(new(Kind.Mine, stand, group.Shortfall == Vector2I.Zero ? 0.58 : 0.24,
                    4.0 / (1 + 0.35 * ((int)Inventory.Pick - 1)))
                    { Site = site, Group = group, Work = HumanWork.Materials });
                return;
            }
        }
    }

    private bool CompleteGear(ActionState state)
    {
        var plan = state.Plan;
        if (Life.Stage != HumanStage.Adult || Village == null || Village != plan.Group || Motion.Tile != plan.Target)
            return false;
        var stock = Village.Shared.Forge;
        bool atForge = Village.Smithy is { Complete: true } shop && shop.Access == Motion.Tile;
        switch (plan.Kind)
        {
            case Kind.CraftGear: return MakeGear(true);
            case Kind.Mine:
                if (Job != HumanWork.Materials || Inventory.Cargo != null || plan.Site is not { } site
                    || !CanMine(Inventory.Pick, _world.OreAt(site))) return false;
                var ore = _world.TakeOre(site);
                if (string.IsNullOrEmpty(ore)) return false;
                Inventory.Cargo = ore;
                state.InventoryDelta = 1;
                return true;
            case Kind.DeliverOre:
                if (Inventory.Cargo == null || !(atForge || Village.IsStorage(Motion.Tile))) return false;
                (Village.Shared.Forge ??= new()).Deposit(Inventory.Cargo);
                Inventory.Cargo = null;
                return true;
            case Kind.Forge:
                return atForge && Job == HumanWork.Blacksmith && stock?.Produce(true) == true;
            case Kind.CollectGear:
                return atForge && (Job is HumanWork.Materials or HumanWork.Foraging)
                    && stock?.Equip(Inventory, Job == HumanWork.Materials, true) == true;
            default: return false;
        }
    }
}

