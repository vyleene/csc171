#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Entities;
using Kinfield.Terrain;

namespace Kinfield.Simulation;

// World-owned population. Members, nests, and forage all use the same tile coordinates and clock.
internal sealed class GroundAnimalPopulation
{
    internal sealed record Egg(Vector2I Tile, double HatchAt, SpawnType Female, SpawnType Male);
    internal readonly record struct SpawnType(AnimalSpecies Species, GroundAnimalNavigation Navigation);
    internal sealed record HabitatMap(GroundAnimalNavigation Navigation, IReadOnlyList<Vector2I> Tiles);

    private readonly Random _random;
    private readonly Func<Vector2I, bool> _hasForage;
    private readonly Func<Vector2I, bool> _takeForage;
    private readonly List<AnimalMember<GroundAnimalBehavior>> _members = [];
    private readonly List<Egg> _eggs = [];
    private readonly List<GroundAnimalBehavior> _wildlife = [];
    private readonly Dictionary<AnimalSpecies, List<GroundAnimalBehavior>> _predatorsByPrey = [];
    private readonly List<Vector2> _threats = [];
    private double _elapsed;

    internal GroundAnimalPopulation(string seed,
        Func<Vector2I, double, bool> hasForage, Func<Vector2I, double, bool> takeForage)
    {
        _random = new(unchecked((int)TerrainMath.TextSeed("farm-animals:" + seed)));
        _hasForage = tile => hasForage(tile, _elapsed);
        _takeForage = tile => takeForage(tile, _elapsed);
    }

    internal IReadOnlyList<AnimalMember<GroundAnimalBehavior>> Members => _members;
    internal IReadOnlyList<Egg> Eggs => _eggs;
    internal bool HasForage(Vector2I tile) => _hasForage(tile);
    internal bool TryTakeForage(Vector2I tile) => _takeForage(tile);

    internal bool TryPlace(EntityProfile profile, Vector2I tile, GroundAnimalNavigation navigation)
    {
        if (IsOccupied(tile))
            return false;
        bool female = profile.Species != AnimalSpecies.Stag
            && (profile.Species == AnimalSpecies.Doe || _random.Next(2) == 0);
        Spawn(profile.Species, tile, female, navigation, bornInWorld: false);
        return true;
    }

    internal void SeedProfile(EntityProfile profile, HabitatMap habitat, HabitatMap mateHabitat)
    {
        var mate = profile.MateSpecies ?? profile.Species;
        if (PlacePair(profile.Species, mate, habitat.Tiles, habitat.Navigation, mateHabitat.Navigation)
            || ReferenceEquals(habitat, mateHabitat))
            return;

        // Profiles with different habitats may not share adjacent tiles.
        PlaceSingle(profile.Species, habitat, isFemale: true);
        PlaceSingle(mate, mateHabitat, isFemale: false);
    }

    private void PlaceSingle(AnimalSpecies species, HabitatMap habitat, bool isFemale)
    {
        if (habitat.Tiles.Count == 0)
            return;
        int offset = _random.Next(habitat.Tiles.Count);
        for (int i = 0; i < habitat.Tiles.Count; i++)
        {
            var tile = habitat.Tiles[(i + offset) % habitat.Tiles.Count];
            if (IsOccupied(tile))
                continue;
            Spawn(species, tile, isFemale, habitat.Navigation, bornInWorld: false);
            return;
        }
    }

    private bool PlacePair(AnimalSpecies female, AnimalSpecies male, IReadOnlyList<Vector2I> habitat,
        GroundAnimalNavigation navigation, GroundAnimalNavigation mateNavigation)
    {
        if (habitat.Count == 0)
            return false;
        Span<Vector2I> neighbors = stackalloc Vector2I[8];
        // Start the breeding pair near one another without overlapping existing founders.
        int offset = _random.Next(habitat.Count);
        for (int i = 0; i < habitat.Count; i++)
        {
            var tile = habitat[(i + offset) % habitat.Count];
            if (IsOccupied(tile))
                continue;
            foreach (var mate in neighbors[..mateNavigation.Neighbors(tile, neighbors, preferredOnly: true)])
            {
                if (IsOccupied(mate))
                    continue;
                Spawn(female, tile, isFemale: true, navigation, bornInWorld: false);
                Spawn(male, mate, isFemale: false, mateNavigation, bornInWorld: false);
                return true;
            }
        }
        return false;
    }

    internal void Advance(double delta)
    {
        _elapsed += delta;
        TickMembers(delta);
        _members.RemoveAll(member => member.Agent.Life.DeathCause != null);
        HatchEggs();
        BreedMembers();
    }

