#nullable enable

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;
using Kinfield.Terrain;
using RegionProfile = Godot.Collections.Dictionary;
using Rng = Godot.RandomNumberGenerator;
using SHA256 = System.Security.Cryptography.SHA256;
using static Kinfield.Terrain.TerrainGrid;

namespace Kinfield.Regions;

// Selects the tile variants and masks; GDScript owns the TileMapLayers, textures, and shader.
internal sealed class RegionTilePlanner
{
    private const int FrameCount = 16;
    private const int RippleSpacing = 5;
    private const int InlandEdge = 32;
    private const int SouthElevationShadow = 128;
    private const byte NoBacking = 255;
    private static readonly Rect2I LocalBounds = new(0, 0, ChunkSize, ChunkSize);
    private static readonly int[] BoundaryFrames = [-1, 12, 15, 9, 13, 5, 11, 4, 14, 8, 6, 1, 10, 3, 2, 0];

    private sealed record TileProfile(int Rank, bool Water, int[] QuietFrames, double RippleChance, bool AssumeInland);

    private readonly TerrainKernel _terrain;
    private readonly TerrainTerraces _terraces;
    private readonly string _seed;
    private readonly int _rippleSeed;
    private readonly TileProfile[] _tileProfiles;

    internal RegionTilePlanner(TerrainKernel terrain, string seed,
        Godot.Collections.Array<RegionProfile> definitions)
    {
        _terrain = terrain;
        _terraces = terrain.Terraces;
        _seed = seed;
        _rippleSeed = BinaryPrimitives.ReadInt32LittleEndian(HashSeed("water-ripples:" + seed));
        _tileProfiles = new TileProfile[definitions.Count];
        for (int index = 0; index < definitions.Count; index++)
        {
            var definition = definitions[index];
            var frames = definition["QUIET_FRAMES"].AsGodotArray();
            var quietFrames = new int[frames.Count];
            for (int frame = 0; frame < frames.Count; frame++)
                quietFrames[frame] = frames[frame].AsInt32();
            double rippleChance = definition["RIPPLE_SHEET"].AsGodotObject() is null
                ? 0 : definition["RIPPLE_CHANCE"].AsDouble();
            _tileProfiles[index] = new TileProfile(definition["EDGE_RANK"].AsInt32(), definition["WATER"].AsBool(),
                quietFrames, rippleChance, definition["TRANSITION_INLAND_SOURCE"].AsBool());
        }
    }

    private static byte[] HashSeed(string seed) => SHA256.HashData(Encoding.UTF8.GetBytes(seed));

