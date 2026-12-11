using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Godot;

namespace Kinfield.Terrain;

internal sealed class TerrainGrid(Vector2I size)
{
    internal const int ChunkSize = 16;
    internal static readonly Vector2I[] Cardinal = [Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left];
    internal static readonly Vector2I[] Neighbors =
        [new(-1, -1), Vector2I.Up, new(1, -1), Vector2I.Left, Vector2I.Right, new(-1, 1), Vector2I.Down, new(1, 1)];
    internal Vector2I Size { get; } = size;
    internal int CellCount { get; } = size.X * size.Y;
    internal Vector2 SampleScale { get; } = new(960f / size.X, 960f / size.Y);
    internal Rect2I Bounds { get; } = new(-size / 2, size);
    internal int[] CardinalIndexOffsets { get; } = [-size.X, -1, 1, size.X];

    internal int Index(Vector2I cell)
    {
        var local = cell - Bounds.Position;
        return local.Y * Size.X + local.X;
    }

    internal Vector2I CellAt(int index) => Bounds.Position + new Vector2I(index % Size.X, index / Size.X);
    internal static Vector2I FloorCell(Vector2 point) => (Vector2I)point.Floor();
    internal Vector2 Sample(Vector2I cell) => (Vector2)cell * SampleScale;

    internal int CardinalNeighbors(int index, Span<int> neighbors)
    {
        int width = Size.X;
        int column = index % width;
        int count = 0;
        if (index >= width)
            neighbors[count++] = index - width;
        if (column < width - 1)
            neighbors[count++] = index + 1;
        if (index < CellCount - width)
            neighbors[count++] = index + width;
        if (column > 0)
            neighbors[count++] = index - 1;
        return count;
    }
}

internal static class TerrainMath
{
    // GDScript exposes the 32-bit engine hash without sign extension.
    internal static uint SeedHash(Variant value) => unchecked((uint)GD.Hash(value));
    internal static ulong TextSeed(string text) =>
        BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    internal static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
    internal static double Lerp(double from, double to, double weight) => from + (to - from) * weight;

    internal static double SmoothMinimum(double first, double second, double blendWidth)
    {
        double overlap = Math.Max(0, blendWidth - Math.Abs(first - second)) / blendWidth;
        return Math.Min(first, second) - overlap * overlap * blendWidth * 0.25;
    }

    internal static double SmoothStep(double from, double to, double value)
    {
        double fraction = Math.Clamp((value - from) / (to - from), 0, 1);
        return fraction * fraction * (3 - 2 * fraction);
    }
}
