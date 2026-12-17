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

    private readonly record struct Candidate(int Cell, float Score);
    private readonly record struct PlacementSettings(
        float GrassDensityMin, float GrassDensityMax, double DecorChance, int FallenWoodChance);
    private byte[] _placements = [];
    private int _patchSeed;
    private TerrainGrid _grid = null!;
    private string _seed = "";
    private PlacementSettings[] _placementSettings = [];

    internal void Initialize(string seed, TerrainKernel terrain, Godot.Collections.Array<Profile> profiles)
    {
        _seed = seed;
        _grid = terrain.Grid;
        var definitions = profiles.ToArray();
        _placementSettings = Array.ConvertAll(definitions, profile => new PlacementSettings(
            profile["GRASS_DENSITY_MIN"].AsSingle(),
            profile["GRASS_DENSITY_MAX"].AsSingle(),
            profile["GROUND_DECOR_CHANCE"].AsDouble(),
            profile["FALLEN_WOOD_CHANCE"].AsInt32()));
        _patchSeed = unchecked((int)TextSeed("vegetation:" + seed));
        BindClimate(terrain);
        using var patches = new FastNoiseLite
        {
            Seed = _patchSeed,
            Frequency = 0.039f,
            FractalOctaves = 2,
        };
        _placements = new byte[_grid.CellCount];
        PlanRegions(terrain, definitions, patches);
        PlanResources(terrain.RegionTypes);
        PlanOre(terrain.RegionTypes);
    }

    internal bool HasTreeAtIndex(int index) => (_placements[index] & Tree) != 0 && !_harvested.Contains(index);
    internal bool BlocksGroundTravel(Vector2I cell)
    {
        int index = _grid.Index(cell);
        return (_placements[index] & (Stone | Ore)) != 0 || HasTreeAtIndex(index)
            || ((_placements[index] & Tree) != 0 && _saplings.Contains(index));
    }

    private void PlanRegions(TerrainKernel terrain, Profile[] profiles, FastNoiseLite patches)
    {
        var regionTypes = terrain.RegionTypes;
        int width = _grid.Size.X;
        int stride = width + 1;
        var seaPrefix = new int[stride * (_grid.Size.Y + 1)];
        for (int y = 0; y < _grid.Size.Y; y++)
        {
            int row = y * width;
            int top = y * stride + 1;
            int seaInRow = 0;
            for (int x = 0; x < width; x++)
            {
                if (IsSeawater(regionTypes[row + x]))
                    seaInRow++;
                seaPrefix[top + stride + x] = seaPrefix[top + x] + seaInRow;
            }
        }

        var land = new bool[_grid.CellCount];
        var plans = Array.ConvertAll(profiles, profile => profile["VEGETATION_PLAN"].AsString());
        using var rng = new Rng();
        List<int> cells = [];
        for (int index = 0; index < _grid.CellCount; index++)
        {
            int regionType = regionTypes[index];
            if (land[index] || !IsVegetatedLand(regionType))
                continue;

            CollectRegion(index, regionTypes, land, cells);
            string plan = plans[regionType];
            if (plan.Length == 0)
                continue;

            rng.Seed = SeedHash(new Vector2I(_patchSeed, index));
            var profile = profiles[regionType];
            switch (plan)
            {
                case "beach":
                    PlanPalms(cells, seaPrefix, profile["PALM_SHARE"].AsDouble(), rng);
                    break;
                case "woodland":
                    PlanWoodland(cells, seaPrefix, rng, profile, terrain, patches);
                    break;
            }
        }

        EnsureSpawnAccess(regionTypes, profiles.Length);
        OpenTreePassages(land, cells);
    }

    private void CollectRegion(int start, ReadOnlySpan<byte> regionTypes, bool[] land, List<int> cells)
    {
        int regionType = regionTypes[start];
        cells.Clear();
        cells.Add(start);
        land[start] = true;
        for (int cursor = 0; cursor < cells.Count; cursor++)
        {
            int index = cells[cursor];
            // Land has an ocean perimeter, so none of these offsets leave the map.
            foreach (int offset in _grid.CardinalIndexOffsets)
            {
                int neighbor = index + offset;
                if (!land[neighbor] && regionTypes[neighbor] == regionType)
                {
                    land[neighbor] = true;
                    cells.Add(neighbor);
                }
            }
        }
    }

    private void PlanPalms(List<int> cells, int[] seaPrefix, double share, Rng rng)
    {
        List<Candidate> candidates = [];
        foreach (int index in cells)
        {
            var local = new Vector2I(index % _grid.Size.X, index / _grid.Size.X);
            if (SeawaterNear(local, 1, seaPrefix))
                continue;
            candidates.Add(new Candidate(index, rng.Randf()));
        }
        PlaceTrees(candidates, Round(candidates.Count * share));
    }

    private void PlanWoodland(List<int> cells, int[] seaPrefix, Rng rng, Profile profile,
        TerrainKernel terrain, FastNoiseLite patches)
    {
        ScatterTrees(cells, seaPrefix, rng, profile["TREE_SHARE"].AsDouble(), patches);
        double sparse = profile["BUSH_DENSITY_MIN"].AsSingle();
        double dense = profile["BUSH_DENSITY_MAX"].AsSingle();
        double minDensity = Math.Min(sparse, dense);
        double maxDensity = Math.Max(sparse, dense);
        double rockMultiplier = profile["ROCK_CHANCE_MULTIPLIER"].AsDouble();
        double minExposure = profile["MIN_ROCK_EXPOSURE"].AsDouble();
        foreach (int index in cells)
        {
            var cell = _grid.CellAt(index);
            if (_placements[index] == 0 && RollStone(cell, rng, rockMultiplier, minExposure, terrain, patches))
            {
                _placements[index] = Stone;
                continue;
            }
            double scale = HasTreeAtIndex(index) ? 0.62 : 1;
            double roll = rng.Randf();
            if (roll < minDensity * scale ||
                (roll < maxDensity * scale && roll < Lerp(sparse, dense, WoodlandCover(cell, patches)) * scale))
                _placements[index] |= Brush;
        }
    }

    private void ScatterTrees(List<int> cells, int[] seaPrefix, Rng rng, double share, FastNoiseLite noise)
    {
        Dictionary<Vector2I, List<Candidate>> patches = [];
        int eligible = 0;
        foreach (int index in cells)
        {
            var local = new Vector2I(index % _grid.Size.X, index / _grid.Size.X);
            if (SeawaterNear(local, 1, seaPrefix))
                continue;
            var patch = local / ScatterSide;
            if (!patches.TryGetValue(patch, out var pool))
            {
                pool = [];
                patches.Add(patch, pool);
            }
            double score = rng.Randf();
            if (!SeawaterNear(local, 6, seaPrefix))
                score += 0.18;
            score += 0.55 * WoodlandCover((Vector2)local * 3f, noise);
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
            PlaceTrees(pool, budget);
            placed += budget;
        }
    }

    private void PlaceTrees(List<Candidate> candidates, int count)
    {
        if (count <= 0)
            return;
        if (count >= candidates.Count)
        {
            foreach (var candidate in candidates)
                _placements[candidate.Cell] = Tree;
            return;
        }
        if (count == 1)
        {
            // Keep the first candidate when scores tie, just like the stable sort.
            var best = candidates[0];
            foreach (var candidate in candidates)
            {
                if (candidate.Score > best.Score)
                    best = candidate;
            }
            _placements[best.Cell] = Tree;
            return;
        }
        foreach (var candidate in candidates.OrderByDescending(candidate => candidate.Score).Take(count))
            _placements[candidate.Cell] = Tree;
    }

    private bool SeawaterNear(Vector2I local, int setback, int[] prefix)
    {
        var first = (local - Vector2I.One * setback).Max(Vector2I.Zero);
        var end = (local + Vector2I.One * (setback + 1)).Min(_grid.Size);
        int top = first.Y * (_grid.Size.X + 1);
        int bottom = end.Y * (_grid.Size.X + 1);
        return prefix[bottom + end.X] - prefix[bottom + first.X] > prefix[top + end.X] - prefix[top + first.X];
    }

    private static bool IsVegetatedLand(int regionType) => TerrainKernel.IsInland(regionType) || regionType == (int)RegionType.Beach;
    private static bool IsSeawater(int regionType) => regionType is (int)RegionType.Coast or (int)RegionType.Ocean or (int)RegionType.DeepOcean;
    private static double WoodlandCover(Vector2 point, FastNoiseLite patches) => SmoothStep(-0.24, 0.26, patches.GetNoise2Dv(point));

    private static bool RollStone(Vector2I cell, Rng rng, double multiplier, double minExposure,
        TerrainKernel terrain, FastNoiseLite patches)
    {
        double roll = rng.Randf() / multiplier;
        if (roll >= 0.10)
            return false;
        double scree = SmoothStep(0.08, 0.49, patches.GetNoise2Dv((Vector2)cell * 1.2f + new Vector2(-197, 311)));
        double exposure = Math.Max(SmoothStep(0.09, 0.33, terrain.UplandHeight(cell)), minExposure);
        return roll < 0.009 + Math.Max(scree * 0.058, exposure * (0.05 + scree * 0.04));
    }

    private void EnsureSpawnAccess(ReadOnlySpan<byte> regionTypes, int regionTypeCount)
    {
        // Zero means absent, -1 means a clearing exists, otherwise store the last tree's index + 1.
        var blocked = new int[regionTypeCount];
        for (int index = 0; index < regionTypes.Length; index++)
        {
            int regionType = regionTypes[index];
            if (TerrainKernel.IsInland(regionType) && blocked[regionType] != -1)
                blocked[regionType] = HasTreeAtIndex(index) ? index + 1 : -1;
        }
        foreach (int indexPlusOne in blocked)
        {
            if (indexPlusOne > 0)
                ClearSpawnTree(indexPlusOne - 1);
        }
    }

    private void ClearSpawnTree(int index) => _placements[index] &= unchecked((byte)~Tree);

    private void OpenTreePassages(bool[] land, List<int> clearing)
    {
        var owners = new int[_grid.CellCount];
        List<int> components = [0];
        List<int> frontier = [];
        // Label cardinally connected clearings; diagonal-only gaps are not walkable.
        for (int index = 0; index < _grid.CellCount; index++)
        {
            if (!land[index] || owners[index] != 0 || HasTreeAtIndex(index))
                continue;
            int owner = components.Count;
            components.Add(owner);
            clearing.Clear();
            clearing.Add(index);
            owners[index] = owner;
            for (int cursor = 0; cursor < clearing.Count; cursor++)
            {
                int tile = clearing[cursor];
                bool bordersTrees = false;
                foreach (int offset in _grid.CardinalIndexOffsets)
                {
                    int neighbor = tile + offset;
                    if (!land[neighbor] || owners[neighbor] != 0)
                        continue;
                    if (HasTreeAtIndex(neighbor))
                        bordersTrees = true;
                    else
                    {
                        owners[neighbor] = owner;
                        clearing.Add(neighbor);
                    }
                }
                if (bordersTrees)
                    frontier.Add(tile);
            }
        }

        if (components.Count <= 2 || frontier.Count == 0)
            return;

        // Only clearing borders can reach trees. Grow from them in the original flood-fill order.
        var parents = new int[_grid.CellCount];
        var depths = new int[_grid.CellCount];
        Dictionary<(int, int), (int Tile, int Neighbor, int Cost)> passages = [];
        for (int cursor = 0; cursor < frontier.Count; cursor++)
        {
            int tile = frontier[cursor];
            int owner = owners[tile];
            foreach (int offset in _grid.CardinalIndexOffsets)
            {
                int neighbor = tile + offset;
                if (!land[neighbor])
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