    internal Godot.Collections.Dictionary Build(Vector2I chunk, byte[] cells, bool animateWater, out bool hasLand)
    {
        hasLand = false;
        bool deepOcean = true;
        foreach (int regionType in cells)
        {
            hasLand |= !_tileProfiles[regionType].Water;
            deepOcean &= regionType == (int)RegionType.DeepOcean;
        }
        var origin = chunk * ChunkSize;
        Godot.Collections.Dictionary result = new()
        {
            ["has_land"] = hasLand,
            ["deep_ocean"] = deepOcean,
            ["ripples"] = animateWater ? PlanRipples(origin, cells) : Array.Empty<int>()
        };
        if (deepOcean)
            return result;

        var groundFrames = new byte[cells.Length];
        var boundaryFrames = new byte[cells.Length];
        var clipFrames = new byte[cells.Length];
        var backingRegionTypes = new byte[cells.Length];
        var backingLevels = new byte[cells.Length];
        var backingFrames = new byte[cells.Length];
        var levels = new byte[cells.Length];
        List<byte[]> terraceMasks = [];
        Array.Fill(backingRegionTypes, NoBacking);
        var terraces = hasLand ? _terraces.ChunkAt(chunk) : null;
        string chunkSeed = string.Create(CultureInfo.InvariantCulture, $"{chunk.X},{chunk.Y}:{_seed}");
        using var variants = new Rng { Seed = BinaryPrimitives.ReadUInt64LittleEndian(HashSeed(chunkSeed)) };
        bool hasClip = false;

        for (int y = 0; y < ChunkSize; y++)
        {
            for (int x = 0; x < ChunkSize; x++)
            {
                int index = y * ChunkSize + x;
                int regionType = cells[index];
                var local = new Vector2I(x, y);
                bool water = _tileProfiles[regionType].Water;
                int boundary = 0;
                if (_tileProfiles[regionType].Rank != 0)
                {
                    var (backing, mask) = ChooseBacking(local, origin, regionType, cells);
                    if (mask != 0)
                    {
                        backingRegionTypes[index] = (byte)backing;
                        backingLevels[index] = BackingLevel(terraces, local, backing, mask);
                        int[] quiet = _tileProfiles[backing].QuietFrames;
                        if (!_tileProfiles[backing].Water && quiet.Length != 0)
                            backingFrames[index] = (byte)quiet[TerrainMath.SeedHash(origin + local) % quiet.Length];
                        boundary = BoundaryFrames[mask] + 1;
                        bool inland = TerrainKernel.IsInland(regionType) && TerrainKernel.IsInland(backing);
                        if (inland)
                            boundary |= InlandEdge;
                        if (water || inland)
                        {
                            clipFrames[index] = (byte)boundary;
                            hasClip = true;
                        }
                        if (!water)
                            boundaryFrames[index] = (byte)boundary;
                    }
                }

                if (water)
                    continue;
                bool atShore = boundary != 0 && (boundary & InlandEdge) == 0;
                // Advance the same RNG stream even for cells whose shore frame overrides it.
                uint roll = variants.Randi();
                int[] quietFrames = _tileProfiles[regionType].QuietFrames;
                int variation = (int)(roll % FrameCount);
                if ((roll >> 16) % 10 != 0 && quietFrames.Length != 0)
                    variation = quietFrames[roll % quietFrames.Length];
                groundFrames[index] = (byte)(atShore ? boundary - 1 : variation);
                if (terraces is null || !TerrainKernel.IsInland(regionType))
                    continue;
                int level = terraces.LevelAt(local);
                levels[index] = (byte)level;
                while (terraceMasks.Count < level)
                    terraceMasks.Add(new byte[cells.Length]);
                for (int layer = 1; layer <= level; layer++)
                    terraceMasks[layer - 1][index] = ElevationEdgeFrame(terraces, local, layer, boundary);
            }
        }

        result["ground_frames"] = groundFrames;
        result["boundary_frames"] = boundaryFrames;
        result["clip_frames"] = hasClip ? clipFrames : Array.Empty<byte>();
        result["backing_region_types"] = backingRegionTypes;
        result["backing_levels"] = backingLevels;
        result["backing_frames"] = backingFrames;
        result["levels"] = levels;
        result["coastal_faces"] = terraces?.CoastalFaces ?? Array.Empty<byte>();
        result["terrace_masks"] = new Godot.Collections.Array<byte[]>(terraceMasks);
        return result;
    }

    private (int Backing, int Mask) ChooseBacking(Vector2I local, Vector2I origin, int regionType, byte[] cells)
    {
        int backing = regionType;
        int mask = 0;
        bool inlandSource = _tileProfiles[regionType].AssumeInland || TerrainKernel.IsInland(regionType);
        for (int direction = 0; direction < Cardinal.Length; direction++)
        {
            int adjacent = RegionTypeAt(local + Cardinal[direction], origin, cells);
            if (adjacent == regionType)
                continue;
            if (inlandSource && TerrainKernel.IsInland(adjacent))
            {
                // Rock draws over its foothills. Keep the established order for other inland pairs.
                if (adjacent == (int)RegionType.Mountain ||
                    (regionType != (int)RegionType.Mountain && regionType > adjacent))
                    continue;
            }
            else if (_tileProfiles[adjacent].Rank >= _tileProfiles[regionType].Rank)
                continue;
            if (backing == regionType || Priority(adjacent) > Priority(backing))
            {
                backing = adjacent;
                mask = 0;
            }
            if (adjacent == backing)
                mask |= 1 << direction;
        }
        return (backing, mask);
    }

