using System;
using System.Collections.Generic;
using Godot;
using Rng = Godot.RandomNumberGenerator;
using static Kinfield.Terrain.TerrainGrid;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Regions;

internal sealed partial class VegetationKernel
{
    // Zero means no plot. The other values are one-based indices in the region type's palette.
    private byte[] _forage = [];
    private readonly Dictionary<Vector2I, double> _forageReadyAt = [];
    private double _nextForageReady;

    internal bool HasFoodAt(Vector2I cell) => _grid.Bounds.HasPoint(cell) && _forage[_grid.Index(cell)] != 0;
    internal bool HasForage(Vector2I cell) => HasFoodAt(cell) && !_forageReadyAt.ContainsKey(cell);

    internal StringName ForageKindAt(Vector2I cell)
    {
        if (!HasForage(cell))
            return new StringName();
        return _visuals[(PropKind.Forage, _terrain.RegionTypeAt(cell))][_forage[_grid.Index(cell)] - 1].Species;
    }

    internal bool TakeForage(Vector2I cell, double now)
    {
        if (!HasForage(cell))
            return false;
        double deadline = now + _profiles[_terrain.RegionTypeAt(cell)]["FORAGE_REGROWTH_SECONDS"].AsDouble();
        _forageReadyAt.Add(cell, deadline);
        _nextForageReady = Math.Min(_nextForageReady, deadline);
        return true;
    }

    internal Godot.Collections.Array<Vector2I> RegrowForage(double now)
    {
        if (now < _nextForageReady)
            return new();

        var ready = new Godot.Collections.Array<Vector2I>();
        _nextForageReady = double.PositiveInfinity;
        foreach (var (cell, deadline) in _forageReadyAt)
        {
            if (deadline > now)
                _nextForageReady = Math.Min(_nextForageReady, deadline);
            else
            {
                _forageReadyAt.Remove(cell);
                ready.Add(cell);
            }
        }
        return ready;
    }

    private void ResetResources()
    {
        _forage = new byte[_grid.CellCount];
        _forageReadyAt.Clear();
        _nextForageReady = double.PositiveInfinity;
    }

    private void PlanResources()
    {
        using var rng = new Rng();
        for (int index = 0; index < _grid.CellCount; index++)
        {
            int regionId = _regionIds[index];
            if (_placements[index] != 0 || regionId == 0)
                continue;
            var cell = _grid.CellAt(index);
            int regionType = _regions[regionId - 1].RegionType;
            if (_visuals.TryGetValue((PropKind.Forage, regionType), out var forage) && forage.Length > 0)
            {
                rng.Seed = ForageSeed(cell);
                if (rng.Randf() < 0.26)
                {
                    var patch = FloorCell((Vector2)cell / 7);
                    _forage[index] = (byte)(SeedHash(new Vector3I(patch.X, patch.Y, _patches.Seed)) % forage.Length + 1);
                    continue;
                }
            }
            int woodChance = _placementSettings[regionType].FallenWoodChance;
            if (woodChance > 0 && WoodSeed(cell) % 100 < woodChance)
                _placements[index] = Wood;
        }
    }

    private uint ForageSeed(Vector2I cell) => SeedHash(new Vector3I(cell.X + 173, cell.Y - 293, _patches.Seed + 521));
    private uint WoodSeed(Vector2I cell) => SeedHash(new Vector3I(cell.X + 617, cell.Y - 179, _patches.Seed + 857));
}
