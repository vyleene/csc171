using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Terrain;
using Profile = Godot.Collections.Dictionary;
using Rng = Godot.RandomNumberGenerator;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Regions;

internal sealed partial class VegetationKernel
{
    private const byte Tree = 1;
    private const byte Brush = 2;
    private const byte Stone = 8;
    private const byte Wood = 16;
    private const int ScatterSide = 5;

    private sealed class Region(int regionType, int size)
    {
        internal int RegionType { get; } = regionType;
        internal int Size { get; } = size;
        internal string Id = "";
        internal int Number;
        internal int Trees;
        internal int Plants;
        internal int Stones;
    }

    private readonly record struct Candidate(int Cell, float Score);
    private readonly record struct PlacementSettings(
        float GrassDensityMin, float GrassDensityMax, double DecorChance, int FallenWoodChance);
    private byte[] _placements = [];
    private byte[] _removed = [];
    private int[] _regionIds = [];
    private readonly List<Region> _regions = [];
    private FastNoiseLite _patches = null!;
    private TerrainKernel _terrain = null!;
    private TerrainGrid _grid = null!;
    private string _seed = "";
    private Profile[] _profiles = [];
    private PlacementSettings[] _placementSettings = [];
    private double _autumnPatchThreshold;

    internal void Initialize(string seed, TerrainKernel terrain, Godot.Collections.Array<Profile> profiles)
    {
        _seed = seed;
        _terrain = terrain;
        _grid = terrain.Grid;
        _profiles = profiles.ToArray();
        _placementSettings = Array.ConvertAll(_profiles, profile => new PlacementSettings(
            profile["GRASS_DENSITY_MIN"].AsSingle(),
            profile["GRASS_DENSITY_MAX"].AsSingle(),
            profile["GROUND_DECOR_CHANCE"].AsDouble(),
            profile["FALLEN_WOOD_CHANCE"].AsInt32()));
        _autumnPatchThreshold = _profiles[(int)RegionType.Plains]["AUTUMN_PATCH_THRESHOLD"].AsDouble();
        _patches?.Dispose();
        _patches = new FastNoiseLite
        {
            Seed = unchecked((int)TextSeed("vegetation:" + seed)),
            Frequency = 0.039f,
            FractalOctaves = 2,
        };
        _placements = new byte[_grid.CellCount];
        _removed = new byte[_grid.CellCount];
        _regionIds = new int[_grid.CellCount];
        _regions.Clear();
        ResetResources();
        PlanRegions();
        EnsureSpawnAccess();
        PlanResources();
    }

    internal int RegionIdAt(Vector2I cell) => _grid.Bounds.HasPoint(cell) ? _regionIds[_grid.Index(cell)] : 0;

    internal Variant RegionAt(Vector2I cell)
    {
        int id = RegionIdAt(cell);
        if (id == 0)
            return default;
        var region = _regions[id - 1];
        return new Profile
        {
            ["id"] = region.Id,
            ["region_type"] = region.RegionType,
            ["tile_count"] = region.Size,
            ["tree_count"] = region.Trees,
            ["plant_count"] = region.Plants,
            ["stone_count"] = region.Stones,
        };
    }

    internal bool HasTreeAt(Vector2I cell) => HasProp(cell, Tree);
    internal bool HasTreeAtIndex(int index) => HasPropAtIndex(index, Tree);
    internal bool HasStoneAt(Vector2I cell) => HasProp(cell, Stone);
    internal bool HasWoodAt(Vector2I cell) => HasProp(cell, Wood);
    internal bool TakeWood(Vector2I cell) => RemoveProp(cell, Wood);
    internal bool ClearBrush(Vector2I cell) => RemoveProp(cell, Brush);

    internal bool TakeStone(Vector2I cell)
    {
        if (!RemoveProp(cell, Stone))
            return false;
        _regions[RegionIdAt(cell) - 1].Stones--;
        return true;
    }

    internal bool FellTree(Vector2I cell)
    {
        if (!RemoveProp(cell, Tree))
            return false;
        _regions[RegionIdAt(cell) - 1].Trees--;
        return true;
    }

