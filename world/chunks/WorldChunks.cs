using System;
using System.Buffers.Binary;
using Godot;
using Kinfield.Regions;
using Kinfield.Terrain;
using Profile = Godot.Collections.Dictionary;
using static Kinfield.Terrain.TerrainGrid;

namespace Kinfield.Chunks;

// The Godot boundary: initialize a world once, then request packed plans for visible chunks.
public sealed partial class WorldChunks : RefCounted
{
    private Godot.Collections.Array<Profile> _profiles = [];
    private readonly VegetationKernel _vegetation = new();
    private TerrainKernel _terrain = null!;
    private RegionTilePlanner _tiles = null!;

    public void ConfigureRegions(Godot.Collections.Array<Profile> profiles, Godot.Collections.Array<Profile> palettes)
    {
        _profiles = profiles;
        _vegetation.ConfigurePalettes(palettes);
    }

    public Rect2I Generate(string seed, Vector2I size)
    {
        _terrain = new TerrainKernel(seed, size);
        _tiles = new RegionTilePlanner(_terrain, seed, _profiles);
        _vegetation.Initialize(seed, _terrain, _profiles);
        return _terrain.Grid.Bounds;
    }

    public Godot.Collections.Dictionary BuildChunk(Vector2I chunk) => BuildChunkData(chunk, fullDetail: true);

    public Godot.Collections.Dictionary BuildSimplifiedChunk(Vector2I chunk) => BuildChunkData(chunk, fullDetail: false);

    public Image BuildOverview(Color[] regionColors)
    {
        const int neutral = 1;
        const int shadeCount = 5;
        var rock = new Color(0.25f, 0.27f, 0.24f);
        var crest = new Color(0.83f, 0.86f, 0.81f);
        var palette = new (uint Ground, uint Canopy)[regionColors.Length, shadeCount];
        for (int region = 0; region < regionColors.Length; region++)
        {
            for (int shade = 0; shade < shadeCount; shade++)
            {
                Color color = regionColors[region];
                color = shade switch
                {
                    0 => color.Darkened(0.07f),
                    2 => color.Lerp(rock, 0.33f),
                    3 => color.Lerp(rock, 0.82f),
                    4 => crest,
                    _ => color,
                };
                palette[region, shade] = (color.ToRgba32(), color.Darkened(shade >= 3 ? 0 : 0.22f).ToRgba32());
            }
        }

        var grid = _terrain.Grid;
        var types = _terrain.RegionTypes;
        var pixels = new byte[types.Length * sizeof(uint)];
        for (int index = 0; index < types.Length; index++)
        {
            int region = types[index];
            int shade = neutral;
            if (TerrainKernel.IsInland(region))
            {
                // Use the same inland relief as terraces, rather than the coast's base slope.
                double height = _terrain.UplandHeight(grid.CellAt(index));
                shade = height switch
                {
                    < 0.10 => 0,
                    < 0.32 => neutral,
                    < 0.44 => 2,
                    < 0.58 => 3,
                    _ => 4,
                };
            }
            var swatch = palette[region, shade];
            uint color = _vegetation.HasTreeAtIndex(index) ? swatch.Canopy : swatch.Ground;
            BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan(index * sizeof(uint)), color);
        }
        return Image.CreateFromData(grid.Size.X, grid.Size.Y, false, Image.Format.Rgba8, pixels);
    }

    private Godot.Collections.Dictionary BuildChunkData(Vector2I chunk, bool fullDetail)
    {
        var regionTypes = CollectRegionTypes(chunk);
        var tiles = _tiles.Build(chunk, regionTypes, fullDetail, out bool hasLand);
        var props = hasLand ? _vegetation.BuildChunkPlan(chunk, regionTypes, fullDetail) : Array.Empty<float>();
        return new Godot.Collections.Dictionary
        {
            ["region_types"] = regionTypes,
            ["tiles"] = tiles,
            ["props"] = props,
        };
    }

    private byte[] CollectRegionTypes(Vector2I chunk)
    {
        var regionTypes = new byte[ChunkSize * ChunkSize];
        var origin = chunk * ChunkSize;
        var last = origin + Vector2I.One * (ChunkSize - 1);
        var nearest = Vector2I.Zero.Clamp(origin, last);
        if (TerrainLandforms.IsOuterOcean(_terrain.Grid.Sample(nearest)))
        {
            Array.Fill(regionTypes, (byte)RegionType.DeepOcean);
            return regionTypes;
        }

        for (int y = 0; y < ChunkSize; y++)
        {
            for (int x = 0; x < ChunkSize; x++)
                regionTypes[y * ChunkSize + x] = (byte)_terrain.RegionTypeAt(origin + new Vector2I(x, y));
        }
        return regionTypes;
    }
}
