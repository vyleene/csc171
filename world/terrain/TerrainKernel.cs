using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using Godot;
using Rng = Godot.RandomNumberGenerator;
using Region = Kinfield.Terrain.TerrainProvinces.Region;
using SHA256 = System.Security.Cryptography.SHA256;
using static Kinfield.Terrain.TerrainGrid;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Terrain;

internal sealed class TerrainKernel
{
    private const float RegionSpacing = 88;
    private const float RegionEdgeWarp = 32;
    private const double DeepWaterLevel = -0.25;
    private const double ShallowDepth = 0.065;
    private const double MaxBeachHeight = 0.19;
    private const int MinShoreTiles = 1;
    private const int MaxShoreTiles = 3;
    private const int MaxExtraBeachTiles = 2;
    private const double MaxSandBridgeHeight = 0.085;
    private const double PlainsLandShare = 0.50;
    private const double SavannaWarmLandShare = 0.50;
    private const double DesertRemainingWarmLandShare = 0.50;
    private const double SnowLandShare = 1.0 / 6.0;
    private const double MinSnowDistance = 122.0;
    private const double SnowBoundaryWarp = 12.0;
    private static readonly Vector2 WarpOffset = new(703, -319);
    private static readonly Vector2I[] ChannelAxes = [Vector2I.Right, Vector2I.Down, new(1, 1), new(1, -1)];

    private readonly Dictionary<Vector2I, Vector2> _regionCenters = [];
    private readonly Dictionary<Vector2I, byte> _warmAssignments = [];
    private readonly Dictionary<Vector2I, byte> _snowAssignments = [];
    private readonly byte[] _regionTypes;
    private readonly TerrainLandforms _landforms;
    private readonly FastNoiseLite _regionWarp;
    private readonly int _regionSeed;

    internal TerrainGrid Grid { get; }
    internal TerrainTerraces Terraces { get; }
    internal ReadOnlySpan<byte> RegionTypes => _regionTypes;

