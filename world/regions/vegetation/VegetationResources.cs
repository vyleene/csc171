using System;
using System.Collections.Generic;
using Godot;
using Kinfield.People;
using Kinfield.Terrain;
using Rng = Godot.RandomNumberGenerator;
using static Kinfield.Terrain.TerrainGrid;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Regions;

internal sealed partial class VegetationKernel
{
    // Zero means no plot. The other values are one-based indices in the region type's palette.
    private byte[] _forage = [];
    private double[] _grazingReadyAt = [];
    private byte[] _grazingRegrowth = [];
    private readonly HashSet<int> _harvested = [];
    internal event Action<Vector2I> TravelChanged;
    private readonly HashSet<Vector2I> _changedChunks = [];
    private readonly Dictionary<int, double> _fallStartedAt = [];
    private double _treeTime;
    [NonSerialized] private TerrainKernel _climateTerrain;
    [NonSerialized] private Climate[] _climates;
    [NonSerialized] private int _quarter;

    internal void BindClimate(TerrainKernel terrain)
    {
        _climateTerrain = terrain;
        _climates = new Climate[Enum.GetValues<RegionType>().Length];
        _quarter = -1;
        UpdateClimate();
    }

    private void UpdateClimate()
    {
        int quarter = Climate.Quarter(_treeTime);
        if (_quarter == quarter) return;
        _quarter = quarter;
        for (int i = 0; i < _climates.Length; i++)
            _climates[i] = Climate.For((RegionType)i, _patchSeed, quarter);
    }

    internal Climate ClimateAt(Vector2I tile) => _climates[_climateTerrain.RegionTypeAt(tile)];
    internal bool TundraColdSnap => _climates[(int)RegionType.Tundra].ColdSnap;
    private const double FallenWoodDelay = 8 * HumanLife.SecondsPerYear;
    private const double Maturation = 50 * HumanLife.SecondsPerYear;
    private const double SproutDelay = HumanLife.SecondsPerYear;
    private const byte Planted = 32;
    // A passing animal can delay sprouting without restarting the 50-year clock.
    [Historical(23)] private Dictionary<int, double> _stumps = [];
    private readonly HashSet<int> _saplings = [];
    private readonly PriorityQueue<int, (double Time, int Index)> _growth = new();
    private Func<Vector2I, HumanAgent, bool> _siteAvailable;
    private Action<Vector2I> _restorePerch;
    private const int FirstFallFrame = 8; // Skip the wind-up; the chop has already connected.
    private const int FallFrameCount = 16;
    private const double FallFps = 12;

    internal bool IsClearVillageSite(Vector2I cell, bool allowForage = false)
    {
        int index = _grid.Index(cell);
        byte props = _placements[index];
        if (_harvested.Contains(index) && !_saplings.Contains(index) && !_stumps.ContainsKey(index))
            props &= unchecked((byte)~(Tree | Wood | Planted));
        return props == 0 && (allowForage || _forage[index] == 0);
    }

    internal bool HasMaterial(HumanResource resource, Vector2I cell)
    {
        if (!_grid.Bounds.HasPoint(cell))
            return false;
        int index = _grid.Index(cell);
        return resource switch
        {
            HumanResource.Tree => HasTreeAtIndex(index),
            HumanResource.Wood => (_placements[index] & Wood) != 0 && !_harvested.Contains(index),
            HumanResource.Stone => (_placements[index] & Stone) != 0,
            _ => false,
        };
    }

    internal string TakeMaterial(HumanResource resource, Vector2I cell, bool clearing = false)
    {
        if (!HasMaterial(resource, cell))
            return null;
        // Boulders are sites for gathering loose stone; only wood and trees are removed.
        if (resource == HumanResource.Stone)
            return "stone";
        int index = _grid.Index(cell);
        _harvested.Add(index);
        if (resource == HumanResource.Wood && _siteAvailable != null)
            Schedule(index, FallenWoodDelay);
        if (resource == HumanResource.Tree)
        {
            _fallStartedAt[index] = _treeTime;
            // One reproducible coin flip per cut, including repeat cuts of the same tree.
            if (!clearing && (SeedHash(new Vector3I(_patchSeed, index, _treeTime.GetHashCode())) & 1) == 0)
            {
                _stumps[index] = _treeTime + Maturation;
                Schedule(index, SproutDelay);
            }
            TravelChanged?.Invoke(cell);
        }
        _changedChunks.Add(FloorCell((Vector2)cell / ChunkSize));
        return "wood";
    }

