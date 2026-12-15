using System;
using System.Collections.Generic;
using Godot;
using static Kinfield.Terrain.TerrainGrid;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Regions;

internal sealed partial class VegetationKernel
{
    private const byte Ore = 4;
    // Row order in res_ore_4x4.svg.
    private enum Mineral { Iron, Copper, Gold, Diamond }
    private readonly Dictionary<int, Mineral> _ores = [];

    internal string OreAt(Vector2I cell) =>
        _grid.Bounds.HasPoint(cell) && _ores.TryGetValue(_grid.Index(cell), out var mineral)
            ? mineral.ToString() : "";

    internal string TakeOre(Vector2I cell)
    {
        string mineral = OreAt(cell);
        if (mineral.Length == 0)
            return "";
        int index = _grid.Index(cell);
        _ores.Remove(index);
        _placements[index] = 0;
        TravelChanged?.Invoke(cell);
        _changedChunks.Add(FloorCell((Vector2)cell / ChunkSize));
        return mineral;
    }

    private bool CanPlaceOre(int index, ReadOnlySpan<byte> regions) =>
        _placements[index] == 0 && _grazingRegrowth[index] == 0 && (RegionType)regions[index] is
            RegionType.Forest or RegionType.BirchWoods or RegionType.Savanna or RegionType.Tundra;

    private void PlanOre(ReadOnlySpan<byte> regions)
    {
        using var rng = new RandomNumberGenerator { Seed = TextSeed("ore:" + _seed) };
        for (int index = 0; index < regions.Length; index++)
        {
            if (!CanPlaceOre(index, regions))
                continue;
            // Only scan the neighborhood for potential starts. Plains still get isolated outcrops.
            float roll = rng.Randf();
            if (roll >= 0.012f)
                continue;
            var cell = _grid.CellAt(index);
            int distance = MountainDistance(cell, regions);
            if (roll >= (distance <= 3 ? 0.012f : distance <= 7 ? 0.006f : 0.0018f))
                continue;

            Mineral mineral = rng.RandiRange(0, 99) switch
            {
                < 45 => Mineral.Iron,
                < 80 => Mineral.Copper,
                < 95 => Mineral.Gold,
                _ => Mineral.Diamond,
            };
            int length = distance <= 7 ? rng.RandiRange(2, 5) : rng.RandiRange(1, 3);
            int direction = rng.RandiRange(0, 7);
            // Clockwise directions let the vein bend around occupied cells.
            ReadOnlySpan<int> turns = [0, 1, -1, 2, -2];
            for (int step = 0; step < length; step++)
            {
                int current = _grid.Index(cell);
                _placements[current] = Ore;
                _ores.Add(current, mineral);
                if (step + 1 == length)
                    break;

                int heading = direction + rng.RandiRange(-1, 1);
                int side = rng.Randf() < 0.5f ? -1 : 1;
                bool advanced = false;
                foreach (int turn in turns)
                {
                    int next = (heading + turn * side + 8) % 8;
                    var target = cell + VeinDirections[next];
                    if (!_grid.Bounds.HasPoint(target) || !CanPlaceOre(_grid.Index(target), regions))
                        continue;
                    cell = target;
                    direction = next;
                    advanced = true;
                    break;
                }
                if (!advanced)
                    break;
            }
        }
    }

    private static readonly Vector2I[] VeinDirections =
        [Vector2I.Up, new(1, -1), Vector2I.Right, new(1, 1), Vector2I.Down, new(-1, 1), Vector2I.Left, new(-1, -1)];

    private int MountainDistance(Vector2I cell, ReadOnlySpan<byte> regions)
    {
        const int radius = 7;
        int nearest = radius + 1;
        var area = _grid.Bounds.Intersection(new Rect2I(cell - Vector2I.One * radius, Vector2I.One * (2 * radius + 1)));
        for (int y = area.Position.Y; y < area.End.Y; y++)
        for (int x = area.Position.X; x < area.End.X; x++)
        {
            if (regions[_grid.Index(new Vector2I(x, y))] == (byte)RegionType.Mountain)
                nearest = Math.Min(nearest, Math.Max(Math.Abs(x - cell.X), Math.Abs(y - cell.Y)));
        }
        return nearest;
    }
}
