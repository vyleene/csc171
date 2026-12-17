using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Regions;
using Kinfield.Simulation;
using Kinfield.Terrain;
using static Kinfield.Terrain.TerrainGrid;

namespace Kinfield.Entities;

// A generation owns its populations, terrain queries, and shared forage.
public sealed partial class WorldAnimals : RefCounted
{
    private readonly TerrainKernel _terrain;
    private readonly VegetationKernel _vegetation;
    [NonSerialized] private readonly AnimalRenderState _renderState = new();
    private readonly Dictionary<Habitat, GroundAnimalNavigation> _navigation = [];
    private readonly Dictionary<(AnimalSpecies, Vector2I), List<Vector2I>> _birdPerches = [];

    internal WorldAnimals() { }

    internal void Bind()
    {
        Ground.Bind(_vegetation.HasForage, _vegetation.TryTakeForage);
        foreach (var (habitats, navigation) in _navigation)
            navigation.Bind(IsWalkable, cell => (habitats & (Habitat)(1 << _terrain.RegionTypeAt(cell))) != 0);
        foreach (var member in Ground.Members)
            member.Agent.BindNavigation();
        foreach (var member in Flying.Members)
            member.Agent.Bind(Flying);
    }

    internal WorldAnimals(string seed, TerrainKernel terrain, VegetationKernel vegetation, PopulationLedger ledger)
    {
        _terrain = terrain;
        _vegetation = vegetation;
        Ground = new(seed, vegetation.HasForage, vegetation.TryTakeForage, ledger);
        Flying = new(seed, ledger);
        SeedGround(initial: true);
        SeedFlying(initial: true);
    }

    internal GroundAnimalPopulation Ground { get; }
    internal FlyingAnimalPopulation Flying { get; }

    public void Advance(double delta)
    {
        Ground.Advance(delta);
        Flying.Advance(delta);
    }

    public Godot.Collections.Dictionary GetGroundRenderState() => _renderState.Ground(Ground);
    public Godot.Collections.Dictionary GetFlyingRenderState() => _renderState.Flying(Flying);
    public Godot.Collections.Dictionary GetEggRenderState() => _renderState.Eggs(Ground, Flying);

    internal bool IsWalkable(Vector2I cell)
    {
        // RegionTypeAt treats positions outside the grid as deep ocean.
        var region = (RegionType)_terrain.RegionTypeAt(cell);
        return (region is RegionType.Forest or RegionType.Savanna or RegionType.Tundra or RegionType.BirchWoods
            or RegionType.Beach) && !_vegetation.BlocksGroundTravel(cell);
    }

    internal bool IsPreferredHabitat(AnimalSpecies species, Vector2I cell) =>
        EntityProfiles.Get(species).Prefers((RegionType)_terrain.RegionTypeAt(cell));

    internal void RemovePerch(Vector2I cell)
    {
        var chunk = FloorCell((Vector2)cell / ChunkSize);
        foreach (var profile in EntityProfiles.WorldProfiles)
            if (_birdPerches.TryGetValue((profile.Species, chunk), out var perches))
                perches.Remove(cell);
    }

    internal void RestorePerch(Vector2I cell)
    {
        var chunk = FloorCell((Vector2)cell / ChunkSize);
        var region = (RegionType)_terrain.RegionTypeAt(cell);
        foreach (var profile in EntityProfiles.WorldProfiles)
        {
            if (profile.Flight == null || !profile.Prefers(region)) continue;
            var key = (profile.Species, chunk);
            if (!_birdPerches.TryGetValue(key, out var perches))
                _birdPerches[key] = perches = [];
            if (!perches.Contains(cell)) perches.Add(cell);
        }
    }

    internal bool HasFreePerch(EntityProfile profile, Vector2I cell) =>
        _birdPerches.TryGetValue((profile.Species, FloorCell((Vector2)cell / ChunkSize)), out var perches)
        && perches.Contains(cell) && !Flying.IsOccupied(cell);

