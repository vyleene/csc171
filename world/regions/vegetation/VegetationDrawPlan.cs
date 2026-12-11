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
    private const int Autumn = -1;
    private const int SharedPalette = 0;
    private sealed record VisualProp(StringName Species, Vector2 Height, int Weight, int Frames, bool Animated);
    private readonly Dictionary<(PropKind, int), VisualProp[]> _visuals = [];

    internal void ConfigurePalettes(Godot.Collections.Array<Godot.Collections.Dictionary> palettes)
    {
        _visuals.Clear();
        foreach (var palette in palettes)
        {
            var entries = palette["props"].AsGodotArray();
            var props = new VisualProp[entries.Count];
            for (int index = 0; index < entries.Count; index++)
            {
                var entry = entries[index].AsGodotArray();
                props[index] = new VisualProp(entry[0].AsStringName(), entry[1].AsVector2(),
                    entry[2].AsInt32(), entry[3].AsInt32(), entry[4].AsBool());
            }
            _visuals.Add(((PropKind)palette["kind"].AsInt32(), palette["palette"].AsInt32()), props);
        }
    }

    internal float[] BuildChunkPlan(Vector2I chunk, byte[] cells, bool fullDetail)
    {
        using var canopyRng = new Rng { Seed = TextSeed($"vegetation:{chunk.X},{chunk.Y}:{_seed}") };
        using var grassRng = fullDetail ? new Rng { Seed = SeedHash(new Vector3I(chunk.X, chunk.Y, _patches.Seed)) } : null;
        using var detailRng = fullDetail ? new Rng() : null;
        List<float> plan = [];
        var origin = chunk * ChunkSize;
        for (int local = 0; local < cells.Length; local++)
        {
            var cell = origin + new Vector2I(local % ChunkSize, local / ChunkSize);
            if (!_grid.Bounds.HasPoint(cell))
                continue;

            int index = _grid.Index(cell);
            int regionType = cells[local];
            byte flags = _placements[index];
            byte removed = _removed[index];
            if (!fullDetail)
            {
                AddLargeProps(plan, local, cell, regionType, flags, removed, canopyRng);
                continue;
            }

            var settings = _placementSettings[regionType];
            if (_visuals.ContainsKey((PropKind.Grass, regionType)))
            {
                if (grassRng.Randf() < Lerp(settings.GrassDensityMin, settings.GrassDensityMax, NearbyTreeDensity(cell)))
                    AddProp(plan, local, PropKind.Grass, regionType, grassRng);
            }
            if (_forage[index] != 0)
            {
                detailRng.Seed = ForageSeed(cell);
                detailRng.Randf(); // The plot roll precedes the original sprite draws.
                AddProp(plan, local, PropKind.Forage, regionType, detailRng, !_forageReadyAt.ContainsKey(cell), _forage[index] - 1);
            }
            else if (flags == Wood)
            {
                detailRng.Seed = WoodSeed(cell);
                AddProp(plan, local, PropKind.Wood, SharedPalette, detailRng, (removed & Wood) == 0);
            }
            else if (flags == 0)
            {
                if (!_visuals.ContainsKey((PropKind.Decor, regionType)))
                    continue;
                detailRng.Seed = SeedHash(new Vector3I(cell.X + 173, cell.Y - 347, _patches.Seed));
                if (detailRng.Randf() < settings.DecorChance)
                    AddProp(plan, local, PropKind.Decor, regionType, detailRng);
            }
            else
            {
                AddLargeProps(plan, local, cell, regionType, flags, removed, canopyRng);
            }
        }
        return plan.ToArray();
    }

    private void AddLargeProps(List<float> plan, int local, Vector2I cell, int regionType, byte flags, byte removed, Rng rng)
    {
        if ((flags & (Tree | Brush | Stone)) == 0)
            return;

        int palette = VegetationPalette(cell, regionType);
        if ((flags & Tree) != 0)
            AddProp(plan, local, PropKind.Tree, palette, rng, (removed & Tree) == 0);
        if ((flags & Brush) != 0)
            AddProp(plan, local, PropKind.Brush, palette, rng, (removed & Brush) == 0);
        if ((flags & Stone) != 0)
            AddProp(plan, local, PropKind.Stone, SharedPalette, rng, (removed & Stone) == 0);
    }

    private int VegetationPalette(Vector2I cell, int regionType)
    {
        if (regionType == (int)RegionType.Plains &&
            _patches.GetNoise2Dv((Vector2)cell * 0.70f + new Vector2(317, -241)) > _autumnPatchThreshold)
            return Autumn;
        return regionType;
    }

    private double NearbyTreeDensity(Vector2I cell)
    {
        const int radius = 2;
        var first = (cell - Vector2I.One * radius).Max(_grid.Bounds.Position);
        var end = (cell + Vector2I.One * (radius + 1)).Min(_grid.Bounds.End);
        int width = end.X - first.X;
        int trees = 0;
        for (int y = first.Y; y < end.Y; y++)
        {
            int row = _grid.Index(new Vector2I(first.X, y));
            for (int index = row; index < row + width; index++)
            {
                if ((_placements[index] & Tree) != 0)
                    trees++;
            }
        }
        return (double)trees / (width * (end.Y - first.Y));
    }

    private void AddProp(List<float> plan, int cell, PropKind kind, int palette, Rng rng, bool visible = true, int choice = -1)
    {
        var props = _visuals[(kind, palette)];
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
        // Depleted props still consume every draw, keeping the remaining sprites stable.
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
        plan.Add(visible ? 1 : 0);
    }
}
