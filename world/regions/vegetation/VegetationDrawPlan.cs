using System;
using System.Collections.Generic;
using Godot;
using Rng = Godot.RandomNumberGenerator;
using static Kinfield.Terrain.TerrainGrid;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Regions;

internal sealed partial class VegetationKernel
{
    // Keep the kind IDs and packed record layout aligned with draw_props.gd and prop_catalog.gd.
    private enum PropKind { Grass, Forage, Wood, Decor, Tree, Brush, Stone }
    private const int SharedPalette = 0;
    private readonly record struct VisualProp(Vector2 Height, int Weight, int Frames, bool Animated);
    private VisualProp[,][] _visuals = new VisualProp[0, 0][];

    internal void ConfigurePalettes(Godot.Collections.Array<Godot.Collections.Dictionary> palettes, int regionCount)
    {
        _visuals = new VisualProp[(int)PropKind.Stone + 1, regionCount][];
        foreach (var palette in palettes)
        {
            var entries = palette["props"].AsGodotArray();
            if (entries.Count == 0)
                continue;
            var props = new VisualProp[entries.Count];
            for (int index = 0; index < entries.Count; index++)
            {
                var entry = entries[index].AsGodotArray();
                props[index] = new VisualProp(entry[0].AsVector2(), entry[1].AsInt32(),
                    entry[2].AsInt32(), entry[3].AsBool());
            }
            _visuals[palette["kind"].AsInt32(), palette["palette"].AsInt32()] = props;
        }
    }

    private VisualProp[] Palette(PropKind kind, int index) => _visuals[(int)kind, index];

    internal float[] BuildChunkPlan(Vector2I chunk, byte[] cells, bool fullDetail)
    {
        using var canopyRng = new Rng { Seed = TextSeed($"vegetation:{chunk.X},{chunk.Y}:{_seed}") };
        using var grassRng = fullDetail ? new Rng { Seed = SeedHash(new Vector3I(chunk.X, chunk.Y, _patchSeed)) } : null;
        using var detailRng = fullDetail ? new Rng() : null;
        List<float> plan = [];
        var origin = chunk * ChunkSize;
        var area = _grid.Bounds.Intersection(new Rect2I(origin, new Vector2I(ChunkSize, ChunkSize)));
        int width = area.Size.X;
        for (int y = area.Position.Y; y < area.End.Y; y++)
        {
            int row = _grid.Index(new Vector2I(area.Position.X, y));
            int localRow = (y - origin.Y) * ChunkSize + area.Position.X - origin.X;
            for (int x = 0; x < width; x++)
            {
                int index = row + x;
                int local = localRow + x;
                int regionType = cells[local];
                byte flags = _placements[index];
                if (!fullDetail)
                {
                    AddLargeProps(plan, local, regionType, flags, canopyRng);
                    continue;
                }

                var cell = new Vector2I(area.Position.X + x, y);
                var settings = _placementSettings[regionType];
                var grass = Palette(PropKind.Grass, regionType);
                if (grass != null && RollGrass(cell, index, settings, grassRng))
                    AddProp(plan, local, PropKind.Grass, regionType, grass, grassRng);

                int forage = _forage[index];
                if (forage != 0)
                {
                    detailRng.Seed = ForageSeed(cell);
                    detailRng.Randf(); // The plot roll precedes the original sprite draws.
                    AddProp(plan, local, PropKind.Forage, regionType, Palette(PropKind.Forage, regionType), detailRng, forage - 1);
                }
                else if (flags == Wood)
                {
                    detailRng.Seed = WoodSeed(cell);
                    AddProp(plan, local, PropKind.Wood, SharedPalette, Palette(PropKind.Wood, SharedPalette), detailRng);
                }
                else if (flags == 0)
                {
                    var decor = Palette(PropKind.Decor, regionType);
                    if (decor == null || settings.DecorChance <= 0)
                        continue;
                    detailRng.Seed = SeedHash(new Vector3I(cell.X + 173, cell.Y - 347, _patchSeed));
                    if (detailRng.Randf() < settings.DecorChance)
                        AddProp(plan, local, PropKind.Decor, regionType, decor, detailRng);
                }
                else
                {
                    AddLargeProps(plan, local, regionType, flags, canopyRng);
                }
            }
        }
        return plan.ToArray();
    }

    private void AddLargeProps(List<float> plan, int local, int regionType, byte flags, Rng rng)
    {
        if ((flags & Tree) != 0)
            AddProp(plan, local, PropKind.Tree, regionType, Palette(PropKind.Tree, regionType), rng);
        if ((flags & Brush) != 0)
            AddProp(plan, local, PropKind.Brush, regionType, Palette(PropKind.Brush, regionType), rng);
        if ((flags & Stone) != 0)
            AddProp(plan, local, PropKind.Stone, SharedPalette, Palette(PropKind.Stone, SharedPalette), rng);
    }

    private bool RollGrass(Vector2I cell, int index, PlacementSettings settings, Rng rng)
    {
        double roll = rng.Randf();
        double sparse = settings.GrassDensityMin;
        double dense = settings.GrassDensityMax;
        // The density is in [0, 1]. Only count trees if the result depends on their density.
        if (roll < Math.Min(sparse, dense))
            return true;
        return roll < Math.Max(sparse, dense) && roll < Lerp(sparse, dense, NearbyTreeDensity(cell, index));
    }

    private double NearbyTreeDensity(Vector2I cell, int index)
    {
        const int radius = 2;
        var bounds = _grid.Bounds;
        int left = Math.Min(radius, cell.X - bounds.Position.X);
        int right = Math.Min(radius, bounds.End.X - cell.X - 1);
        int top = Math.Min(radius, cell.Y - bounds.Position.Y);
        int bottom = Math.Min(radius, bounds.End.Y - cell.Y - 1);
        int width = left + right + 1;
        int height = top + bottom + 1;
        int stride = _grid.Size.X;
        int start = index - top * stride - left;
        int trees = 0;
        for (int row = start; row < start + height * stride; row += stride)
        {
            for (int neighbor = row; neighbor < row + width; neighbor++)
                trees += _placements[neighbor] & Tree;
        }
        return (double)trees / (width * height);
    }

    private static void AddProp(List<float> plan, int cell, PropKind kind, int palette, VisualProp[] props, Rng rng,
        int choice = -1)
    {
        if (choice < 0)
        {
            int roll = rng.RandiRange(0, 99);
            for (choice = 0; choice < props.Length - 1; choice++)
            {
                roll -= props[choice].Weight;
                if (roll < 0)
                    break;
            }
        }
        var prop = props[choice];
        int frame = rng.RandiRange(0, prop.Frames - 1);
        float height = rng.RandfRange(prop.Height.X, prop.Height.Y);
        float progress = prop.Animated ? rng.Randf() : 0;
        float jitterX = rng.RandfRange(-0.16f, 0.16f);
        float jitterY = rng.RandfRange(-0.16f, 0.16f);
        plan.Add(cell);
        plan.Add((int)kind);
        plan.Add(palette);
        plan.Add(choice);
        plan.Add(frame);
        plan.Add(height);
        plan.Add(progress);
        plan.Add(jitterX);
        plan.Add(jitterY);
    }
}