    internal void AdvanceTreeFalls(double delta)
    {
        _treeTime += delta;
        UpdateClimate();
        foreach (var (index, startedAt) in _fallStartedAt)
        {
            if ((_treeTime - startedAt) * FallFps < FallFrameCount - FirstFallFrame)
                continue;
            _fallStartedAt.Remove(index);
            _changedChunks.Add(FloorCell((Vector2)_grid.CellAt(index) / ChunkSize));
        }
        while (_growth.TryPeek(out int index, out var next) && next.Time <= _treeTime)
        {
            _growth.Dequeue();
            var tile = _grid.CellAt(index);
            if ((_placements[index] & Tree) != 0)
            {
                if (_stumps.TryGetValue(index, out double matureAt))
                {
                    if (!_siteAvailable(tile, null))
                    {
                        Schedule(index, HumanLife.SecondsPerYear);
                        continue;
                    }
                    _stumps.Remove(index);
                    _saplings.Add(index);
                    TravelChanged?.Invoke(tile);
                    _growth.Enqueue(index, (matureAt, index));
                    _changedChunks.Add(FloorCell((Vector2)tile / ChunkSize));
                    continue;
                }
                if (!_saplings.Remove(index)) continue;
                _harvested.Remove(index);
                _restorePerch(tile);
            }
            else if (!_siteAvailable(tile, null))
            {
                Schedule(index, HumanLife.SecondsPerYear);
                continue;
            }
            else
            {
                // Fallen branches replenish the starter wood needed for axes.
                _harvested.Remove(index);
            }
            _changedChunks.Add(FloorCell((Vector2)tile / ChunkSize));
        }
    }

    internal void EnableRegrowth(Func<Vector2I, HumanAgent, bool> siteAvailable, Action<Vector2I> restorePerch)
    {
        BindRegrowth(siteAvailable, restorePerch);
        // Pre-simulation wood pickups have no timer yet.
        foreach (int index in _harvested)
            if ((_placements[index] & Wood) != 0)
                Schedule(index, FallenWoodDelay);
    }

    internal void BindRegrowth(Func<Vector2I, HumanAgent, bool> siteAvailable, Action<Vector2I> restorePerch)
    {
        _siteAvailable = siteAvailable;
        _restorePerch = restorePerch;
    }

    internal void UpgradeSaplingTimers()
    {
        _stumps = [];
        // Preserve elapsed growth for trees planted under the old four-year rule.
        var pending = new List<(int Index, double Time)>();
        while (_growth.TryDequeue(out int index, out var due))
            pending.Add((index, due.Time));
        foreach (var (index, time) in pending)
        {
            double extra = _saplings.Contains(index) ? Maturation - 4 * HumanLife.SecondsPerYear : 0;
            _growth.Enqueue(index, (time + extra, index));
        }
    }

    private void Schedule(int index, double delay)
    {
        _growth.Enqueue(index, (_treeTime + delay, index));
    }

    internal bool SparsePlantingSite(Vector2I tile)
    {
        if (!_grid.Bounds.HasPoint(tile)) return false;
        int index = _grid.Index(tile);
        if (_placements[index] != 0 || _forage[index] != 0 || _grazingRegrowth[index] != 0)
            return false;

        // Count future canopy too. Leave a full tile between trunks.
        int trees = 0;
        for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
            {
                var neighbor = tile + new Vector2I(x, y);
                if (!_grid.Bounds.HasPoint(neighbor)) continue;
                int other = _grid.Index(neighbor);
                if (!HasTreeAtIndex(other) && !_saplings.Contains(other) && !_stumps.ContainsKey(other))
                    continue;
                if ((Math.Abs(x) <= 1 && Math.Abs(y) <= 1) || ++trees >= 4)
                    return false;
            }
        return true;
    }