    internal bool TryPlace(EntityProfile profile, Vector2I cell, bool humanOccupied)
    {
        if (profile.Flight != null)
        {
            var key = (profile.Species, FloorCell((Vector2)cell / ChunkSize));
            return _birdPerches.TryGetValue(key, out var perches) && perches.Contains(cell)
                && Flying.TryPlace(profile, cell, perches);
        }
        return !humanOccupied && IsWalkable(cell) && Ground.TryPlace(profile, cell, NavigationFor(profile));
    }

    private GroundAnimalNavigation NavigationFor(EntityProfile profile)
    {
        if (!_navigation.TryGetValue(profile.Habitats, out var navigation))
        {
            navigation = new(IsWalkable, cell => profile.Prefers((RegionType)_terrain.RegionTypeAt(cell)));
            _navigation.Add(profile.Habitats, navigation);
        }
        return navigation;
    }

    internal void SeedGround(int rounds = 1, bool initial = false)
    {
        List<(Vector2I Tile, RegionType Region)> walkable = [];
        var grid = _terrain.Grid;
        var regions = _terrain.RegionTypes;
        for (int index = 0; index < grid.CellCount; index++)
        {
            var tile = grid.CellAt(index);
            if (IsWalkable(tile))
                walkable.Add((tile, (RegionType)regions[index]));
        }

        Dictionary<Habitat, GroundAnimalPopulation.HabitatMap> maps = [];
        var profiles = EntityProfiles.WorldProfiles.OrderBy(profile => profile.Hunt != null).ToArray();
        for (int round = 0; round < rounds; round++)
        {
            // Establish prey colonies before predators seek hunting grounds.
            foreach (var profile in profiles)
            {
                if (!profile.SeedsFounders || profile.Flight != null)
                    continue;
                var mate = profile.MateSpecies is { } species ? EntityProfiles.Get(species) : profile;
                var habitat = HabitatFor(profile);
                int pairs = 1;
                if (initial)
                {
                    int capacity = Ground.SetHabitatCapacity(profile, habitat.Tiles.Count);
                    pairs = Math.Clamp(capacity / 4, 1, profile.Ecology.FounderPairs);
                }
                Ground.SeedProfile(profile, habitat, HabitatFor(mate), pairs, staggerAges: initial);
            }
        }

        GroundAnimalPopulation.HabitatMap HabitatFor(EntityProfile profile)
        {
            if (maps.TryGetValue(profile.Habitats, out var existing))
                return existing;

            var navigation = NavigationFor(profile);
            List<Vector2I> tiles = [];
            foreach (var (tile, region) in walkable)
                if (profile.Prefers(region))
                    tiles.Add(tile);
            var map = new GroundAnimalPopulation.HabitatMap(navigation, tiles);
            maps.Add(profile.Habitats, map);
            return map;
        }
    }

    internal void SeedFlying(int rounds = 1, bool initial = false)
    {
        var grid = _terrain.Grid;
        var regions = _terrain.RegionTypes;
        foreach (var profile in EntityProfiles.WorldProfiles)
        {
            if (profile.Flight == null || !profile.SeedsFounders)
                continue;
            Dictionary<Vector2I, List<Vector2I>> perches = [];
            for (int index = 0; index < grid.CellCount; index++)
            {
                if (!_vegetation.HasTreeAtIndex(index) || !profile.Prefers((RegionType)regions[index]))
                    continue;
                var tile = grid.CellAt(index);
                var chunk = FloorCell((Vector2)tile / ChunkSize);
                if (!perches.TryGetValue(chunk, out var trees))
                    perches[chunk] = trees = [];
                trees.Add(tile);
            }
            var habitats = new IReadOnlyList<Vector2I>[perches.Count];
            int habitat = 0;
            foreach (var (chunk, trees) in perches)
            {
                var key = (profile.Species, chunk);
                _birdPerches.TryAdd(key, trees);
                habitats[habitat++] = _birdPerches[key];
            }
            for (int round = 0; round < rounds; round++)
                Flying.Seed(profile, habitats, initial ? Math.Clamp(habitats.Length / 5, 1, 4) : 1, staggerAges: initial);
        }
    }
}