    internal TerrainKernel(string worldSeed, Vector2I size)
    {
        Grid = new TerrainGrid(size.Clamp(Vector2I.One * 32, Vector2I.One * 512));
        _regionTypes = new byte[Grid.CellCount];

        // Text and numeric seeds take the same UTF-8, little-endian path.
        byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(worldSeed));
        _landforms = new TerrainLandforms(Grid, digest);
        _regionSeed = BinaryPrimitives.ReadInt32LittleEndian(digest.AsSpan(28));
        _regionWarp = TerrainLandforms.MakeNoise(_regionSeed, 0.014f, 2);
        PrepareRegionPlan();
        TerrainRegionEdges.Refine(Grid, _regionTypes);
        Terraces = new TerrainTerraces(this);
    }

    internal double TileSurfaceHeight(Vector2I cell) => _landforms.TileSurfaceHeight(cell);

    internal double UplandHeight(Vector2I cell) => _landforms.UplandHeight(cell);
    internal bool HasShoreBorder(Vector2I cell) => Terraces.HasShoreBorder(cell);

    internal static bool IsInland(int regionType) => (RegionType)regionType is
        RegionType.Plains or RegionType.Savanna or RegionType.Tundra or RegionType.Desert;
    internal int RegionTypeAt(Vector2I cell) =>
        Grid.Bounds.HasPoint(cell) ? _regionTypes[Grid.Index(cell)] : (int)RegionType.DeepOcean;

    private byte ClassifyTerrain(Vector2I cell)
    {
        double landHeight = _landforms.TileSurfaceHeight(cell);
        if (landHeight < DeepWaterLevel)
            return (byte)RegionType.DeepOcean;
        if (landHeight < 0)
            return landHeight >= -ShallowDepth ? (byte)RegionType.Coast : (byte)RegionType.Ocean;
        if (IsBeach(cell, landHeight))
            return (byte)RegionType.Beach;

        return (byte)RegionType.Plains; // Inland ground is classified by the region plan below.
    }

    private bool IsBeach(Vector2I cell, double height)
    {
        if (height >= MaxBeachHeight)
            return false;

        // Measure in actual tiles so higher-resolution maps don't get a wider sand rim.
        double shelter = _landforms.BeachShelterAt(cell);
        int reach = Round(Lerp(MinShoreTiles, MaxShoreTiles, SmoothStep(0.30, 0.96, shelter)));
        if (height < 0.11 && shelter > 0.65)
        {
            double pocket = _landforms.BeachPocketAt(cell);
            reach += Round(MaxExtraBeachTiles * SmoothStep(0.65, 0.88, shelter) * SmoothStep(0.12, 0.50, pocket));
        }
        for (int y = -reach; y <= reach; y++)
        {
            int horizontalReach = (int)MathF.Sqrt(reach * reach - y * y);
            for (int x = -horizontalReach; x <= horizontalReach; x++)
            {
                if (TileSurfaceHeight(cell + new Vector2I(x, y)) < 0)
                    return true;
            }
        }

        return height < MaxSandBridgeHeight && IsSandBridge(cell);
    }

    private bool IsSandBridge(Vector2I cell)
    {
        foreach (var across in ChannelAxes)
        {
            var along = new Vector2I(-across.Y, across.X);
            // A low neck has water on both sides but continues as land in both directions.
            if (TileSurfaceHeight(cell + along * 2) < 0 || TileSurfaceHeight(cell - along * 2) < 0)
                continue;
            int reach = across.X == 0 || across.Y == 0 ? 4 : 3;
            if (HasWaterAlong(cell, across, reach) && HasWaterAlong(cell, -across, reach))
                return true;
        }
        return false;
    }

    private bool HasWaterAlong(Vector2I cell, Vector2I direction, int reach)
    {
        for (int step = 1; step <= reach; step++)
        {
            if (TileSurfaceHeight(cell + direction * step) < 0)
                return true;
        }
        return false;
    }

    private void PrepareRegionPlan()
    {
        Dictionary<Vector2I, Vector2I> land = [];
        Dictionary<Vector2I, Vector2I> north = [];
        Dictionary<Vector2I, Vector2I> south = [];
        int northCount = 0;
        int southCount = 0;
        var reach = _landforms.LandSampleReach;
        int step = Math.Clamp(Math.Min(Grid.Size.X, Grid.Size.Y) / 64, 1, 4);
        for (int y = -reach.Y; y <= reach.Y; y += step)
        {
            for (int x = -reach.X; x <= reach.X; x += step)
            {
                var cell = new Vector2I(x, y);
                double height = TileSurfaceHeight(cell);
                if (height < 0)
                    continue;
                var point = Grid.Sample(cell);
                if (IsBeach(cell, height))
                    continue;
                var key = RegionSiteAt(point);
                land.Add(cell, key);
                if (y < 0)
                    northCount++;
                else
                    southCount++;
                if (IsSnowEligible(point))
                    (y < 0 ? north : south).Add(cell, key);
            }
        }

        using var rng = new Rng { Seed = unchecked((ulong)(long)_regionSeed) };
        double plainsTarget = land.Count * PlainsLandShare;
        Vector2I[] offsets = [new(-step, 0), new(0, -step)];
        TerrainProvinces.Allocate(BuildRegionGraph(north, offsets), _snowAssignments, (byte)RegionType.Tundra, northCount * SnowLandShare, rng);
        TerrainProvinces.Allocate(BuildRegionGraph(south, offsets), _snowAssignments, (byte)RegionType.Tundra, southCount * SnowLandShare, rng);
        // Only remove here; enumeration order of the remaining cells controls graph ties.
        foreach (var (cell, region) in land)
        {
            if (_snowAssignments.ContainsKey(region) && (north.ContainsKey(cell) || south.ContainsKey(cell)))
                land.Remove(cell);
        }

        double remaining = land.Count - plainsTarget;
        var sites = ClassifySnowAndCoasts();
        var plainsSites = FindPlainsTransitionSites(sites);
        foreach (var (cell, site) in land)
        {
            if (plainsSites.Contains(site))
                land.Remove(cell);
        }

        var regions = BuildRegionGraph(land, offsets);
        remaining -= TerrainProvinces.Allocate(regions, _warmAssignments, (byte)RegionType.Savanna,
            remaining * SavannaWarmLandShare, rng, true);
        TerrainProvinces.Allocate(regions, _warmAssignments, (byte)RegionType.Desert,
            remaining * DesertRemainingWarmLandShare, rng, true, (int)RegionType.Savanna);

        for (int index = 0; index < sites.Length; index++)
        {
            if (_regionTypes[index] == (byte)RegionType.Plains && _warmAssignments.TryGetValue(sites[index], out byte warm))
                _regionTypes[index] = warm;
        }
    }

    private Vector2I[] ClassifySnowAndCoasts()
    {
        var sites = new Vector2I[_regionTypes.Length];
        for (int index = 0; index < sites.Length; index++)
        {
            var cell = Grid.CellAt(index);
            _regionTypes[index] = ClassifyTerrain(cell);
            if (_regionTypes[index] != (byte)RegionType.Plains)
                continue;
            var point = Grid.Sample(cell);
            var site = RegionSiteAt(point);
            sites[index] = site;
            if (_snowAssignments.ContainsKey(site) && IsSnowEligible(point))
                _regionTypes[index] = (byte)RegionType.Tundra;
        }
        return sites;
    }

    private HashSet<Vector2I> FindPlainsTransitionSites(Vector2I[] sites)
    {
        HashSet<Vector2I> plainsSites = [];
        for (int index = 0; index < sites.Length; index++)
        {
            if (_regionTypes[index] != (byte)RegionType.Tundra)
                continue;
            var cell = Grid.CellAt(index);
            foreach (var offset in Neighbors)
            {
                var neighbor = cell + offset;
                if (!Grid.Bounds.HasPoint(neighbor))
                    continue;
                int adjacent = Grid.Index(neighbor);
                // Reserve whole sites bordering tundra, rather than painting a constant-width strip.
                if (_regionTypes[adjacent] == (byte)RegionType.Plains)
                    plainsSites.Add(sites[adjacent]);
            }
        }
        return plainsSites;
    }

    private Dictionary<Vector2I, Region> BuildRegionGraph(Dictionary<Vector2I, Vector2I> samples, Vector2I[] offsets)
    {
        Dictionary<Vector2I, Region> regions = [];
        foreach (var key in samples.Values)
        {
            if (!regions.TryGetValue(key, out var region))
            {
                region = new Region();
                regions.Add(key, region);
            }
            region.Area++;
        }
        foreach (var (cell, key) in samples)
        {
            foreach (var offset in offsets)
            {
                var adjacent = cell + offset;
                if (!samples.TryGetValue(adjacent, out var neighbor) || neighbor == key || !HasLandBetween(cell, adjacent))
                    continue;
                regions[key].Edges.TryGetValue(neighbor, out int edge);
                regions[key].Edges[neighbor] = edge + 1;
                regions[neighbor].Edges[key] = edge + 1;
            }
        }
        return regions;
    }

    private bool HasLandBetween(Vector2I cell, Vector2I adjacent)
    {
        var difference = adjacent - cell;
        var step = new Vector2I(Math.Sign(difference.X), Math.Sign(difference.Y));
        while (cell != adjacent)
        {
            cell += step;
            if (TileSurfaceHeight(cell) < 0)
                return false;
        }
        return true;
    }

    private bool IsSnowEligible(Vector2 point)
    {
        double distance = Math.Abs(point.Y);
        if (distance < MinSnowDistance)
            return false;
        double warp = _regionWarp.GetNoise2Dv(point + WarpOffset);
        return distance >= MinSnowDistance + (warp + 1) * SnowBoundaryWarp;
    }

    private Vector2I RegionSiteAt(Vector2 point)
    {
        var warp = new Vector2(_regionWarp.GetNoise2Dv(point), _regionWarp.GetNoise2Dv(point + WarpOffset)) * RegionEdgeWarp;
        var sample = point + warp;
        var block = FloorCell(sample / RegionSpacing);
        var nearest = block;
        float nearestDistance = float.PositiveInfinity;
        for (int y = block.Y - 1; y <= block.Y + 1; y++)
        {
            for (int x = block.X - 1; x <= block.X + 1; x++)
            {
                var region = new Vector2I(x, y);
                float distance = sample.DistanceSquaredTo(RegionCenter(region));
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = region;
                }
            }
        }
        return nearest;
    }

    private Vector2 RegionCenter(Vector2I region)
    {
        if (!_regionCenters.TryGetValue(region, out var center))
        {
            uint key = SeedHash(new Vector3I(region.X, region.Y, _regionSeed));
            var jitter = new Vector2(key & 255, (key >> 8) & 255) / 255f;
            center = ((Vector2)region + new Vector2(0.24f, 0.24f) + jitter * 0.52f) * RegionSpacing;
            _regionCenters.Add(region, center);
        }
        return center;
    }
}