    private void TickMembers(double delta)
    {
        _wildlife.Clear();
        foreach (var predators in _predatorsByPrey.Values)
            predators.Clear();
        foreach (var member in _members)
        {
            var animal = member.Agent;
            _wildlife.Add(animal);
            if (animal.Profile.Hunt is not { } hunt)
                continue;
            for (int index = 0; index < hunt.Prey.Count; index++)
            {
                var prey = hunt.Prey[index];
                if (!_predatorsByPrey.TryGetValue(prey, out var predators))
                    _predatorsByPrey.Add(prey, predators = []);
                // A repeated prey kind still contributes only one threat.
                if (predators.Count == 0 || predators[^1] != animal)
                    predators.Add(animal);
            }
        }
        foreach (var animal in _wildlife)
        {
            _threats.Clear();
            if (_predatorsByPrey.TryGetValue(animal.Species, out var predators))
            {
                // Read live positions in tick order; earlier animals may already have moved or died.
                foreach (var predator in predators)
                    if (predator.Life.DeathCause == null)
                        _threats.Add(predator.Position);
            }
            animal.TickWithWildlife(delta, _threats, _hasForage, _takeForage, _wildlife);
        }
    }

    private void HatchEggs()
    {
        for (int index = _eggs.Count - 1; index >= 0; index--)
        {
            var egg = _eggs[index];
            if (_elapsed < egg.HatchAt || IsOccupiedByAnimal(egg.Tile))
                continue;
            _eggs.RemoveAt(index);
            bool female = egg.Female.Navigation.IsInHabitat(egg.Tile)
                && (!egg.Male.Navigation.IsInHabitat(egg.Tile) || _random.Next(2) == 0);
            var hatchling = female ? egg.Female : egg.Male;
            Spawn(hatchling.Species, egg.Tile, female, hatchling.Navigation);
        }
    }

    private void BreedMembers()
    {
        int countBeforeBreeding = _members.Count;
        for (int index = 0; index < countBeforeBreeding; index++)
        {
            var member = _members[index];
            var mother = member.Agent;
            if (mother.TryBeginBreedingAttempt(member.IsFemale) && FindMate(mother) is { } mate)
                TryBreed(mother, mate);
        }
    }

    private GroundAnimalBehavior? FindMate(GroundAnimalBehavior mother)
    {
        var mateSpecies = mother.Profile.MateSpecies ?? mother.Species;
        double radius = mother.Life.MateRadiusInTiles;
        double radiusSquared = radius * radius;
        double nearestDistance = double.PositiveInfinity;
        GroundAnimalBehavior? nearest = null;
        foreach (var member in _members)
        {
            var mate = member.Agent;
            if (member.IsFemale || mate.Species != mateSpecies || !mate.CanBreed)
                continue;
            double distance = mother.Position.DistanceSquaredTo(mate.Position);
            if (distance <= radiusSquared && distance < nearestDistance)
            {
                nearest = mate;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    private void TryBreed(GroundAnimalBehavior mother, GroundAnimalBehavior mate)
    {
        Span<Vector2I> neighbors = stackalloc Vector2I[8];
        bool? female = null;
        foreach (var tile in neighbors[..mother.Navigation.Neighbors(mother.Tile, neighbors, preferredOnly: true)])
        {
            if (IsOccupied(tile))
                continue;
            if (mother.Life.EggIncubationSeconds is { } incubation)
                _eggs.Add(new(tile, _elapsed + incubation, new(mother.Species, mother.Navigation), new(mate.Species, mate.Navigation)));
            else
            {
                female ??= _random.Next(2) == 0;
                var parent = female.Value ? mother : mate;
                if (!parent.Navigation.IsInHabitat(tile))
                    continue;
                Spawn(parent.Species, tile, female.Value, parent.Navigation);
            }
            mother.Life.StartBreedingCooldown();
            mate.Life.StartBreedingCooldown();
            return;
        }
    }

    private void Spawn(AnimalSpecies species, Vector2I tile, bool isFemale,
        GroundAnimalNavigation navigation, bool bornInWorld = true) =>
        _members.Add(new(new GroundAnimalBehavior(species, tile, navigation, new Random(_random.Next())), isFemale, bornInWorld));

    internal bool IsOccupied(Vector2I tile)
    {
        if (IsOccupiedByAnimal(tile))
            return true;
        foreach (var egg in _eggs)
            if (egg.Tile == tile)
                return true;
        return false;
    }

    private bool IsOccupiedByAnimal(Vector2I tile)
    {
        foreach (var member in _members)
        {
            var animal = member.Agent;
            if (animal.Tile == tile || animal.StepTarget == tile)
                return true;
        }
        return false;
    }
}
