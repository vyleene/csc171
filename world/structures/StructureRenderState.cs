using System.Collections.Generic;
using Godot;
using Kinfield.People;

namespace Kinfield.Structures;

internal static class StructureRenderState
{
    internal static Godot.Collections.Dictionary<Vector2I, int> FarmPlots(HumanFarms farms)
    {
        Godot.Collections.Dictionary<Vector2I, int> plots = new();
        foreach (var (tile, plot) in farms.Plots)
            plots.Add(tile, (int)plot.Stage | ((farms.SharedEdges(tile, plot.Field) | plot.Gate) << 2));
        return plots;
    }

    internal static Godot.Collections.Dictionary<Vector2I, int> Paths(VillageLayout layout)
    {
        Godot.Collections.Dictionary<Vector2I, int> paths = new();
        foreach (var tile in layout.Roads.Keys)
            paths.Add(tile, layout.PathMask(tile));
        return paths;
    }

    internal static Godot.Collections.Dictionary<Vector2I, int> Villages(IEnumerable<HumanVillage> villages)
    {
        Godot.Collections.Dictionary<Vector2I, int> sites = new();
        // A stockpile is -1. Houses use 0–11 and town halls 12–20. The smithy uses 21–23.
        foreach (var village in villages)
        {
            if (village.TownHall is not { Complete: true })
                sites.Add(village.FoundingSite, -1);
            if (village.TownHall is { } hall)
                sites.Add(hall.Access, ConstructionProfiles.Houses.Count * 3 + BuildingTexture(hall, village.Pending));
            if (village.Smithy is { } forge)
                sites.Add(forge.Access, 21 + BuildingTexture(forge, village.ProjectFor(forge)));
            foreach (var depot in village.Depots)
                sites.Add(depot, -1);
            foreach (var home in village.Homes)
                sites.Add(home.Access, BuildingTexture(home, village.ProjectFor(home)));
        }
        return sites;
    }

    private static int BuildingTexture(HumanVillage.Building building, HumanVillage.Construction project)
    {
        // An upgrade leaves the completed building visible until the new frame is built.
        if (project?.Building == building && (!building.Complete || project.Stages > 0))
            return (project.Tier - 1) * 3 + project.Stages;
        return (building.Tier - 1) * 3 + 2;
    }
}