    private bool HasProp(Vector2I cell, byte kind)
    {
        if (!_grid.Bounds.HasPoint(cell))
            return false;
        int index = _grid.Index(cell);
        return HasPropAtIndex(index, kind);
    }

    private bool HasPropAtIndex(int index, byte kind) => (_placements[index] & ~_removed[index] & kind) != 0;

    private bool RemoveProp(Vector2I cell, byte kind)
    {
        if (!HasProp(cell, kind))
            return false;
        _removed[_grid.Index(cell)] |= kind;
        return true;
    }

    private void PlanRegions()
    {
        var regionTypes = _terrain.RegionTypes;
        int stride = _grid.Size.X + 1;
        var seaPrefix = new int[stride * (_grid.Size.Y + 1)];
        for (int y = 0; y < _grid.Size.Y; y++)
        {
            int seaInRow = 0;
            for (int x = 0; x < _grid.Size.X; x++)
            {
                int index = y * _grid.Size.X + x;
                if (IsSeawater(regionTypes[index]))
                    seaInRow++;
                seaPrefix[(y + 1) * stride + x + 1] = seaPrefix[y * stride + x + 1] + seaInRow;
            }
        }

        for (int index = 0; index < _grid.CellCount; index++)
        {
            int regionType = regionTypes[index];
            if (_regionIds[index] != 0 || !IsVegetatedLand(regionType))
                continue;
            var cells = CollectRegion(index, regionTypes, _regions.Count + 1);
            var region = new Region(regionType, cells.Count);
            _regions.Add(region);
            PlanRegionProps(region, cells, seaPrefix);
        }

        var numbers = new int[_profiles.Length];
        // Larger regions come first, retaining scan order for ties.
        foreach (var region in _regions.OrderByDescending(region => region.Size))
        {
            var profile = _profiles[region.RegionType];
            string name = profile["REGION_NAME"].AsString();
            region.Number = ++numbers[region.RegionType];
            region.Id = $"regions_{name}_{region.Number}";
        }
    }

    private List<int> CollectRegion(int start, ReadOnlySpan<byte> regionTypes, int regionId)
    {
        List<int> cells = [start];
        _regionIds[start] = regionId;
        for (int cursor = 0; cursor < cells.Count; cursor++)
        {
            // Land has an ocean perimeter, so none of these offsets leave the map.
            foreach (int offset in _grid.CardinalIndexOffsets)
            {
                int neighbor = cells[cursor] + offset;
                if (_regionIds[neighbor] == 0 && regionTypes[neighbor] == regionTypes[start])
                {
                    _regionIds[neighbor] = regionId;
                    cells.Add(neighbor);
                }
            }
        }
        return cells;
    }

    private void PlanRegionProps(Region region, List<int> cells, int[] seaPrefix)
    {
        var profile = _profiles[region.RegionType];
        using var rng = new Rng { Seed = SeedHash(new Vector2I(_patches.Seed, cells[0])) };
        switch (profile["VEGETATION_PLAN"].AsString())
        {
            case "beach":
                region.Trees = PlanPalms(cells, profile, rng);
                break;
            case "desert":
                region.Plants = Scatter(cells, seaPrefix, rng, profile["DESERT_PLANT_SHARE"].AsDouble(), Brush);
                break;
            case "woodland":
                PlanWoodland(region, cells, seaPrefix, rng, profile);
                break;
        }
    }

    private int PlanPalms(List<int> cells, Profile profile, Rng rng)
    {
        List<Candidate> candidates = [];
        foreach (int index in cells)
        {
            var cell = _grid.CellAt(index);
            if (TouchesWater(cell))
                continue;
            candidates.Add(new Candidate(index, rng.Randf()));
        }
        int target = Round(candidates.Count * profile["PALM_SHARE"].AsDouble());
        PlaceHighestScores(candidates, target, Tree);
        return target;
    }

