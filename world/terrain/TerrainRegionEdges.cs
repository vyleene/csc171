using System;
using System.Collections.Generic;
using Godot;
using static Kinfield.Terrain.TerrainGrid;

namespace Kinfield.Terrain;

internal static class TerrainRegionEdges
{
    private const double SmallPatchFraction = 12.0 / (256 * 256);
    private const double PlainsPocketFraction = 96.0 / (256 * 256);
    private const int WarmTypes = (1 << (int)RegionType.Savanna) | (1 << (int)RegionType.Desert);
    private const int TundraType = 1 << (int)RegionType.Tundra;

    internal static void Refine(TerrainGrid grid, byte[] regionTypes)
    {
        int minArea = Math.Max(2, (int)Math.Ceiling(SmallPatchFraction * grid.CellCount));
        int plainsPocketArea = Math.Max(minArea, (int)Math.Ceiling(PlainsPocketFraction * grid.CellCount));
        var labels = new int[regionTypes.Length];
        Array.Fill(labels, -1);
        List<int> cells = [];
        List<int> starts = [0];

        // Group tiles by four-way land connectivity; offshore islands don't inherit across water.
        for (int index = 0; index < regionTypes.Length; index++)
        {
            byte type = regionTypes[index];
            if (labels[index] >= 0 || !TerrainKernel.IsInland(type))
                continue;
            int component = starts.Count - 1;
            labels[index] = component;
            cells.Add(index);
            for (int cursor = starts[component]; cursor < cells.Count; cursor++)
            {
                var cell = grid.CellAt(cells[cursor]);
                foreach (var direction in Cardinal)
                {
                    var neighbor = cell + direction;
                    if (!grid.Bounds.HasPoint(neighbor))
                        continue;
                    int adjacent = grid.Index(neighbor);
                    if (labels[adjacent] >= 0 || regionTypes[adjacent] != type)
                        continue;
                    labels[adjacent] = component;
                    cells.Add(adjacent);
                }
            }
            starts.Add(cells.Count);
        }

        Span<int> sharedEdges = stackalloc int[Enum.GetValues<RegionType>().Length];
        for (int component = 0; component < starts.Count - 1; component++)
        {
            int start = starts[component];
            int end = starts[component + 1];
            int type = regionTypes[cells[start]];
            bool isLargerPatch = end - start >= minArea;
            if (isLargerPatch && (type != (int)RegionType.Plains || end - start >= plainsPocketArea))
                continue;
            sharedEdges.Clear();
            int neighboringTypes = 0;
            for (int cursor = start; cursor < end; cursor++)
            {
                var cell = grid.CellAt(cells[cursor]);
                foreach (var direction in Neighbors)
                {
                    var neighbor = cell + direction;
                    if (!grid.Bounds.HasPoint(neighbor))
                        continue;
                    int adjacent = grid.Index(neighbor);
                    int other = labels[adjacent];
                    if (other < 0 || other == component)
                        continue;
                    int adjacentType = regionTypes[adjacent];
                    neighboringTypes |= 1 << adjacentType;
                    if ((direction.X == 0 || direction.Y == 0) && starts[other + 1] - starts[other] >= minArea)
                        sharedEdges[adjacentType]++;
                }
            }

            int replacement = type;
            for (int candidate = 0; candidate < sharedEdges.Length; candidate++)
            {
                int candidateType = 1 << candidate;
                if (sharedEdges[candidate] <= sharedEdges[replacement])
                    continue;
                // Absorb a larger plains pocket only when one other climate surrounds it.
                if (isLargerPatch && neighboringTypes != candidateType)
                    continue;
                bool touchesTundra = (candidateType & WarmTypes) != 0 && (neighboringTypes & TundraType) != 0;
                bool touchesWarm = candidateType == TundraType && (neighboringTypes & WarmTypes) != 0;
                if (touchesTundra || touchesWarm)
                    continue;
                replacement = candidate;
            }
            for (int cursor = start; cursor < end; cursor++)
                regionTypes[cells[cursor]] = (byte)replacement;
        }
    }
}
