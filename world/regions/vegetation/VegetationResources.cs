using System;
using Godot;
using Rng = Godot.RandomNumberGenerator;
using static Kinfield.Terrain.TerrainGrid;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Regions;

internal sealed partial class VegetationKernel
{
    // Zero means no plot. The other values are one-based indices in the region type's palette.
    private byte[] _forage = [];

    private void PlanResources(ReadOnlySpan<byte> regionTypes)
    {
        _forage = new byte[_grid.CellCount];
        using var rng = new Rng();
        for (int index = 0; index < regionTypes.Length; index++)
        {
            int regionType = regionTypes[index];
            if (_placements[index] != 0 || !IsVegetatedLand(regionType))
                continue;

            var forage = Palette(PropKind.Forage, regionType);
            int woodChance = _placementSettings[regionType].FallenWoodChance;
            if (forage == null && woodChance <= 0)
                continue;

            var cell = _grid.CellAt(index);
            if (forage != null)
            {
                rng.Seed = ForageSeed(cell);
                if (rng.Randf() < 0.26)
                {
                    var patch = FloorCell((Vector2)cell / 7);
                    _forage[index] = (byte)(SeedHash(new Vector3I(patch.X, patch.Y, _patchSeed)) % forage.Length + 1);
                    continue;
                }
            }
            if (woodChance > 0 && WoodSeed(cell) % 100 < woodChance)
                _placements[index] = Wood;
        }
    }

    private uint ForageSeed(Vector2I cell) => SeedHash(new Vector3I(cell.X + 173, cell.Y - 293, _patchSeed + 521));
    private uint WoodSeed(Vector2I cell) => SeedHash(new Vector3I(cell.X + 617, cell.Y - 179, _patchSeed + 857));
}
