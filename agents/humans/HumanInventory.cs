using System;
using Kinfield.Simulation;

namespace Kinfield.People;

// Food is counted in whole meals from pickup through storage and sharing.
internal sealed record HumanFood(int Forage, int Crop, int Rabbit, int Chicken, double MealRelief, double HungerPerSecond)
{
    internal static readonly HumanFood Current = new(
        Forage: 2, Crop: 3, Rabbit: 2, Chicken: 5, MealRelief: 0.65, HungerPerSecond: 0.0095);

    internal int WeededCrop => Crop + 1;

    internal int Meat(AnimalSpecies species) => species switch
    {
        AnimalSpecies.Stag => 7,
        AnimalSpecies.Doe => 6,
        AnimalSpecies.Gazelle => 5,
        AnimalSpecies.Chicken => Chicken,
        AnimalSpecies.Cow or AnimalSpecies.Sheep or AnimalSpecies.Pig => 8,
        AnimalSpecies.MeadowBunny or AnimalSpecies.SnowBunny => Rabbit,
        _ => 0,
    };
}

internal sealed class HumanInventory(int foodCapacity = HumanInventory.BaseFood,
    int woodCapacity = HumanInventory.BaseWood, int stoneCapacity = HumanInventory.BaseStone)
{
    internal const int BaseFood = 8, BaseWood = 8, BaseStone = 3;
    internal int FoodCapacity { get; private set; } = foodCapacity;
    internal int WoodCapacity { get; private set; } = woodCapacity;
    internal int StoneCapacity { get; private set; } = stoneCapacity;
    internal int Food { get; private set; }
    internal int Wood { get; set; }
    internal int Stone { get; set; }
    [Historical(24)] internal Weapon Weapon;
    [Historical(24)] internal Pickaxe Pick;
    [Historical(24)] internal string Cargo;
    [Historical(24)] internal ForgeStock Forge;

    internal bool HasAxe { get; private set; }
    internal bool HasFoodSpace => CanStoreFood(1);
    internal bool CanStoreFood(int units) => units > 0 && units <= FoodCapacity - Food;
    internal bool HasWoodSpace(int amount) => Wood + amount <= WoodCapacity;
    internal bool CanCraft => !HasAxe && Wood >= 2 && Stone >= 3;
    internal const int ChopYield = 4;

    // A legacy save may carry more than the new limit. Keep its cargo.
    internal void SetBuild(int build)
    {
        FoodCapacity = BaseFood + 2 * build;
        WoodCapacity = BaseWood + 2 * build;
        StoneCapacity = BaseStone + Math.Max(0, build);
    }

    internal void CombineStorage(HumanInventory other, int reclaimedWood, int reclaimedStone)
    {
        if (other.Forge != null) (Forge ??= new()).Merge(other.Forge);
        Food += other.Food;
        Wood += other.Wood + reclaimedWood;
        Stone += other.Stone + reclaimedStone;
        FoodCapacity += other.FoodCapacity;
        WoodCapacity = Math.Max(Wood, WoodCapacity + other.WoodCapacity);
        StoneCapacity = Math.Max(Stone, StoneCapacity + other.StoneCapacity);
        other.Food = other.Wood = other.Stone = 0;
    }

    internal bool Craft()
    {
        if (!CanCraft)
            return false;
        Wood -= 2;
        Stone -= 3;
        HasAxe = true;
        return true;
    }

    internal bool StoreFood(int units)
    {
        if (!CanStoreFood(units))
            return false;
        Food += units;
        return true;
    }

    internal bool TakeMeal()
    {
        if (Food == 0)
            return false;
        Food--;
        return true;
    }

    internal int GiveFood(HumanInventory recipient, int reserve, int limit = 1)
    {
        int units = Math.Min(limit, Math.Min(Food - reserve, recipient.FoodCapacity - recipient.Food));
        if (recipient == this || !recipient.StoreFood(units))
            return 0;
        Food -= units;
        return units;
    }

    internal bool GiveWood(HumanInventory recipient, int amount)
    {
        if (recipient == this || amount <= 0 || Wood < amount || !recipient.HasWoodSpace(amount))
            return false;
        Wood -= amount;
        recipient.Wood += amount;
        return true;
    }

    internal bool GiveStone(HumanInventory recipient)
    {
        if (recipient == this || Stone <= 0 || recipient.Stone >= recipient.StoneCapacity)
            return false;
        Stone--;
        recipient.Stone++;
        return true;
    }
}
