using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Godot;
using SHA256 = System.Security.Cryptography.SHA256;
using static Kinfield.Terrain.TerrainGrid;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Terrain;

internal sealed class TerrainKernel
{
    private const float RegionSpacing = 100;
    private const float RegionEdgeWarp = 39;
    private const double DeepWaterLevel = -0.25;
    private const double ShallowDepth = 0.065;
    private const double MaxBeachHeight = 0.19;
    private const int ReferenceShoreSize = 256;
    private const int MinShoreTiles = 1;
    private const int MaxShoreTiles = 3;
    private const int MaxExtraBeachTiles = 2;
    private const double MaxSandBridgeHeight = 0.085;
    private static readonly Vector2 WarpOffset = new(703, -319);
    private static readonly Vector2I[] ChannelAxes = [Vector2I.Right, Vector2I.Down, new(1, 1), new(1, -1)];

    private readonly byte[] _regionTypes;
    private readonly TerrainLandforms _landforms;
    private readonly Vector2 _shoreScale;

    internal TerrainGrid Grid { get; }
    internal TerrainTerraces Terraces { get; }
    internal ReadOnlySpan<byte> RegionTypes => _regionTypes;

    internal TerrainKernel(string worldSeed, Vector2I size)
    {
        Grid = new TerrainGrid(size.Clamp(Vector2I.One * 32, Vector2I.One * 512));
        _regionTypes = new byte[Grid.CellCount];
        _shoreScale = (Vector2)Grid.Size / ReferenceShoreSize;

        // Text and numeric seeds take the same UTF-8, little-endian path.
        byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(worldSeed));
        _landforms = new TerrainLandforms(Grid, digest);
        BuildRegions(BinaryPrimitives.ReadInt32LittleEndian(digest.AsSpan(28)));
        Terraces = new TerrainTerraces(this);
    }

    internal double UplandHeight(Vector2I cell) => _landforms.UplandHeight(cell);
    internal double MountainHeightAt(int index) => _landforms.MountainHeightAt(index);

    internal static bool IsInland(int regionType) => (RegionType)regionType is
        RegionType.Forest or RegionType.Savanna or RegionType.Tundra or RegionType.BirchWoods or RegionType.Mountain;
    internal int RegionTypeAt(Vector2I cell) =>
        Grid.Bounds.HasPoint(cell) ? _regionTypes[Grid.Index(cell)] : (int)RegionType.DeepOcean;

    private byte ClassifyTerrain(Vector2I cell, double landHeight)
    {
        if (landHeight < DeepWaterLevel)
            return (byte)RegionType.DeepOcean;
        if (landHeight < 0)
            return landHeight >= -ShallowDepth ? (byte)RegionType.Coast : (byte)RegionType.Ocean;
        return IsBeach(cell, landHeight) ? (byte)RegionType.Beach : (byte)RegionType.Forest;
    }

    private bool IsBeach(Vector2I cell, double height)
    {
        if (height >= MaxBeachHeight)
            return false;

        double shelter = _landforms.BeachShelterAt(cell);
        int reach = Round(Lerp(MinShoreTiles, MaxShoreTiles, SmoothStep(0.30, 0.96, shelter)));
        if (height < 0.11 && shelter > 0.65)
        {
            double pocket = _landforms.BeachPocketAt(cell);
            reach += Round(MaxExtraBeachTiles * SmoothStep(0.65, 0.88, shelter) * SmoothStep(0.12, 0.50, pocket));
        }
        // Scale the search on each axis so rectangular maps follow the same coastline proportions.
        int horizontalReach = ScaleShoreReach(reach, _shoreScale.X);
        int verticalReach = ScaleShoreReach(reach, _shoreScale.Y);
        for (int y = -verticalReach; y <= verticalReach; y++)
        {
            int rowReach = (int)(Math.Sqrt(verticalReach * verticalReach - y * y) * horizontalReach / verticalReach);
            for (int x = -rowReach; x <= rowReach; x++)
            {
                if (_landforms.IsWater(cell + new Vector2I(x, y)))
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
            int landReach = ScaleShoreReach(2, ShoreScaleAlong(along));
            if (_landforms.IsWater(cell + along * landReach) || _landforms.IsWater(cell - along * landReach))
                continue;
            int waterReach = ScaleShoreReach(across.X == 0 || across.Y == 0 ? 4 : 3, ShoreScaleAlong(across));
            if (HasWaterAlong(cell, across, waterReach) && HasWaterAlong(cell, -across, waterReach))
                return true;
        }
        return false;
    }

    private static int ScaleShoreReach(int tiles, double scale) => Math.Max(1, Round(tiles * scale));

    private double ShoreScaleAlong(Vector2I direction)
    {
        var step = (Vector2)direction;
        return step.Length() / (step / _shoreScale).Length();
    }

    private bool HasWaterAlong(Vector2I cell, Vector2I direction, int reach)
    {
        for (int step = 1; step <= reach; step++)
        {
            if (_landforms.IsWater(cell + direction * step))
                return true;
        }
        return false;
    }

    private void BuildRegions(int seed)
    {
        using var warp = TerrainLandforms.MakeNoise(seed, 0.014f, 2);
        var sites = new Vector2I[Grid.CellCount];
        var rock = new bool[Grid.CellCount];
        // Each worker caches its own Voronoi centers. Province growth and patch
        // painting still visit the completed map in their original order.
        Parallel.For(0, sites.Length, static () => new Dictionary<Vector2I, Vector2[]>(),
            (index, _, neighborhoods) =>
            {
                var cell = Grid.CellAt(index);
                double height = _landforms.SurfaceSamples[index];
                _regionTypes[index] = ClassifyTerrain(cell, height);
                if (_regionTypes[index] == (byte)RegionType.Forest)
                {
                    sites[index] = RegionSiteAt(Grid.Sample(cell), neighborhoods);
                    rock[index] = height >= 0.17 && MountainHeightAt(index) >= TerrainTerraces.MountainBaseHeight;
                }
                return neighborhoods;
            }, static _ => { });
        TerrainProvinces.Paint(Grid, _regionTypes, sites, seed);
        PaintMountainPatches(rock);

        Vector2I RegionSiteAt(Vector2 point, Dictionary<Vector2I, Vector2[]> neighborhoods)
        {
            var sample = point + new Vector2(warp.GetNoise2Dv(point), warp.GetNoise2Dv(point + WarpOffset)) * RegionEdgeWarp;
            var first = FloorCell(sample / RegionSpacing) - Vector2I.One;
            if (!neighborhoods.TryGetValue(first, out var centers))
            {
                centers = new Vector2[9];
                for (int index = 0; index < centers.Length; index++)
                {
                    var site = first + new Vector2I(index % 3, index / 3);
                    uint key = SeedHash(new Vector3I(site.X, site.Y, seed));
                    var jitter = new Vector2(key & 255, (key >> 8) & 255) / 255f;
                    centers[index] = ((Vector2)site + new Vector2(0.24f, 0.24f) + jitter * 0.52f) * RegionSpacing;
                }
                neighborhoods.Add(first, centers);
            }

            int nearest = 0;
            float nearestDistance = sample.DistanceSquaredTo(centers[0]);
            for (int index = 1; index < centers.Length; index++)
            {
                float distance = sample.DistanceSquaredTo(centers[index]);
                if (distance < nearestDistance)
                {
                    nearest = index;
                    nearestDistance = distance;
                }
            }
            return first + new Vector2I(nearest % 3, nearest / 3);
        }
    }

    private void PaintMountainPatches(bool[] rock)
    {
        // Paint solid patches, not one-tile ridges or isolated rocky pixels.
        int width = Grid.Size.X;
        bool painted = false;
        for (int y = 0; y < Grid.Size.Y - 1; y++)
        {
            for (int x = 0; x < width - 1; x++)
            {
                int index = y * width + x;
                if (!rock[index] || !rock[index + 1] || !rock[index + width] || !rock[index + width + 1])
                    continue;
                PaintPatch(index);
                painted = true;
            }
        }
        if (painted)
            return;

        // Coarse maps can miss every crest. Use the highest supported inland patch instead.
        int bestPatch = -1;
        double bestHeight = double.NegativeInfinity;
        for (int y = 0; y < Grid.Size.Y - 1; y++)
        {
            for (int x = 0; x < width - 1; x++)
            {
                int top = y * width + x;
                int bottom = top + width;
                if (!IsInland(_regionTypes[top]) || !IsInland(_regionTypes[top + 1]) ||
                    !IsInland(_regionTypes[bottom]) || !IsInland(_regionTypes[bottom + 1]))
                    continue;
                double height = Math.Min(
                    Math.Min(MountainHeightAt(top), MountainHeightAt(top + 1)),
                    Math.Min(MountainHeightAt(bottom), MountainHeightAt(bottom + 1)));
                if (height <= bestHeight)
                    continue;
                bestHeight = height;
                bestPatch = top;
            }
        }
        if (bestPatch >= 0)
            PaintPatch(bestPatch);

        void PaintPatch(int index) =>
            _regionTypes[index] = _regionTypes[index + 1] =
                _regionTypes[index + width] = _regionTypes[index + width + 1] = (byte)RegionType.Mountain;
    }
}
