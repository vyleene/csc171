#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Terrain;

namespace Kinfield.Simulation;

// World-owned population. Members, nests, and forage all use the same tile coordinates and clock.
internal sealed class GroundAnimalPopulation
{
    internal sealed record Egg(Vector2I Tile, double HatchAt, SpawnType Female, SpawnType Male, long Mother, long Father,
        LivestockPasture? Pasture);
    internal readonly record struct SpawnType(AnimalSpecies Species, GroundAnimalNavigation Navigation);
    internal sealed record HabitatMap(GroundAnimalNavigation Navigation, IReadOnlyList<Vector2I> Tiles);

    private readonly SimulationRandom _random;
    private readonly PopulationLedger? _ledger;
    private Func<Vector2I, bool> _hasForage;
    private Func<Vector2I, bool> _takeForage;
    private readonly List<AnimalMember<GroundAnimalBehavior>> _members = [];
    private readonly List<Egg> _eggs = [];
    private readonly List<GroundAnimalBehavior> _wildlife = [];
    private readonly Dictionary<AnimalSpecies, List<GroundAnimalBehavior>> _predatorsByPrey = [];
    private readonly List<Vector2> _threats = [];
    private readonly Dictionary<AnimalSpecies, int> _capacities = [];
    private readonly Dictionary<AnimalSpecies, int> _residents = [];
    private readonly Dictionary<AnimalSpecies, int> _pending = [];
    private Func<AnimalSpecies, bool> _canHunt;
    private readonly Dictionary<Vector2I, int> _forageTargets = [];
    private Func<Vector2I, int> _foragePenalty;
    private double _elapsed;

