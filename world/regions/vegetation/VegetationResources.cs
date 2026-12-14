using System;
using System.Collections.Generic;
using Godot;
using Kinfield.People;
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
    private readonly HashSet<Vector2I> _changedChunks = [];
    private readonly Dictionary<int, double> _fallStartedAt = [];
    private double _treeTime;
    // Only original woodland sites regrow, preserving the map's open passages
    // and the seeded species and appearance of each tree.
    private const double SeedDelay = 8 * HumanLife.SecondsPerYear;
    private const double Maturation = 4 * HumanLife.SecondsPerYear;
    private readonly HashSet<int> _saplings = [];
    private readonly PriorityQueue<int, (double Time, int Index)> _growth = new();
    private readonly Dictionary<int, double> _due = [];
    private Func<Vector2I, HumanAgent, bool> _siteAvailable;
    private Action<Vector2I> _restorePerch;
    private const int FirstFallFrame = 8; // Skip the wind-up; the chop has already connected.
    private const int FallFrameCount = 16;
    private const double FallFps = 12;

    internal bool IsClearVillageSite(Vector2I cell, bool allowForage = false)
    {
        int index = _grid.Index(cell);
        byte props = _placements[index];
        if (_harvested.Contains(index) && !_saplings.Contains(index))
            props &= unchecked((byte)~(Tree | Wood));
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

    internal string TakeMaterial(HumanResource resource, Vector2I cell)
    {
        if (!HasMaterial(resource, cell))
            return null;
        // Boulders are sites for gathering loose stone; only wood and trees are removed.
        if (resource == HumanResource.Stone)
            return "stone";
        int index = _grid.Index(cell);
        _harvested.Add(index);
        if (_siteAvailable != null)
            Schedule(index, SeedDelay);
        if (resource == HumanResource.Tree)
            _fallStartedAt[index] = _treeTime;
        _changedChunks.Add(FloorCell((Vector2)cell / ChunkSize));
        return "wood";
    }

    internal void AdvanceTreeFalls(double delta)
    {
        _treeTime += delta;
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
            // A planter may have superseded the natural germination date.
            if (!_due.TryGetValue(index, out double due) || due != next.Time) continue;
            _due.Remove(index);
            var tile = _grid.CellAt(index);
            if (_saplings.Remove(index))
            {
                _harvested.Remove(index);
                _restorePerch(tile);
            }
            else if (!_siteAvailable(tile, null))
            {
                Schedule(index, HumanLife.SecondsPerYear);
                continue;
            }
            else if ((_placements[index] & Tree) != 0)
            {
                Sprout(index);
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
        _siteAvailable = siteAvailable;
        _restorePerch = restorePerch;
        // Start the clock for stumps inherited from a pre-forestry save.
        foreach (int index in _harvested)
            Schedule(index, SeedDelay);
    }

    private void Schedule(int index, double delay)
    {
        _due[index] = _treeTime + delay;
        _growth.Enqueue(index, (_due[index], index));
    }

    private void Sprout(int index)
    {
        _saplings.Add(index);
        Schedule(index, Maturation);
    }

    internal bool IsStump(Vector2I tile)
    {
        if (!_grid.Bounds.HasPoint(tile)) return false;
        int index = _grid.Index(tile);
        return (_placements[index] & Tree) != 0 && _harvested.Contains(index) && !_saplings.Contains(index);
    }

    internal bool PlantTree(Vector2I tile, HumanAgent planter)
    {
        if (!IsStump(tile) || _siteAvailable == null || !_siteAvailable(tile, planter)) return false;
        int index = _grid.Index(tile);
        _fallStartedAt.Remove(index);
        Sprout(index);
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
        return _grazingRegrowth[index] != 0 && now >= _grazingReadyAt[index];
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