    private void PlanWoodland(Region region, List<int> cells, int[] seaPrefix, Rng rng, Profile profile)
    {
        region.Trees = Scatter(cells, seaPrefix, rng, profile["TREE_SHARE"].AsDouble(), Tree);
        float bushDensityMin = profile["BUSH_DENSITY_MIN"].AsSingle();
        float bushDensityMax = profile["BUSH_DENSITY_MAX"].AsSingle();
        double rockMultiplier = profile["ROCK_CHANCE_MULTIPLIER"].AsDouble();
        double minExposure = profile["MIN_ROCK_EXPOSURE"].AsDouble();
        foreach (int index in cells)
        {
            var cell = _grid.CellAt(index);
            if (_placements[index] == 0 && RollStone(cell, rng, rockMultiplier, minExposure))
            {
                _placements[index] = Stone;
                region.Stones++;
                continue;
            }
            bool hasTree = (_placements[index] & Tree) != 0;
            if (rng.Randf() < Lerp(bushDensityMin, bushDensityMax, WoodlandCover(cell)) * (hasTree ? 0.62 : 1))
            {
                _placements[index] |= Brush;
                region.Plants++;
            }
        }
    }

    private int Scatter(List<int> cells, int[] seaPrefix, Rng rng, double share, byte kind)
    {
        Dictionary<Vector2I, List<Candidate>> patches = [];
        int eligible = 0;
        foreach (int index in cells)
        {
            var local = new Vector2I(index % _grid.Size.X, index / _grid.Size.X);
            bool woodland = kind == Tree;
            if (woodland && SeawaterNear(local, 1, seaPrefix))
                continue;
            var patch = local / ScatterSide;
            if (!patches.TryGetValue(patch, out var pool))
            {
                pool = [];
                patches.Add(patch, pool);
            }
            double score = rng.Randf();
            if (woodland)
            {
                if (!SeawaterNear(local, 6, seaPrefix))
                    score += 0.18;
                score += 0.55 * WoodlandCover((Vector2)local * 3f);
            }
            pool.Add(new Candidate(index, (float)score));
            eligible++;
        }

        int target = Math.Min(Round(cells.Count * share), eligible);
        int scanned = 0;
        int placed = 0;
        foreach (var pool in patches.Values)
        {
            scanned += pool.Count;
            // Cumulative rounding preserves the total quota across patches.
            int budget = Round((double)scanned * target / eligible) - placed;
            PlaceHighestScores(pool, budget, kind);
            placed += budget;
        }
        return placed;
    }

    private void PlaceHighestScores(List<Candidate> candidates, int count, byte kind)
    {
        if (count == 0)
            return;
        foreach (var candidate in candidates.OrderByDescending(candidate => candidate.Score).Take(count))
            _placements[candidate.Cell] = kind;
    }

    private bool SeawaterNear(Vector2I local, int setback, int[] prefix)
    {
        var first = (local - Vector2I.One * setback).Max(Vector2I.Zero);
        var end = (local + Vector2I.One * (setback + 1)).Min(_grid.Size);
        int top = first.Y * (_grid.Size.X + 1);
        int bottom = end.Y * (_grid.Size.X + 1);
        return prefix[bottom + end.X] - prefix[bottom + first.X] > prefix[top + end.X] - prefix[top + first.X];
    }

    private bool TouchesWater(Vector2I cell)
    {
        for (int y = -1; y <= 1; y++)
        {
            for (int x = -1; x <= 1; x++)
            {
                int regionType = _terrain.RegionTypeAt(cell + new Vector2I(x, y));
                if (IsSeawater(regionType))
                    return true;
            }
        }
        return false;
    }

    private bool IsVegetatedLand(int regionType) => TerrainKernel.IsInland(regionType) || regionType == (int)RegionType.Beach;
    private static bool IsSeawater(int regionType) => regionType is (int)RegionType.Coast or (int)RegionType.Ocean or (int)RegionType.DeepOcean;
    private double WoodlandCover(Vector2 point) => SmoothStep(-0.24, 0.26, _patches.GetNoise2Dv(point));

    private bool RollStone(Vector2I cell, Rng rng, double multiplier, double minExposure)
    {
        double roll = rng.Randf() / multiplier;
        if (roll >= 0.10)
            return false;
        double scree = SmoothStep(0.08, 0.49, _patches.GetNoise2Dv((Vector2)cell * 1.2f + new Vector2(-197, 311)));
        double exposure = Math.Max(SmoothStep(0.09, 0.33, _terrain.UplandHeight(cell)), minExposure);
        return roll < 0.009 + Math.Max(scree * 0.058, exposure * (0.05 + scree * 0.04));
    }

