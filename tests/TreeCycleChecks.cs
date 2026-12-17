#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Chunks;
using Kinfield.People;
using Kinfield.Regions;
using Kinfield.Terrain;
using Profiles = Godot.Collections.Array<Godot.Collections.Dictionary>;

namespace Kinfield.Tests;

public sealed partial class TreeCycleChecks : RefCounted
{
    public bool Check(Profiles profiles, Profiles palettes)
    {
        const string seed = "kinfield";
        const double year = HumanLife.SecondsPerYear;
        var size = Vector2I.One * 128;
        var terrain = new TerrainKernel(seed, size);
        var vegetation = new VegetationKernel();
        vegetation.ConfigurePalettes(palettes, profiles.Count);
        vegetation.Initialize(seed, terrain, profiles);
        var restored = new HashSet<Vector2I>();
        bool occupied = false;
        vegetation.EnableRegrowth((_, _) => !occupied, tile => restored.Add(tile));
        var trees = Enumerable.Range(0, terrain.Grid.CellCount).Where(vegetation.HasTreeAtIndex)
            .Select(terrain.Grid.CellAt).Take(500).ToArray();
        var plot = Enumerable.Range(0, terrain.Grid.CellCount).Select(terrain.Grid.CellAt)
            .First(tile => (RegionType)terrain.RegionTypeAt(tile) == RegionType.Forest
                && vegetation.SparsePlantingSite(tile));
        if (!vegetation.PlantTree(plot, null) || vegetation.PlantTree(plot, null)) return false;
        foreach (var tree in trees)
            if (vegetation.TakeMaterial(HumanResource.Tree, tree, clearing: tree == trees[0]) != "wood")
                return false;

        occupied = true;
        vegetation.AdvanceTreeFalls(year);
        if (trees.Any(vegetation.BlocksGroundTravel)) return false;
        int visibleStumps = 0;
        const int side = TerrainGrid.ChunkSize;
        foreach (var chunk in trees.Select(t => TerrainGrid.FloorCell((Vector2)t / side)).Distinct())
        {
            var cells = new byte[side * side];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = (byte)terrain.RegionTypeAt(chunk * side + new Vector2I(i % side, i / side));
            var plan = vegetation.BuildChunkPlan(chunk, cells, false);
            for (int i = 0; i < plan.Length; i += 9)
                if (plan[i + 4] == -1) visibleStumps++;
        }
        occupied = false;
        vegetation.AdvanceTreeFalls(year);
        var sprouts = trees.Where(vegetation.BlocksGroundTravel).ToHashSet();
        if (visibleStumps != sprouts.Count) return false;
        GD.Print($"Sprouted: {sprouts.Count} of {trees.Length - 1} ordinary cuts.");
        if (sprouts.Contains(trees[0]) || sprouts.Count < trees.Length * 0.4 || sprouts.Count > trees.Length * 0.6)
            return false;
        vegetation.AdvanceTreeFalls(48 * year - 1);
        if (restored.Count != 0 || !vegetation.BlocksGroundTravel(plot)) return false;
        vegetation.AdvanceTreeFalls(1);
        sprouts.Add(plot);
        if (!restored.SetEquals(sprouts) || sprouts.Any(tile => !vegetation.HasMaterial(HumanResource.Tree, tile)))
            return false;
        vegetation.AdvanceTreeFalls(100 * year);
        if (trees.Any(tile => vegetation.HasMaterial(HumanResource.Tree, tile) != sprouts.Contains(tile)))
            return false;

        using var world = new WorldChunks();
        world.ConfigureRegions(profiles, palettes);
        world.Generate(seed, size, 22);
        var humans = world.GetHumans().Environment;
        var deadlines = new Dictionary<HumanVillage, double>();
        int planted = 0;
        for (int i = 0; i < 10 * year; i++)
        {
            world.AdvanceSteps(1.0 / 60, 60);
            foreach (var village in humans.Villages)
            {
                double due = village.NextTreePlanting;
                // A merger can inherit another village's deadline without planting.
                if (deadlines.TryGetValue(village, out double previous) && due != previous
                    && due - HumanVillage.PlantingInterval > humans.Time - 1)
                {
                    if (due - previous < HumanVillage.PlantingInterval) return false;
                    planted++;
                }
                deadlines[village] = due;
            }
        }
        GD.Print($"Village plantings in ten years: {planted}.");
        return planted > 0;
    }
}
#endif
