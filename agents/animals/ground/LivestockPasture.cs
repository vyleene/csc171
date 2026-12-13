using System.Collections.Generic;
using Godot;
using Kinfield.Entities;
using Kinfield.People;

namespace Kinfield.Simulation;

internal sealed class LivestockPasture
{
    private const int Side = 3;
    private const int Capacity = 5;
    private const double FeedAt = 0.70;
    private readonly List<AnimalMember<GroundAnimalBehavior>> _stock = [];

    internal LivestockPasture(Vector2I center)
    {
        Center = center;
        Navigation = new(Bounds.HasPoint, Bounds.HasPoint);
    }

    internal Vector2I Center { get; }
    internal Rect2I Bounds => AreaAt(Center);
    internal GroundAnimalNavigation Navigation { get; }
    internal int Pending { get; set; }
    internal bool HasRoom => _stock.Count + Pending < Capacity;
    internal AnimalSpecies? Species { get; private set; }

    internal static Rect2I AreaAt(Vector2I center) => new(center - Vector2I.One, new Vector2I(Side, Side));

    internal static bool Supports(AnimalSpecies species) =>
        species is AnimalSpecies.Cow or AnimalSpecies.Sheep or AnimalSpecies.Pig or AnimalSpecies.Chicken;

    internal bool Wants(AnimalSpecies species, bool female)
    {
        if (!HasRoom || !Supports(species) || (Species != null && Species != species))
            return false;
        return !_stock.Exists(member => member.IsFemale == female && member.Agent.Life.DeathCause == null);
    }

    internal void Add(AnimalMember<GroundAnimalBehavior> member)
    {
        Species = member.Agent.Species;
        member.Agent.IsProducer = member.IsFemale && Species is AnimalSpecies.Chicken or AnimalSpecies.Cow;
        _stock.Add(member);
    }

    internal void Remove(AnimalMember<GroundAnimalBehavior> member)
    {
        _stock.Remove(member);
        member.Agent.IsProducer = false;
        if (_stock.Count == 0 && Pending == 0)
            Species = null;
    }

    // Food eggs are separate from the breeding population's pending hatchlings.
    internal bool CanCollect(HumanInventory inventory) =>
        inventory.CanStoreFood(Species == AnimalSpecies.Cow ? 3 : 2)
        && _stock.Exists(member => member.Agent.HasProduce && member.Agent.Life.DeathCause == null);

    internal int Collect(HumanInventory inventory)
    {
        foreach (var member in _stock)
            if (member.Agent.CollectProduce(inventory) is > 0 and var units) return units;
        return 0;
    }

    internal bool NeedsFeed => _stock.Exists(member =>
        member.Agent.Life.DeathCause == null && member.Agent.Hunger >= FeedAt);

    internal bool Feed(HumanInventory inventory)
    {
        if (!NeedsFeed || !inventory.TakeMeal())
            return false;
        foreach (var member in _stock)
            if (member.Agent.Life.DeathCause == null && member.Agent.Hunger >= FeedAt)
                member.Agent.Feed(0.45);
        return true;
    }

    private GroundAnimalBehavior Harvestable()
    {
        bool male = false;
        bool female = false;
        foreach (var member in _stock)
        {
            var animal = member.Agent;
            if (!animal.Life.IsMature || animal.Life.DeathCause != null)
                continue;
            if (member.IsFemale ? female : male)
                return animal;
            if (member.IsFemale)
                female = true;
            else
                male = true;
        }
        return null;
    }

    internal bool CanHarvest(HumanInventory inventory) =>
        Harvestable() is { } animal && inventory.CanStoreFood(HumanEntityProfile.HuntFood(animal.Species));

    internal int Harvest(HumanInventory inventory)
    {
        if (Harvestable() is not { } animal)
            return 0;
        int amount = HumanEntityProfile.HuntFood(animal.Species);
        if (!inventory.StoreFood(amount))
            return 0;
        animal.Life.MarkLivestockHarvest();
        return amount;
    }
}
