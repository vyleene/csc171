using System;
using System.Collections.Generic;
using Godot;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Terrain;

internal static class TerrainProvinces
{
    private const double SmallPatchFraction = 12.0 / (256 * 256);
    private const double ForestPocketFraction = 96.0 / (256 * 256);
    private static readonly byte[] Accents = [(byte)RegionType.Savanna, (byte)RegionType.Tundra, (byte)RegionType.BirchWoods];
    private static readonly int RegionTypeCount = Enum.GetValues<RegionType>().Length;

    private sealed class Site(int firstCell)
    {
        internal readonly int FirstCell = firstCell;
        internal readonly Dictionary<int, int> Edges = [];
        internal int Area;
        internal float CenterDistance = float.PositiveInfinity;
        internal byte Type = (byte)RegionType.Forest;
    }

    private readonly record struct Landmass(List<int> Sites, int Area, int Core);

    internal static void Paint(TerrainGrid grid, byte[] types, Vector2I[] samples, int seed)
    {
        var labels = new int[types.Length];
        Array.Fill(labels, -1);
        List<int> cells = [];
        var sites = BuildGraph(grid, types, samples, labels, cells);
        if (sites.Count == 0)
            return;

        var landmasses = CollectLandmasses(sites);
        var mainland = landmasses[0];
        foreach (var landmass in landmasses)
        {
            if (landmass.Area > mainland.Area)
                mainland = landmass;
        }
        mainland.Sites.Sort(); // Candidate order determines which RNG roll each site gets.

        using var rng = new RandomNumberGenerator { Seed = unchecked((ulong)(long)seed) };
        Span<byte> palette = stackalloc byte[Accents.Length];
        Accents.CopyTo(palette);
        for (int index = palette.Length - 1; index > 0; index--)
        {
            int other = rng.RandiRange(0, index);
            (palette[index], palette[other]) = (palette[other], palette[index]);
        }

        int openArea = mainland.Area;
        openArea -= GrowProvince(sites, mainland, openArea, palette[0], mainland.Area * rng.RandfRange(0.26f, 0.36f), rng);
        openArea -= GrowProvince(sites, mainland, openArea, palette[1], mainland.Area * rng.RandfRange(0.13f, 0.20f), rng);
        if (rng.Randf() < 0.65f)
            GrowProvince(sites, mainland, openArea, palette[2], mainland.Area * rng.RandfRange(0.06f, 0.10f), rng);

        // Offshore patches get one biome even when they cross site boundaries.
        int minIslandArea = Math.Max(6, mainland.Area / 100);
        foreach (var landmass in landmasses)
        {
            if (landmass.Sites == mainland.Sites || landmass.Area < minIslandArea)
                continue;
            uint roll = SeedHash(new Vector2I(seed, sites[landmass.Sites[0]].FirstCell)) % 4;
            if (roll == 0)
                continue;
            foreach (int site in landmass.Sites)
                sites[site].Type = Accents[roll - 1];
        }

        for (int index = 0; index < labels.Length; index++)
        {
            if (labels[index] >= 0)
                types[index] = sites[labels[index]].Type;
        }
        cells.Clear();
        RefineEdges(grid, types, labels, cells);
    }

    private static List<Site> BuildGraph(TerrainGrid grid, byte[] types, Vector2I[] samples, int[] labels, List<int> cells)
    {
        List<Site> sites = [];
        for (int start = 0; start < types.Length; start++)
        {
            if (types[start] != (byte)RegionType.Forest || labels[start] >= 0)
                continue;

            // Split disconnected pieces of a Voronoi site so water never creates a graph link.
            var site = new Site(start);
            cells.Clear();
            Flood(grid, types, labels, cells, start, sites.Count, samples);
            foreach (int index in cells)
                site.CenterDistance = Math.Min(site.CenterDistance, grid.Sample(grid.CellAt(index)).LengthSquared());
            site.Area = cells.Count;
            sites.Add(site);
        }

        int width = grid.Size.X;
        for (int index = 0; index < labels.Length; index++)
        {
            int site = labels[index];
            if (site < 0)
                continue;
            if (index % width != 0)
                Link(site, labels[index - 1]);
            if (index >= width)
                Link(site, labels[index - width]);
        }
        return sites;

        void Link(int first, int second)
        {
            if (second < 0 || first == second)
                return;
            var edges = sites[first].Edges;
            edges[second] = sites[second].Edges[first] = edges.GetValueOrDefault(second) + 1;
        }
    }

    private static List<Landmass> CollectLandmasses(List<Site> sites)
    {
        List<Landmass> landmasses = [];
        var visited = new bool[sites.Count];
        for (int start = 0; start < sites.Count; start++)
        {
            if (visited[start])
                continue;

            List<int> members = [start];
            visited[start] = true;
            int area = 0;
            int core = start;
            for (int cursor = 0; cursor < members.Count; cursor++)
            {
                int id = members[cursor];
                var site = sites[id];
                area += site.Area;
                if (site.CenterDistance < sites[core].CenterDistance ||
                    (site.CenterDistance == sites[core].CenterDistance && id < core))
                    core = id;
                foreach (int neighbor in site.Edges.Keys)
                {
                    if (visited[neighbor])
                        continue;
                    visited[neighbor] = true;
                    members.Add(neighbor);
                }
            }
            landmasses.Add(new Landmass(members, area, core));
        }
        return landmasses;
    }