    private void EnsureSpawnAccess()
    {
        HashSet<int> openLand = [];
        Dictionary<int, Vector2I> blockedLand = [];
        for (int index = 0; index < _grid.CellCount; index++)
        {
            var cell = _grid.CellAt(index);
            int regionType = _terrain.RegionTypeAt(cell);
            if (TerrainKernel.IsInland(regionType))
            {
                if (HasTreeAt(cell))
                    blockedLand[regionType] = cell;
                else
                    openLand.Add(regionType);
            }
        }
        foreach (var (regionType, cell) in blockedLand)
        {
            if (!openLand.Contains(regionType))
                ClearSpawnTree(_grid.Index(cell));
        }
        OpenTreePassages();
    }

    private void ClearSpawnTree(int index)
    {
        if ((_placements[index] & Tree) == 0)
            return;
        _placements[index] &= unchecked((byte)~Tree);
        _regions[_regionIds[index] - 1].Trees--;
    }

    private void OpenTreePassages()
    {
        var owners = new int[_grid.CellCount];
        var parents = new int[_grid.CellCount];
        var depths = new int[_grid.CellCount];
        List<int> components = [0];
        List<int> frontier = [];
        // Label cardinally connected clearings; diagonal-only gaps are not walkable.
        for (int index = 0; index < _grid.CellCount; index++)
        {
            if (_regionIds[index] == 0 || owners[index] != 0 || (_placements[index] & Tree) != 0)
                continue;
            int owner = components.Count;
            components.Add(owner);
            int cursor = frontier.Count;
            frontier.Add(index);
            owners[index] = owner;
            for (; cursor < frontier.Count; cursor++)
            {
                int tile = frontier[cursor];
                foreach (int offset in _grid.CardinalIndexOffsets)
                {
                    int neighbor = tile + offset;
                    if (_regionIds[neighbor] != 0 && owners[neighbor] == 0 && (_placements[neighbor] & Tree) == 0)
                    {
                        owners[neighbor] = owner;
                        frontier.Add(neighbor);
                    }
                }
            }
        }

        if (components.Count <= 2)
            return;

        // Grow from all clearings at once. The cheapest meetings connect them through tree belts.
        Dictionary<(int, int), (int Tile, int Neighbor, int Cost)> passages = [];
        for (int cursor = 0; cursor < frontier.Count; cursor++)
        {
            int tile = frontier[cursor];
            int owner = owners[tile];
            foreach (int offset in _grid.CardinalIndexOffsets)
            {
                int neighbor = tile + offset;
                if (_regionIds[neighbor] == 0)
                    continue;
                int other = owners[neighbor];
                if (other == 0)
                {
                    owners[neighbor] = owner;
                    depths[neighbor] = depths[tile] + 1;
                    parents[neighbor] = tile;
                    frontier.Add(neighbor);
                }
                else if (owner < other)
                {
                    int cost = depths[tile] + depths[neighbor];
                    var pair = (owner, other);
                    if (!passages.TryGetValue(pair, out var passage) || cost < passage.Cost)
                        passages[pair] = (tile, neighbor, cost);
                }
            }
        }

        foreach (var (tile, neighbor, _) in passages.Values.OrderBy(passage => (passage.Cost, passage.Tile, passage.Neighbor)))
        {
            int first = FindComponent(components, owners[tile]);
            int second = FindComponent(components, owners[neighbor]);
            if (first == second)
                continue;
            components[second] = first;
            ClearBranch(tile);
            ClearBranch(neighbor);
        }

        void ClearBranch(int tile)
        {
            for (; depths[tile] > 0; tile = parents[tile])
                ClearSpawnTree(tile);
        }
    }

    private static int FindComponent(List<int> components, int component)
    {
        while (components[component] != component)
        {
            components[component] = components[components[component]];
            component = components[component];
        }
        return component;
    }
}
