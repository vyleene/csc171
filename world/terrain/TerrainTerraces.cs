using System;
using System.Collections.Generic;
using Godot;
using static Kinfield.Terrain.TerrainGrid;

namespace Kinfield.Terrain;

internal sealed class TerrainTerraces(TerrainKernel terrain)
{
    internal const double MountainBaseHeight = 0.40;
    internal const int FirstSnowLevel = 3;
    private const byte MountainLevelOffset = 3;
    private const int Margin = 1;
    private const int LevelSide = ChunkSize + Margin * 2;
    private const int RawSide = LevelSide + 2;
    private const int RawMargin = Margin + 1;
    private static readonly Vector2I[] Diagonals = [new(-1, -1), new(1, -1), new(-1, 1), new(1, 1)];
    private static readonly int[] OuterFrames = [-1, 0, 3, 5, 1, -1, 7, -1, 2, 4, -1, -1, 6, -1, -1, -1];
    private readonly Dictionary<Vector2I, Chunk> _chunks = [];
    private readonly byte[] _mountainLevels = BuildMountainLevels(terrain);

    internal sealed record Chunk(byte[] Levels, byte[] CoastalFaces)
    {
        internal byte LevelAt(Vector2I local)
        {
            byte level = Levels[LevelIndex(local)];
            return level >= MountainLevelOffset ? (byte)(level - MountainLevelOffset) : level;
        }

        internal int LowerNeighborMask(Vector2I local, int level)
        {
            if (Levels[LevelIndex(local)] >= MountainLevelOffset)
                level += MountainLevelOffset;
            int mask = 0;
            for (int direction = 0; direction < Cardinal.Length; direction++)
            {
                if (Levels[LevelIndex(local + Cardinal[direction])] < level)
                    mask |= 1 << direction;
            }
            return mask;
        }
    }

    internal Chunk ChunkAt(Vector2I chunk)
    {
        if (_chunks.TryGetValue(chunk, out var cached))
            return cached;
        var origin = chunk * ChunkSize;
        var levels = Levels(origin);
        var coastalFaces = new byte[ChunkSize * ChunkSize];
        for (int y = 0; y < ChunkSize; y++)
        {
            for (int x = 0; x < ChunkSize; x++)
            {
                var local = new Vector2I(x, y);
                int index = y * ChunkSize + x;
                int level = levels[LevelIndex(local)];
                if (level == 0 && TerrainKernel.IsInland(terrain.RegionTypeAt(origin + local)))
                    coastalFaces[index] = (byte)(CoastalFrame(origin + local) + 1);
            }
        }
        var result = new Chunk(levels, coastalFaces);
        _chunks.Add(chunk, result);
        return result;
    }

    private static int LevelIndex(Vector2I local) => (local.Y + Margin) * LevelSide + local.X + Margin;

    internal static byte LevelForHeight(int regionType, double height)
    {
        if (regionType != (int)RegionType.Mountain)
            return height >= 0.32 ? (byte)2 : height >= 0.044 ? (byte)1 : (byte)0;

        return height switch
        {
            >= 0.59 => 5,
            >= 0.565 => 4,
            >= 0.535 => FirstSnowLevel,
            >= 0.50 => 2,
            >= 0.46 => 1,
            _ => 0,
        };
    }

    private static byte[] BuildMountainLevels(TerrainKernel terrain)
    {
        var grid = terrain.Grid;
        var types = terrain.RegionTypes;
        var levels = new byte[grid.CellCount];
        int width = grid.Size.X;
        for (int index = 0; index < levels.Length; index++)
        {
            if (types[index] == (int)RegionType.Mountain)
                levels[index] = (byte)(1 + LevelForHeight(types[index], terrain.MountainHeightAt(index)));
        }

        // Limit every tier to one step above its neighbors, including the outer footprint.
        // Two sweeps propagate the lower elevations across the whole map, without chunk seams.
        for (int y = 0; y < grid.Size.Y; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                if (levels[index] > 1)
                    Limit(index, x > 0 ? levels[index - 1] : 0, y > 0 ? levels[index - width] : 0);
            }
        }
        for (int y = grid.Size.Y - 1; y >= 0; y--)
        {
            for (int x = width - 1; x >= 0; x--)
            {
                int index = y * width + x;
                if (levels[index] > 1)
                    Limit(index, x < width - 1 ? levels[index + 1] : 0, y < grid.Size.Y - 1 ? levels[index + width] : 0);
            }
        }
        return levels;