    internal GroundAnimalPopulation(string seed,
        Func<Vector2I, double, bool> hasForage, Func<Vector2I, double, bool> takeForage, PopulationLedger? ledger = null)
    {
        _random = new(unchecked((int)TerrainMath.TextSeed("farm-animals:" + seed)));
        _ledger = ledger;
        Bind(hasForage, takeForage);
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_hasForage), nameof(_takeForage), nameof(_canHunt), nameof(_foragePenalty))]
    internal void Bind(Func<Vector2I, double, bool> hasForage, Func<Vector2I, double, bool> takeForage)
    {
        _hasForage = tile => hasForage(tile, _elapsed);
        _takeForage = tile => takeForage(tile, _elapsed);
        _canHunt = HasHuntableStock;
        // A contested patch remains usable if alternatives require a long detour.
        _foragePenalty = tile => 6 * Math.Min(2, _forageTargets.GetValueOrDefault(tile));
    }

    internal IReadOnlyList<AnimalMember<GroundAnimalBehavior>> Members => _members;
    internal IReadOnlyList<Egg> Eggs => _eggs;
    internal HumanEnvironment? Humans { get; set; }
    internal bool HasForage(Vector2I tile) => _hasForage(tile);
    internal bool TryTakeForage(Vector2I tile) => _takeForage(tile);

    internal int SetHabitatCapacity(EntityProfile profile, int tiles)
    {
        var ecology = profile.Ecology;
        int capacity = tiles == 0 ? 0 : Math.Clamp(tiles / ecology.HabitatTilesPerAnimal,
            ecology.MinimumCapacity, ecology.MaxPopulation);
        _capacities[BreedingGroup(profile)] = capacity;
        return capacity;
    }

    private static AnimalSpecies BreedingGroup(EntityProfile profile) =>
        !profile.SeedsFounders && profile.MateSpecies is { } mate ? mate : profile.Species;

    private bool HasBreedingStock(AnimalSpecies species)
    {
        var group = BreedingGroup(EntityProfiles.Get(species));
        return !_capacities.TryGetValue(group, out int capacity)
            || _residents.GetValueOrDefault(group) > PreyReserve(capacity);
    }

    private bool HasHuntableStock(AnimalSpecies species)
    {
        var group = BreedingGroup(EntityProfiles.Get(species));
        if (!_capacities.TryGetValue(group, out int capacity))
            return true;
        int required = PreyReserve(capacity);
        if (_residents.GetValueOrDefault(group) <= required)
            return false;
        foreach (var member in _members)
            if (member.Agent.Pasture == null && member.Agent.Life.DeathCause == null
                && BreedingGroup(member.Agent.Profile) == group && --required < 0)
                return true;
        return false;
    }

    private static int PreyReserve(int capacity) => Math.Clamp(capacity / 3, 6, 9);

    internal bool TryAdopt(AnimalMember<GroundAnimalBehavior> member, LivestockPasture pasture)
    {
        var animal = member.Agent;
        if (animal.Pasture != null || animal.Life.DeathCause != null
            || !pasture.Wants(animal.Species, member.IsFemale))
            return false;
        var bounds = pasture.Bounds;
        for (int y = bounds.Position.Y; y < bounds.End.Y; y++)
            for (int x = bounds.Position.X; x < bounds.End.X; x++)
            {
                var tile = new Vector2I(x, y);
                if (IsOccupied(tile))
                    continue;
                animal.SetPasture(pasture, tile);
                pasture.Add(member);
                _residents[BreedingGroup(animal.Profile)]--;
                return true;
            }
        return false;
    }

    internal bool TryPlace(EntityProfile profile, Vector2I tile, GroundAnimalNavigation navigation)
    {
        if (IsOccupied(tile))
            return false;
        bool female = profile.Species != AnimalSpecies.Stag
            && (profile.Species == AnimalSpecies.Doe || _random.Next(2) == 0);
        Spawn(profile.Species, tile, female, navigation, EntryOrigin.Placement);
        return true;
    }

    internal void SeedProfile(EntityProfile profile, HabitatMap habitat, HabitatMap mateHabitat, int pairs = 1,
        bool staggerAges = false)
    {
        var mate = profile.MateSpecies ?? profile.Species;
        Vector2I? colony = null;
        var preySites = !staggerAges || profile.Hunt == null ? [] : _members.FindAll(member =>
            profile.Hunt.Prey.Contains(member.Agent.Species) && habitat.Navigation.IsInHabitat(member.Agent.Tile));
        for (int pair = 0; pair < pairs; pair++)
        {
            if (staggerAges && profile.Species == AnimalSpecies.BlackBear)
            {
                // Woodland omnivores need food in reach even before prey populations grow.
                int start = habitat.Tiles.Count == 0 ? 0 : _random.Next(habitat.Tiles.Count);
                colony = null;
                for (int i = 0; i < habitat.Tiles.Count; i++)
                {
                    var patch = habitat.Tiles[(start + i) % habitat.Tiles.Count];
                    if (!_hasForage(patch)) continue;
                    colony = patch;
                    break;
                }
            }
            else if (staggerAges && preySites.Count > 0)
            {
                int start = _random.Next(preySites.Count);
                colony = preySites[start].Agent.Tile;
                // Avoid placing every founding pair at the same prey colony.
                if (profile.Species == AnimalSpecies.Wolf && pair > 0)
                    for (int i = 0; i < preySites.Count; i++)
                    {
                        var candidate = preySites[(start + i) % preySites.Count].Agent.Tile;
                        if (_members.Exists(m => m.Agent.Species == profile.Species
                            && (m.Agent.Tile - candidate).LengthSquared() < 36 * 36)) continue;
                        colony = candidate;
                        break;
                    }
            }
            else if (pair % 2 == 0)
                colony = null;

            var placed = PlacePair(profile.Species, mate, habitat.Tiles, habitat.Navigation,
                mateHabitat.Navigation, staggerAges, colony);
            if (placed == null && colony != null)
                placed = PlacePair(profile.Species, mate, habitat.Tiles, habitat.Navigation,
                    mateHabitat.Navigation, staggerAges, null);
            if (placed is { } tile)
                colony = tile;
            else if (!ReferenceEquals(habitat, mateHabitat))
            {
                // Profiles with different habitats may not share adjacent tiles.
                PlaceSingle(profile.Species, habitat, isFemale: true, staggerAges);
                PlaceSingle(mate, mateHabitat, isFemale: false, staggerAges);
            }
        }
    }

    private void PlaceSingle(AnimalSpecies species, HabitatMap habitat, bool isFemale, bool staggerAges)
    {
        if (habitat.Tiles.Count == 0)
            return;
        int offset = _random.Next(habitat.Tiles.Count);
        for (int i = 0; i < habitat.Tiles.Count; i++)
        {
            var tile = habitat.Tiles[(i + offset) % habitat.Tiles.Count];
            if (IsOccupied(tile))
                continue;
            Spawn(species, tile, isFemale, habitat.Navigation, EntryOrigin.Founder, staggerAges: staggerAges);
            return;
        }
    }

    private Vector2I? PlacePair(AnimalSpecies female, AnimalSpecies male, IReadOnlyList<Vector2I> habitat,
        GroundAnimalNavigation navigation, GroundAnimalNavigation mateNavigation, bool staggerAges, Vector2I? colony)
    {
        if (habitat.Count == 0)
            return null;
        Span<Vector2I> neighbors = stackalloc Vector2I[8];
        // Start the breeding pair near one another without overlapping existing founders.
        int offset = _random.Next(habitat.Count);
        for (int i = 0; i < habitat.Count; i++)
        {
            var tile = habitat[(i + offset) % habitat.Count];
            if (colony is { } center && (tile - center).LengthSquared() is < 9 or > 81)
                continue;
            if (IsOccupied(tile))
                continue;
            foreach (var mate in neighbors[..mateNavigation.Neighbors(tile, neighbors, preferredOnly: true)])
            {
                if (IsOccupied(mate))
                    continue;
                Spawn(female, tile, isFemale: true, navigation, EntryOrigin.Founder, staggerAges: staggerAges);
                Spawn(male, mate, isFemale: false, mateNavigation, EntryOrigin.Founder, staggerAges: staggerAges);
                return tile;
            }
        }
        return null;
    }

    internal void Advance(double delta)
    {
        _elapsed += delta;
        TickMembers(delta);
        _members.RemoveAll(Retire);
        HatchEggs();
        BreedMembers();
    }

    private bool Retire(AnimalMember<GroundAnimalBehavior> member)
    {
        var animal = member.Agent;
        if (animal.Life.DeathCause is not { } cause)
            return false;
        if (animal.Pasture is { } pasture)
            pasture.Remove(member);
        else
            _residents[BreedingGroup(animal.Profile)]--;
        _ledger?.Die(member.Id, animal.DisplayName, cause.ToString(), _elapsed, animal.Tile,
            animal.Life.AgeSeconds, member.IsFemale);
        return true;
    }

    private void TickMembers(double delta)
    {
        _wildlife.Clear();
        _forageTargets.Clear();
        foreach (var predators in _predatorsByPrey.Values)
            predators.Clear();
        foreach (var member in _members)
        {
            var animal = member.Agent;
            if (animal.ForageDestination is { } goal)
                AddForageTarget(goal);
            if (animal.Pasture == null)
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
        foreach (var member in _members)
        {
            var animal = member.Agent;
            // Temporarily exclude the deciding animal, not animals already on the way.
            if (animal.ForageDestination is { } before && _forageTargets.TryGetValue(before, out int count))
            {
                if (count == 1)
                    _forageTargets.Remove(before);
                else
                    _forageTargets[before] = count - 1;
            }
            _threats.Clear();
            if (animal.Pasture == null && _predatorsByPrey.TryGetValue(animal.Species, out var predators)
                && HasBreedingStock(animal.Species))
            {
                // Read live positions in tick order; earlier animals may already have moved or died.
                foreach (var predator in predators)
                    if (predator.Life.DeathCause == null)
                        _threats.Add(predator.Position);
            }
            animal.TickWithWildlife(delta, _threats, _hasForage, _takeForage, _wildlife, canHunt: _canHunt,
                foragePenalty: _foragePenalty, humans: Humans);
            if (animal.Life.DeathCause == null && animal.ForageDestination is { } after)
                AddForageTarget(after);
        }

        void AddForageTarget(Vector2I tile) => _forageTargets[tile] = _forageTargets.GetValueOrDefault(tile) + 1;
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
                && (!egg.Male.Navigation.IsInHabitat(egg.Tile) || OffspringIsFemale(egg.Female.Species, egg.Pasture));
            var hatchling = female ? egg.Female : egg.Male;
            if (egg.Pasture is { } pasture)
                pasture.Pending--;
            else
                _pending[BreedingGroup(EntityProfiles.Get(hatchling.Species))]--;
            Spawn(hatchling.Species, egg.Tile, female, hatchling.Navigation, EntryOrigin.Hatch, egg.Mother, egg.Father,
                pasture: egg.Pasture);
        }
    }

    private void BreedMembers()
    {
        int countBeforeBreeding = _members.Count;
        for (int index = 0; index < countBeforeBreeding; index++)
        {
            var member = _members[index];
            var mother = member.Agent;
            var group = BreedingGroup(mother.Profile);
            if (mother.Pasture is { } pasture ? !pasture.HasRoom
                : _capacities.TryGetValue(group, out int capacity) && _residents[group] + _pending.GetValueOrDefault(group) >= capacity)
                continue;
            if (mother.TryBeginBreedingAttempt(member.IsFemale) && FindMate(mother) is { } mate)
            {
                // Small litters only when habitat capacity, food and free birth tiles allow it.
                int litter = mother.Species is AnimalSpecies.Wolf or AnimalSpecies.BlackBear
                    && mother.Hunger < 0.5 && mate.Agent.Hunger < 0.5 ? 2 : 1;
                for (int pup = 0; pup < litter; pup++)
                {
                    if (pup > 0 && _capacities.TryGetValue(group, out int cap) && _residents[group] >= cap) break;
                    if (!TryBreed(member, mate)) break;
                }
            }
        }
    }

    private AnimalMember<GroundAnimalBehavior>? FindMate(GroundAnimalBehavior mother)
    {
        var mateSpecies = mother.Profile.MateSpecies ?? mother.Species;
        double radius = mother.Life.MateRadiusInTiles;
        double radiusSquared = radius * radius;
        double nearestDistance = double.PositiveInfinity;
        AnimalMember<GroundAnimalBehavior>? nearest = null;
        foreach (var member in _members)
        {
            var mate = member.Agent;
            if (member.IsFemale || mate.Species != mateSpecies || mate.Pasture != mother.Pasture || !mate.CanBreed)
                continue;
            double distance = mother.Position.DistanceSquaredTo(mate.Position);
            if (distance < nearestDistance)
            {
                nearest = member;
                nearestDistance = distance;
            }
        }
        if (nearestDistance <= radiusSquared) return nearest;
        // Dispersed packs can seek each other, but still have to arrive and
        // meet all breeding conditions on a later attempt.
        if (nearest != null && nearestDistance <= 64 * 64
            && mother.Species is AnimalSpecies.Wolf or AnimalSpecies.Lion)
            mother.SeekMate(nearest.Agent.Tile);
        return null;
    }

    private bool TryBreed(AnimalMember<GroundAnimalBehavior> motherMember, AnimalMember<GroundAnimalBehavior> mateMember)
    {
        var mother = motherMember.Agent;
        var mate = mateMember.Agent;
        Span<Vector2I> neighbors = stackalloc Vector2I[8];
        bool? female = null;
        foreach (var tile in neighbors[..mother.Navigation.Neighbors(mother.Tile, neighbors, preferredOnly: true)])
        {
            if (IsOccupied(tile))
                continue;
            if (mother.Life.EggIncubationSeconds is { } incubation)
            {
                _eggs.Add(new(tile, _elapsed + incubation, new(mother.Species, mother.UnrestrictedTerrain),
                    new(mate.Species, mate.UnrestrictedTerrain), motherMember.Id, mateMember.Id, mother.Pasture));
                if (mother.Pasture is { } pasture)
                    pasture.Pending++;
                else
                {
                    var group = BreedingGroup(mother.Profile);
                    _pending[group] = _pending.GetValueOrDefault(group) + 1;
                }
            }
            else
            {
                female ??= OffspringIsFemale(mother.Species, mother.Pasture, mother);
                var parent = female.Value ? mother : mate;
                if (!parent.Navigation.IsInHabitat(tile))
                    continue;
                Spawn(parent.Species, tile, female.Value, parent.UnrestrictedTerrain, EntryOrigin.Birth, motherMember.Id, mateMember.Id,
                    pasture: mother.Pasture);
            }
            mother.Life.StartBreedingCooldown();
            mate.Life.StartBreedingCooldown();
            return true;
        }
        return false;
    }

    private bool OffspringIsFemale(AnimalSpecies species, LivestockPasture? pasture, GroundAnimalBehavior? mother = null)
    {
        var group = BreedingGroup(EntityProfiles.Get(species));
        int balance = 0;
        bool local = mother != null && species is AnimalSpecies.Wolf or AnimalSpecies.Lion;
        foreach (var member in _members)
            if (member.Agent.Pasture == pasture && BreedingGroup(member.Agent.Profile) == group
                && (!local || member.Agent.Position.DistanceSquaredTo(mother!.Position) <= 24 * 24))
                balance += member.IsFemale ? 1 : -1;
        if (local && balance != 0) return balance < 0;
        // Favor the less common sex after a skew develops; balanced populations still vary.
        return balance <= -2 || (balance < 2 && _random.Next(2) == 0);
    }

    private void Spawn(AnimalSpecies species, Vector2I tile, bool isFemale,
        GroundAnimalNavigation navigation, EntryOrigin origin, long mother = 0, long father = 0, bool staggerAges = false,
        LivestockPasture? pasture = null)
    {
        var profile = EntityProfiles.Get(species);
        var random = new SimulationRandom(_random.Next());
        double age = staggerAges ? profile.Life.MaturitySeconds + random.NextDouble() * profile.Life.LifespanSeconds * 0.40 : 0;
        bool placedPredator = origin == EntryOrigin.Placement && profile.Hunt != null;
        if (placedPredator) age = profile.Life.MaturitySeconds;
        var animal = new GroundAnimalBehavior(profile, tile, navigation, random, age)
            { PlacementReaction = placedPredator };
        if (staggerAges)
            animal.Life.DelayBreeding(8 + random.NextDouble() * 40);
        long id = _ledger?.Enter(animal.DisplayName, origin, _elapsed, tile, animal.Life.AgeSeconds, isFemale, mother, father) ?? 0;
        AnimalMember<GroundAnimalBehavior> member = new(animal, isFemale, origin is EntryOrigin.Birth or EntryOrigin.Hatch, id);
        if (pasture != null)
        {
            animal.SetPasture(pasture, tile);
            pasture.Add(member);
        }
        else
        {
            var group = BreedingGroup(profile);
            _residents[group] = _residents.GetValueOrDefault(group) + 1;
        }
        _members.Add(member);
    }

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
