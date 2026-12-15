using System.Linq;
using Godot.Collections;
using Kinfield.People;

namespace Kinfield.Chunks;

public sealed partial class WorldChunks
{
    private const int MealsPerDelivery = 5;
    private int _suppliesUsed;

    // Founders bring one crate. Each generation earns another, even after
    // the four-generation goal. Placing more settlers never awards crates.
    private int Crates => 1 + _humans.Environment.DeepestGeneration - _suppliesUsed;

    public Dictionary JourneyProgress() => new()
    {
        ["generations"] = _humans.Environment.DeepestGeneration + 1,
        ["crates"] = Crates,
        ["meals"] = MealsPerDelivery,
    };

    public int SendSupplies()
    {
        if (_humans == null || Crates <= 0) return 0;
        // Stable roster order breaks ties, including during save replay.
        var recipients = _humans.Environment.Humans
            .Where(h => h.Death == HumanDeath.None && h.Inventory.HasFoodSpace)
            .OrderByDescending(h => h.Needs.Hunger)
            .Take(MealsPerDelivery);
        int delivered = 0;
        foreach (var person in recipients)
            if (person.Inventory.StoreFood(1)) delivered++;
        if (delivered == 0) return 0;
        _suppliesUsed++;
        _actions.Add(new(_tick, ActionKind.SendSupplies));
        return delivered;
    }
}
