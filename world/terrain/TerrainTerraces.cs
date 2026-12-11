using System;
using System.Collections.Generic;
using Godot;
using static Kinfield.Terrain.TerrainGrid;

namespace Kinfield.Terrain;

internal sealed class TerrainTerraces(TerrainKernel terrain)
{
    private const double NormalGroundHeight = 0.044;
    private const double HighGroundHeight = 0.32;
    private const int Margin = 1;
    private const int LevelSide = ChunkSize + Margin * 2;
    private const int RawSide = LevelSide + 2;
    private const int RawMargin = Margin + 1;
    private static readonly Vector2I[] Diagonals = [new(-1, -1), new(1, -1), new(-1, 1), new(1, 1)];
    private static readonly int[] OuterFrames = [-1, 0, 3, 5, 1, -1, 7, -1, 2, 4, -1, -1, 6, -1, -1, -1];
    private readonly Dictionary<Vector2I, Chunk> _chunks = [];

    internal sealed record Chunk(byte[] Levels, byte[] CoastalFaces)
    {
        internal byte LevelAt(Vector2I local) => Levels[LevelIndex(local)];

        internal int LowerNeighborMask(Vector2I local, int level)
        {
            int mask = 0;
            for (int direction = 0; direction < Cardinal.Length; direction++)
            {
                if (LevelAt(local + Cardinal[direction]) < level)
                    mask |= 1 << direction;
            }
            return mask;
        }
    }

    internal bool HasShoreBorder(Vector2I cell)
    {
        var chunk = FloorCell((Vector2)cell / ChunkSize);
        var local = cell - chunk * ChunkSize;
        return ChunkAt(chunk).CoastalFaces[local.Y * ChunkSize + local.X] != 0;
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
                if (TerrainKernel.IsInland(terrain.RegionTypeAt(origin + local)) && level == 0)
                    coastalFaces[index] = (byte)(CoastalFrame(origin + local) + 1);
            }
        }
        var result = new Chunk(levels, coastalFaces);
        _chunks.Add(chunk, result);
        return result;
    }

    private static int LevelIndex(Vector2I local) => (local.Y + Margin) * LevelSide + local.X + Margin;

    private byte[] Levels(Vector2I origin)
    {
        var raw = new byte[RawSide * RawSide];
        for (int y = -RawMargin; y < ChunkSize + RawMargin; y++)
        {
            for (int x = -RawMargin; x < ChunkSize + RawMargin; x++)
            {
                var cell = origin + new Vector2I(x, y);
                if (!TerrainKernel.IsInland(terrain.RegionTypeAt(cell)))
                    continue;
                double height = terrain.UplandHeight(cell);
                if (height < NormalGroundHeight)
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
                    raw[(y + RawMargin) * RawSide + x + RawMargin] = height >= HighGroundHeight ? (byte)2 : (byte)1;
            }
        }

        var supported = new byte[LevelSide * LevelSide];
        for (int y = 0; y < LevelSide; y++)
        {
            for (int x = 0; x < LevelSide; x++)
            {
                int center = (y + 1) * RawSide + x + 1;
                if (raw[center] == 0)
                    continue;
                // Keep the highest level supported by at least one complete 2-by-2 patch.
                byte level = 0;
                for (int offsetY = -RawSide; offsetY <= RawSide; offsetY += RawSide * 2)
                {
                    for (int offsetX = -1; offsetX <= 1; offsetX += 2)
                    {
                        byte support = Math.Min(raw[center + offsetX], raw[center + offsetY]);
                        support = Math.Min(support, raw[center + offsetX + offsetY]);
                        level = Math.Max(level, Math.Min(raw[center], support));
                    }
                }
                supported[y * LevelSide + x] = level;
            }
        }
        return supported;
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
