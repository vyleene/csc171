using System.Collections.Generic;

namespace Kinfield.People;

internal sealed class HumanInventory(int foodCapacity = 3, int woodCapacity = 8, int stoneCapacity = 3)
{
    private readonly OrderedDictionary<string, int> _food = new();

    internal int FoodCapacity => foodCapacity;
    internal int WoodCapacity => woodCapacity;
    internal int StoneCapacity => stoneCapacity;
    internal int Food { get; private set; }
    internal int Wood { get; set; }
    internal int Stone { get; set; }
    internal bool HasAxe { get; private set; }
    internal bool HasFoodSpace => Food < FoodCapacity;
    internal bool HasWoodSpace(int amount) => Wood + amount <= WoodCapacity;
    internal bool CanCraft => !HasAxe && Wood >= 2 && Stone >= 3;
    internal const int ChopYield = 4;

    internal bool Craft()
    {
        if (!CanCraft)
            return false;
        Wood -= 2;
        Stone -= 3;
        HasAxe = true;
        return true;
    }

    internal bool Store(string kind)
    {
        if (string.IsNullOrEmpty(kind) || !HasFoodSpace)
            return false;
        _food[kind] = _food.GetValueOrDefault(kind) + 1;
        Food++;
        return true;
    }

    internal bool TakeMeal() => TakeFood() is not null;

    private string TakeFood()
    {
        if (Food == 0)
            return null;
        var (kind, count) = _food.GetAt(0);
        if (count == 1)
            _food.RemoveAt(0);
        else
            _food[kind] = count - 1;
        Food--;
        return kind;
    }

    internal bool GiveFood(HumanInventory recipient, int reserve) =>
        recipient != this && Food > reserve && recipient.HasFoodSpace && recipient.Store(TakeFood());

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