    internal bool PlantTree(Vector2I tile, HumanAgent planter)
    {
        if (!SparsePlantingSite(tile) || _siteAvailable == null || !_siteAvailable(tile, planter)) return false;
        int index = _grid.Index(tile);
        _placements[index] = Tree | Planted;
        _harvested.Add(index);
        _saplings.Add(index);
        TravelChanged?.Invoke(tile);
        Schedule(index, Maturation);
        _changedChunks.Add(FloorCell((Vector2)tile / ChunkSize));
        return true;
    }

    internal Godot.Collections.Dictionary<Vector2I, int> GetFallingTreeFrames()
    {
        Godot.Collections.Dictionary<Vector2I, int> frames = [];
        foreach (var (index, startedAt) in _fallStartedAt)
            frames[_grid.CellAt(index)] = FirstFallFrame + (int)((_treeTime - startedAt) * FallFps);
        return frames;
    }

    internal Godot.Collections.Array<Vector2I> TakeChangedChunks()
    {
        if (_changedChunks.Count == 0)
            return [];
        Godot.Collections.Array<Vector2I> chunks = new(_changedChunks);
        _changedChunks.Clear();
        return chunks;
    }

    internal bool HasForage(Vector2I cell, double now)
    {
        if (!_grid.Bounds.HasPoint(cell))
            return false;
        int index = _grid.Index(cell);
        if (_grazingRegrowth[index] == 0 || now < _grazingReadyAt[index]) return false;
        int percent = _climates[_climateTerrain.RegionTypes[index]].ForagePercent;
        // Stable subset: a patch cannot flicker between scouting and collection.
        return percent is 0 or 100 || unchecked((uint)(index ^ _patchSeed) * 2654435761u) % 100 < percent;
    }

    internal bool TryTakeForage(Vector2I cell, double now)
    {
        if (!HasForage(cell, now))
            return false;
        int index = _grid.Index(cell);
        _grazingReadyAt[index] = now + _grazingRegrowth[index];
        return true;
    }

    private void PlanResources(ReadOnlySpan<byte> regionTypes)
    {
        _forage = new byte[_grid.CellCount];
        _grazingReadyAt = new double[_grid.CellCount];
        _grazingRegrowth = new byte[_grid.CellCount];
        using var rng = new Rng();
        for (int index = 0; index < regionTypes.Length; index++)
        {
            int regionType = regionTypes[index];
            if (_placements[index] != 0 || !IsVegetatedLand(regionType))
                continue;

            var forage = Palette(PropKind.Forage, regionType);
            // Open ground can feed animals even where there is no rendered forage palette.
            bool canGraze = (RegionType)regionType is RegionType.Forest or RegionType.Savanna
                or RegionType.BirchWoods or RegionType.Tundra;
            int woodChance = _placementSettings[regionType].FallenWoodChance;
            if (forage == null && !canGraze && woodChance <= 0)
                continue;

            var cell = _grid.CellAt(index);
            if (forage != null || canGraze)
            {
                rng.Seed = ForageSeed(cell);
                if (rng.Randf() < 0.26)
                {
                    _grazingRegrowth[index] = (RegionType)regionType switch
                    {
                        RegionType.Tundra => 55,
                        RegionType.Savanna => 46,
                        _ => 38,
                    };
                    if (forage != null)
                    {
                        var patch = FloorCell((Vector2)cell / 7);
                        _forage[index] = (byte)(SeedHash(new Vector3I(patch.X, patch.Y, _patchSeed)) % forage.Length + 1);
                        continue;
                    }
                }
            }
            if (woodChance > 0 && WoodSeed(cell) % 100 < woodChance)
                _placements[index] = Wood;
        }
    }

    private uint ForageSeed(Vector2I cell) => SeedHash(new Vector3I(cell.X + 173, cell.Y - 293, _patchSeed + 521));
    private uint WoodSeed(Vector2I cell) => SeedHash(new Vector3I(cell.X + 617, cell.Y - 179, _patchSeed + 857));
}
