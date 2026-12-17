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
    private enum PropKind { Grass, Forage, Wood, Decor, Tree, Brush, Stone, Ore }
    private const int SharedPalette = 0;
    private readonly record struct VisualProp(Vector2 Height, int Weight, int Frames, bool Animated);
    [NonSerialized] private VisualProp[,][] _visuals = new VisualProp[0, 0][];

    internal void ConfigurePalettes(Godot.Collections.Array<Godot.Collections.Dictionary> palettes, int regionCount)
    {
        _visuals = new VisualProp[(int)PropKind.Ore + 1, regionCount][];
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
        using var cellRng = new Rng();
        using var grassRng = fullDetail ? new Rng { Seed = SeedHash(new Vector3I(chunk.X, chunk.Y, _patchSeed)) } : null;
        using var detailRng = fullDetail ? new Rng() : null;
        using var coverNoise = fullDetail ? new FastNoiseLite
        {
            Seed = _patchSeed,
            Frequency = 0.11f,
            FractalOctaves = 2,
        } : null;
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
                if (flags == Ore)
                {
                    cellRng.Seed = SeedHash(new Vector2I(index, _patchSeed));
                    int frame = (int)_ores[index] * 4 + cellRng.RandiRange(0, 3);
                    AddProp(plan, local, PropKind.Ore, SharedPalette, Palette(PropKind.Ore, SharedPalette),
                        cellRng, choice: 0, fixedFrame: frame);
                    continue;
                }
                // A falling tree is already harvested in the simulation, but still needs a sprite.
                bool sapling = _saplings.Contains(index);
                bool hideHarvest = !sapling && _harvested.Contains(index) && !_fallStartedAt.ContainsKey(index);
                // Planted trees use a cell seed, leaving neighboring canopies unchanged.
                var treeRng = canopyRng;
                if ((flags & Planted) != 0)
                {
                    treeRng = cellRng;
                    treeRng.Seed = SeedHash(new Vector3I(index, _patchSeed, Planted));
                }
                if (!fullDetail)
                {
                    AddLargeProps(plan, local, regionType, flags, treeRng, hideHarvest, sapling, index);
                    continue;
                }

                var cell = new Vector2I(area.Position.X + x, y);
                int forage = _forage[index];
                if (forage == 0 && (flags & (Stone | Wood)) == 0)
                    AddGroundCover(plan, local, cell, regionType, (flags & Planted) != 0 ? (byte)0 : flags,
                        coverNoise, grassRng, detailRng);

                if (forage != 0)
                {
                    detailRng.Seed = ForageSeed(cell);
                    detailRng.Randf(); // The plot roll precedes the original sprite draws.
                    AddProp(plan, local, PropKind.Forage, regionType, Palette(PropKind.Forage, regionType), detailRng, forage - 1);
                }
                else if (flags == Wood && !hideHarvest)
                {
                    detailRng.Seed = WoodSeed(cell);
                    AddProp(plan, local, PropKind.Wood, SharedPalette, Palette(PropKind.Wood, SharedPalette), detailRng);
                }
                else if (flags != 0)
                {
                    AddLargeProps(plan, local, regionType, flags, treeRng, hideHarvest, sapling, index);
                }
            }
        }
        return plan.ToArray();
    }

    private void AddLargeProps(List<float> plan, int local, int regionType, byte flags, Rng rng,
        bool hideHarvest, bool sapling, int index)
    {
        if ((flags & Tree) != 0)
        {
            int start = plan.Count;
            AddProp(plan, local, PropKind.Tree, regionType, Palette(PropKind.Tree, regionType), rng,
                sizeScale: sapling ? 0.35f : 1f);
            // Keep consuming the original seeded draws so neighboring plants don't change.
            if (hideHarvest && _stumps.ContainsKey(index))
                plan[start + 4] = -1; // Stump frame; retain the original tree's jitter.
            else if (hideHarvest)
                plan.RemoveRange(start, plan.Count - start);
        }
        if ((flags & Brush) != 0)
            AddProp(plan, local, PropKind.Brush, regionType, Palette(PropKind.Brush, regionType), rng);
        if ((flags & Stone) != 0)
            AddProp(plan, local, PropKind.Stone, SharedPalette, Palette(PropKind.Stone, SharedPalette), rng);
    }

    private void AddGroundCover(List<float> plan, int local, Vector2I cell, int regionType, byte flags,
        FastNoiseLite noise, Rng grassRng, Rng detailRng)
    {
        var grass = Palette(PropKind.Grass, regionType);
        var decor = Palette(PropKind.Decor, regionType);
        if (grass == null && decor == null)
            return;

        // World-space samples carry the same patches across chunk boundaries.
        double cover = SmoothStep(-0.32, 0.22, noise.GetNoise2D(cell.X, cell.Y));
        var settings = _placementSettings[regionType];
        double grassChance = Lerp(settings.GrassDensityMin, settings.GrassDensityMax, cover);
        if (grass != null && grassRng.Randf() < grassChance * (flags == 0 ? 1.0 : 0.70))
            AddProp(plan, local, PropKind.Grass, regionType, grass, grassRng, sizeScale: (float)Lerp(0.88, 1.12, cover));

        if (flags != 0 || decor == null || settings.DecorChance <= 0)
            return;

        // Ferns, flowers, and other accents form smaller pockets, not a copy of the grass pattern.
        double pocket = SmoothStep(-0.28, 0.28, noise.GetNoise2D(cell.X * 1.8f + 173, cell.Y * 1.8f - 347));
        double decorChance = settings.DecorChance * Lerp(0.20, 1.0, 0.40 * cover + 0.60 * pocket);
        detailRng.Seed = SeedHash(new Vector3I(cell.X + 173, cell.Y - 347, _patchSeed));
        if (detailRng.Randf() < decorChance)
            AddProp(plan, local, PropKind.Decor, regionType, decor, detailRng);
    }

    private static void AddProp(List<float> plan, int cell, PropKind kind, int palette, VisualProp[] props, Rng rng,
        int choice = -1, float sizeScale = 1f, int fixedFrame = -1)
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
        int frame = fixedFrame >= 0 ? fixedFrame : rng.RandiRange(0, prop.Frames - 1);
        float height = rng.RandfRange(prop.Height.X, prop.Height.Y) * sizeScale;
        float progress = prop.Animated ? rng.Randf() : 0;
        float spread = kind is PropKind.Grass or PropKind.Decor ? 0.27f : 0.16f;
        if (kind == PropKind.Ore)
            spread = 0.06f;
        float jitterX = rng.RandfRange(-spread, spread);
        float jitterY = rng.RandfRange(-spread, spread);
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
