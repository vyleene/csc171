using System;
using System.Collections.Generic;
using Godot;
using OrderedEdges = Godot.Collections.Dictionary<Godot.Vector2I, int>;

namespace Kinfield.Terrain;

internal static class TerrainProvinces
{
    internal sealed class Region
    {
        internal int Area { get; set; }
        internal OrderedEdges Edges { get; } = new();
    }

    internal static int Allocate(Dictionary<Vector2I, Region> regions, Dictionary<Vector2I, byte> assignments,
        byte regionType, double target, RandomNumberGenerator rng, bool preserveOpenLand = false, int avoidBorderWith = -1)
    {
        if (target <= 0)
            return 0;
        List<Vector2I> bestProvince = [];
        int bestArea = 0;
        double bestScore = double.PositiveInfinity;
        Dictionary<Vector2I, Region> available = [];
        foreach (var (key, region) in regions)
        {
            if (!assignments.ContainsKey(key))
                available.Add(key, region);
        }

        foreach (var (start, region) in available)
        {
            List<Vector2I> province = [start];
            // A frontier may add keys after removing others. Keep Godot's insertion order for ties.
            var frontier = region.Edges.Duplicate();
            int area = region.Area;
            while (area < target)
            {
                var next = Vector2I.Zero;
                double bestGrowth = double.NegativeInfinity;
                foreach (var (neighbor, edgeLength) in frontier)
                {
                    if (!available.TryGetValue(neighbor, out var candidate) || province.Contains(neighbor))
                        continue;
                    double newGap = Math.Abs(target - area - candidate.Area);
                    if (newGap >= target - area)
                        continue;
                    double growth = -newGap / target + Math.Min(edgeLength, 12) * 0.01;
                    if (growth > bestGrowth)
                    {
                        next = neighbor;
                        bestGrowth = growth;
                    }
                }
                if (double.IsNegativeInfinity(bestGrowth))
                    break;
                province.Add(next);
                area += regions[next].Area;
                frontier.Remove(next);
                foreach (var (neighbor, length) in regions[next].Edges)
                {
                    frontier.TryGetValue(neighbor, out int current);
                    frontier[neighbor] = current + length;
                }
            }

            double score = Math.Abs(target - area) / target;
            if (avoidBorderWith >= 0)
                score += SharedBorderPenalty(frontier, province, assignments, avoidBorderWith);
            score += rng.Randf() * 0.04;
            if (preserveOpenLand)
                score += RemainingLandFragmentation(available, province);
            if (score < bestScore)
            {
                bestProvince = province;
                bestArea = area;
                bestScore = score;
            }
        }
        foreach (var key in bestProvince)
            assignments[key] = regionType;
        return bestArea;
    }

    private static double SharedBorderPenalty(OrderedEdges frontier, List<Vector2I> province,
        Dictionary<Vector2I, byte> assignments, int regionType)
    {
        int shared = 0;
        int perimeter = 0;
        foreach (var (neighbor, edgeLength) in frontier)
        {
            if (province.Contains(neighbor))
                continue;
            perimeter += edgeLength;
            if (assignments.TryGetValue(neighbor, out byte assigned) && assigned == regionType)
                shared += edgeLength;
        }
        return 0.30 * shared / Math.Max(1, perimeter);
    }

    private static double RemainingLandFragmentation(Dictionary<Vector2I, Region> regions, List<Vector2I> province)
    {
        HashSet<Vector2I> openRegions = [];
        int totalArea = 0;
        foreach (var (key, region) in regions)
        {
            if (province.Contains(key))
                continue;
            openRegions.Add(key);
            totalArea += region.Area;
        }
        int largest = 0;
        Stack<Vector2I> pending = new();
        foreach (var start in regions.Keys)
        {
            if (!openRegions.Remove(start))
                continue;
            pending.Push(start);
            int area = 0;
            while (pending.TryPop(out var key))
            {
                area += regions[key].Area;
                foreach (var neighbor in regions[key].Edges.Keys)
                {
                    if (openRegions.Remove(neighbor))
                        pending.Push(neighbor);
                }
            }
            largest = Math.Max(largest, area);
        }
        return (double)(totalArea - largest) / Math.Max(1, totalArea);
    }
}