        void Limit(int index, int across, int vertical) =>
            levels[index] = (byte)Math.Min(levels[index], 1 + Math.Min(across, vertical));
    }

    private byte[] Levels(Vector2I origin)
    {
        Span<byte> raw = stackalloc byte[RawSide * RawSide];
        raw.Clear();
        for (int y = -RawMargin; y < ChunkSize + RawMargin; y++)
        {
            for (int x = -RawMargin; x < ChunkSize + RawMargin; x++)
            {
                var cell = origin + new Vector2I(x, y);
                int regionType = terrain.RegionTypeAt(cell);
                if (!TerrainKernel.IsInland(regionType))
                    continue;
                int index = (y + RawMargin) * RawSide + x + RawMargin;
                if (regionType == (int)RegionType.Mountain)
                {
                    // All six mountain levels sit above ordinary ground.
                    raw[index] = (byte)(_mountainLevels[terrain.Grid.Index(cell)] + MountainLevelOffset - 1);
                    continue;
                }
                byte level = LevelForHeight(regionType, terrain.UplandHeight(cell));
                if (level == 0)
                    continue;
                bool inland = true;
                foreach (var direction in Cardinal)
                {
                    if (!TerrainKernel.IsInland(terrain.RegionTypeAt(cell + direction)))
                    {
                        inland = false;
                        break;
                    }
                }
                if (inland)
                    raw[index] = level;
            }
        }

        var supported = new byte[LevelSide * LevelSide];
        for (int y = 0; y < LevelSide; y++)
        {
            for (int x = 0; x < LevelSide; x++)
            {
                int center = (y + 1) * RawSide + x + 1;
                byte level = raw[center];
                if (level == 0)
                    continue;
                // Keep the highest level supported by at least one complete 2-by-2 patch.
                byte left = raw[center - 1];
                byte right = raw[center + 1];
                byte north = RowSupport(raw, center - RawSide, left, right);
                byte south = RowSupport(raw, center + RawSide, left, right);
                supported[y * LevelSide + x] = Math.Min(level, Math.Max(north, south));
            }
        }
        return supported;

        static byte RowSupport(ReadOnlySpan<byte> raw, int index, byte left, byte right) =>
            Math.Min(raw[index], Math.Max(Math.Min(left, raw[index - 1]), Math.Min(right, raw[index + 1])));
    }

    private int CoastalFrame(Vector2I cell)
    {
        // Sand stays flat. The first dry tile above it carries the low terrace face.
        int exposed = 0;
        for (int direction = 0; direction < Cardinal.Length; direction++)
        {
            if (terrain.RegionTypeAt(cell + Cardinal[direction]) == (int)RegionType.Beach)
                exposed |= 1 << direction;
        }
        if (exposed != 0)
            return OuterFrames[exposed];
        for (int corner = 0; corner < Diagonals.Length; corner++)
        {
            var diagonal = Diagonals[corner];
            if (terrain.RegionTypeAt(cell + diagonal) != (int)RegionType.Beach)
                continue;
            int horizontal = terrain.RegionTypeAt(cell + new Vector2I(diagonal.X, 0));
            int vertical = terrain.RegionTypeAt(cell + new Vector2I(0, diagonal.Y));
            if (TerrainKernel.IsInland(horizontal) && TerrainKernel.IsInland(vertical))
                return 8 + corner;
        }
        return -1;
    }
}