    private static int GrowProvince(List<Site> sites, Landmass mainland, int openArea, byte type, double target,
        RandomNumberGenerator rng)
    {
        Dictionary<int, int> frontier = [];
        List<int> province = [];
        List<int> best = [];
        List<int> pending = [];
        var inProvince = new bool[sites.Count];
        var visitStamp = new int[sites.Count];
        double edgeScale = Math.Sqrt(target);
        double maxStartArea = target * 1.5;
        double bestScore = double.PositiveInfinity;
        int bestArea = 0;
        foreach (int start in mainland.Sites)
        {
            int area = sites[start].Area;
            if (start == mainland.Core || sites[start].Type != (byte)RegionType.Forest || area > maxStartArea)
                continue;

            foreach (int id in province)
                inProvince[id] = false;
            province.Clear();
            frontier.Clear();
            AddToProvince(start);
            while (area < target)
            {
                double remainingTarget = target - area;
                int next = -1;
                double bestGrowth = double.NegativeInfinity;
                foreach (var (neighbor, edgeLength) in frontier)
                {
                    double gap = Math.Abs(remainingTarget - sites[neighbor].Area);
                    if (gap >= remainingTarget)
                        continue;
                    double growth = -gap / target + Math.Min(edgeLength / edgeScale, 1) * 0.12;
                    if (growth > bestGrowth || (growth == bestGrowth && neighbor < next))
                    {
                        next = neighbor;
                        bestGrowth = growth;
                    }
                }
                if (next < 0)
                    break;

                AddToProvince(next);
                area += sites[next].Area;
            }

            int remaining = openArea - area;
            int stranded = remaining - ConnectedCoreArea(start + 1);
            double score = Math.Abs(target - area) / target + 2.0 * stranded / remaining + rng.Randf() * 0.09;
            if (score < bestScore)
            {
                best.Clear();
                best.AddRange(province);
                bestScore = score;
                bestArea = area;
            }
        }

        foreach (int site in best)
            sites[site].Type = type;
        return bestArea;

        void AddToProvince(int id)
        {
            province.Add(id);
            inProvince[id] = true;
            frontier.Remove(id);
            foreach (var (neighbor, length) in sites[id].Edges)
            {
                if (neighbor != mainland.Core && sites[neighbor].Type == (byte)RegionType.Forest && !inProvince[neighbor])
                    frontier[neighbor] = frontier.GetValueOrDefault(neighbor) + length;
            }
        }

        int ConnectedCoreArea(int stamp)
        {
            // Penalize cuts that would strand land away from the forest core.
            pending.Clear();
            pending.Add(mainland.Core);
            visitStamp[mainland.Core] = stamp;
            int area = 0;
            for (int cursor = 0; cursor < pending.Count; cursor++)
            {
                var site = sites[pending[cursor]];
                area += site.Area;
                foreach (int neighbor in site.Edges.Keys)
                {
                    if (visitStamp[neighbor] == stamp || inProvince[neighbor] || sites[neighbor].Type != (byte)RegionType.Forest)
                        continue;
                    visitStamp[neighbor] = stamp;
                    pending.Add(neighbor);
                }
            }
            return area;
        }
    }

    private static void Flood(TerrainGrid grid, byte[] types, int[] labels, List<int> cells,
        int start, int label, ReadOnlySpan<Vector2I> sites = default)
    {
        byte type = types[start];
        var site = sites.IsEmpty ? default : sites[start];
        int first = cells.Count;
        cells.Add(start);
        labels[start] = label;
        Span<int> neighbors = stackalloc int[4];
        for (int cursor = first; cursor < cells.Count; cursor++)
        {
            int count = grid.CardinalNeighbors(cells[cursor], neighbors);
            foreach (int adjacent in neighbors[..count])
            {
                if (labels[adjacent] >= 0 || types[adjacent] != type || (!sites.IsEmpty && sites[adjacent] != site))
                    continue;
                labels[adjacent] = label;
                cells.Add(adjacent);
            }
        }
    }

    private static void RefineEdges(TerrainGrid grid, byte[] regionTypes, int[] labels, List<int> cells)
    {
        int minArea = Math.Max(2, (int)Math.Ceiling(SmallPatchFraction * grid.CellCount));
        int forestPocketArea = Math.Max(minArea, (int)Math.Ceiling(ForestPocketFraction * grid.CellCount));
        Array.Fill(labels, -1);
        List<int> starts = [0];

        // Group tiles by four-way land connectivity; offshore islands don't inherit across water.
        for (int index = 0; index < regionTypes.Length; index++)
        {
            if (labels[index] >= 0 || !TerrainKernel.IsInland(regionTypes[index]))
                continue;
            Flood(grid, regionTypes, labels, cells, index, starts.Count - 1);
            starts.Add(cells.Count);
        }

        Span<int> sharedEdges = stackalloc int[RegionTypeCount];
        for (int component = 0; component < starts.Count - 1; component++)
        {
            int start = starts[component];
            int end = starts[component + 1];
            int type = regionTypes[cells[start]];
            bool isLargerPatch = end - start >= minArea;
            if (isLargerPatch && (type != (int)RegionType.Forest || end - start >= forestPocketArea))
                continue;
            sharedEdges.Clear();
            int neighboringTypes = 0;
            for (int cursor = start; cursor < end; cursor++)
            {
                var cell = grid.CellAt(cells[cursor]);
                foreach (var direction in TerrainGrid.Neighbors)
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
                // Absorb a larger forest pocket only when one other biome surrounds it.
                if (isLargerPatch && neighboringTypes != candidateType)
                    continue;
                replacement = candidate;
            }
            for (int cursor = start; cursor < end; cursor++)
                regionTypes[cells[cursor]] = (byte)replacement;
        }
    }
}