    private int Priority(int regionType)
    {
        if (_tileProfiles[regionType].Water)
            return 16 + _tileProfiles[regionType].Rank;
        return regionType == (int)RegionType.Beach ? 8 : _tileProfiles[regionType].Rank;
    }

    private static byte BackingLevel(TerrainTerraces.Chunk? terraces, Vector2I local, int backing, int mask)
    {
        if (terraces is null || !TerrainKernel.IsInland(backing))
            return 0;
        int ownLevel = terraces.LevelAt(local);
        byte level = 0;
        int bestDifference = int.MaxValue;
        // Where a corner touches two elevations, use the closest ground palette.
        for (int direction = 0; direction < Cardinal.Length; direction++)
        {
            if ((mask & (1 << direction)) == 0)
                continue;
            byte neighborLevel = terraces.LevelAt(local + Cardinal[direction]);
            int difference = Math.Abs(ownLevel - neighborLevel);
            if (difference < bestDifference)
            {
                level = neighborLevel;
                bestDifference = difference;
            }
        }
        return level;
    }

    private static byte ElevationEdgeFrame(TerrainTerraces.Chunk terraces, Vector2I local, int level, int boundary)
    {
        int regionTypeMask = Array.IndexOf(BoundaryFrames, boundary % InlandEdge - 1);
        int lowerNeighbors = terraces.LowerNeighborMask(local, level);
        int inlandFlag = boundary & InlandEdge;
        int frame = (BoundaryFrames[lowerNeighbors | regionTypeMask] + 1) | inlandFlag;
        bool atShore = boundary != 0 && inlandFlag == 0;
        if (!atShore && (lowerNeighbors & (1 << 2)) != 0)
            frame |= SouthElevationShadow;
        return (byte)frame;
    }

    private int[] PlanRipples(Vector2I origin, byte[] cells)
    {
        if (!_terrain.Grid.Bounds.Intersects(new Rect2I(origin, LocalBounds.Size)))
            return [];
        var lastCell = origin + LocalBounds.Size - Vector2I.One;
        var first = FloorCell((Vector2)origin / RippleSpacing);
        var last = FloorCell((Vector2)lastCell / RippleSpacing);
        using var rng = new Rng();
        List<int> ripples = [];
        for (int y = first.Y; y <= last.Y; y++)
        {
            for (int x = first.X; x <= last.X; x++)
            {
                rng.Seed = TerrainMath.SeedHash(new Vector3I(x, y, _rippleSeed));
                float roll = rng.Randf();
                var offset = new Vector2I(rng.RandiRange(1, RippleSpacing - 2), rng.RandiRange(1, RippleSpacing - 2));
                var local = new Vector2I(x, y) * RippleSpacing + offset - origin;
                if (!LocalBounds.HasPoint(local) || !_terrain.Grid.Bounds.HasPoint(origin + local))
                    continue;
                int index = local.Y * ChunkSize + local.X;
                int regionType = cells[index];
                if (roll >= _tileProfiles[regionType].RippleChance)
                    continue;
                int sameDepth = 0;
                foreach (var direction in Cardinal)
                {
                    if (RegionTypeAt(local + direction, origin, cells) == regionType)
                        sameDepth++;
                }
                if (sameDepth >= (regionType == (int)RegionType.Coast ? 1 : Cardinal.Length))
                    ripples.Add(index);
            }
        }
        return ripples.ToArray();
    }

    private int RegionTypeAt(Vector2I local, Vector2I origin, byte[] cells) =>
        LocalBounds.HasPoint(local) ? cells[local.Y * ChunkSize + local.X] : _terrain.RegionTypeAt(origin + local);
}
