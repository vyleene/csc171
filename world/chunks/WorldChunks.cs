using System;
using System.Buffers.Binary;
using System.IO;
using Godot;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Regions;
using Kinfield.Simulation;
using Kinfield.Terrain;
using Profile = Godot.Collections.Dictionary;
using static Kinfield.Terrain.TerrainGrid;

namespace Kinfield.Chunks;

// The Godot boundary: initialize a world once, then request packed plans for visible chunks.
public sealed partial class WorldChunks : RefCounted
{
    private const int HumanPlacementId = -1;
    private Godot.Collections.Array<Profile> _profiles = [];
    private Godot.Collections.Array<Profile> _palettes = [];
    private VegetationKernel _vegetation = null!;
    private TerrainKernel _terrain = null!;
    private RegionTilePlanner _tiles = null!;
    private WorldAnimals _animals = null!;
    private WorldHumans _humans = null!;
    internal PopulationLedger Population { get; private set; } = null!;
    internal int HumanFounderCount { get; set; } = HumanEntityProfile.Founders;
    internal bool GroupFounders { get; set; }
    internal bool LegacyHousing { get; set; }
    internal FamilyPolicy FamilyRules { get; set; } = FamilyPolicy.Exchange;

    public void ConfigureRegions(Godot.Collections.Array<Profile> profiles, Godot.Collections.Array<Profile> palettes)
    {
        _profiles = profiles;
        _palettes = palettes;
    }

    public Rect2I Generate(string seed, Vector2I size) => GenerateWithGenetics(seed, size, false);

    public Rect2I GenerateWithGenetics(string seed, Vector2I size, bool useGA) =>
        GenerateForMode(seed, size, useGA ? GeneticMode.GA : GeneticMode.NonGA);

    // Shared by the setup screen and unattended Godot runs. Keep the Boolean API historical.
    public Rect2I GenerateCondition(string seed, Vector2I size, string condition) => condition switch
    {
        "ga" => GenerateWorld(seed, size, GeneticMode.GA, study: true),
        "uniform" => GenerateWorld(seed, size, GeneticMode.RandomSelection, study: true),
        "classic-ga" => GenerateWithGenetics(seed, size, true),
        "classic" => GenerateWithGenetics(seed, size, false),
        _ => throw new ArgumentException("Unknown condition.", nameof(condition)),
    };

    public Profile RunSettings()
    {
        var env = _humans.Environment;
        bool study = env.Study != null;
        bool ga = _humans.IsGeneticAlgorithmEnabled();
        return new()
        {
            ["condition"] = study ? (ga ? "ga" : "uniform") : (ga ? "classic-ga" : "classic"),
            ["conditionLabel"] = study && !ga ? "Non-GA (uniform selection)" : ga ? "GA" : "Non-GA (first eligible)",
            ["mode"] = env.Families.Mode.ToString(), ["seed"] = _seed, ["size"] = _size,
            ["selection"] = ga ? "weighted" : study ? "uniform" : "first",
            ["transmission"] = ga ? "inheritance+mutation" : "fresh",
            ["rules"] = study ? StudyStreams.Version : "historical",
            ["profiles"] = HumanCharacteristicSeeds.Version, ["founders"] = _founders,
            ["family"] = env.Families.Policy.ToString(), ["route_limit"] = study ? 6 : 0,
        };
    }

    internal Rect2I GenerateForMode(string seed, Vector2I size, GeneticMode mode, bool legacyTraits = false,
        int? founderCount = null, bool priorBirthRules = false) =>
        GenerateWorld(seed, size, mode, legacyTraits, founderCount, priorBirthRules);

    private Rect2I GenerateWorld(string seed, Vector2I size, GeneticMode mode, bool legacyTraits = false,
        int? founderCount = null, bool priorBirthRules = false, bool study = false)
    {
        var terrain = new TerrainKernel(seed, size);
        var tiles = new RegionTilePlanner(terrain, seed, _profiles);
        var vegetation = new VegetationKernel();
        vegetation.ConfigurePalettes(_palettes, _profiles.Count);
        vegetation.Initialize(seed, terrain, _profiles);
        var population = new PopulationLedger();
        var animals = new WorldAnimals(seed, terrain, vegetation, population);
        int founders = founderCount ?? HumanFounderCount;
        var humans = new WorldHumans(seed, terrain, animals, vegetation, population, founders,
            LegacyHousing, FamilyRules, GroupFounders, mode, legacyTraits,
            priorBirthRules || legacyTraits || mode is GeneticMode.LegacyGA or GeneticMode.LinearGA, study);

        _terrain = terrain;
        _tiles = tiles;
        _vegetation = vegetation;
        _animals = animals;
        _humans = humans;
        Population = population;
        ResetHistory(seed, size, founders);
        return terrain.Grid.Bounds;
    }

    public WorldAnimals GetAnimals() => _animals;
    public WorldHumans GetHumans() => _humans;
    public string GetOreAt(Vector2I cell) => _vegetation.OreAt(cell);
    public string TakeOre(Vector2I cell) => _vegetation.TakeOre(cell);
    public Godot.Collections.Array<Profile> GetPopulationCensus() => Population?.Snapshot() ?? [];
    public int GetPopulationRevision() => Population?.Events.Count ?? 0;

    public void AdvanceSimulation(double delta)
    {
        if (_tick == _forestryUpdateTick)
            _vegetation.EnableRegrowth(_humans.RegrowthSiteOpen, _animals.RestorePerch);
        if (_steps.Count == 0 || _steps[^1].Delta != delta)
            _steps.Add(new(_tick, delta));
        _tick++;
        _vegetation.AdvanceTreeFalls(delta);
        _humans.Advance(delta);
        _animals.Advance(delta);
    }

    public string ExportPopulationLog()
    {
        if (Population == null)
            return "";
        try
        {
            string filename = $"kinfield-population-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.csv";
            string path = ProjectSettings.GlobalizePath("user://" + filename);
            using var writer = new StreamWriter(path);
            Population.WriteCsv(writer);
            return path;
        }
        catch (IOException error)
        {
            GD.PushWarning(error.Message);
        }
        catch (UnauthorizedAccessException error)
        {
            GD.PushWarning(error.Message);
        }
        return "";
    }
    public Godot.Collections.Array<Vector2I> TakeChangedPropChunks() => _vegetation.TakeChangedChunks();

    public Godot.Collections.Dictionary<Vector2I, int> GetFallingTreeFrames() => _vegetation.GetFallingTreeFrames();

    public float[] BuildChunkProps(Vector2I chunk, bool fullDetail) =>
        _vegetation.BuildChunkPlan(chunk, CollectRegionTypes(chunk), fullDetail);

    public Godot.Collections.Array<Profile> GetPlacementOptions()
    {
        Godot.Collections.Array<Profile> options =
        [
            new() { ["id"] = HumanPlacementId, ["name"] = HumanEntityProfile.Name,
                ["idle_sheet"] = HumanEntityProfile.IdleSheet, ["tree"] = false },
        ];
        foreach (var profile in EntityProfiles.WorldProfiles)
        {
            if (profile.Art is not { } art)
                continue;
            options.Add(new()
            {
                ["id"] = (int)profile.Species,
                ["name"] = profile.Name,
                ["idle_sheet"] = $"res://assets/animals/{art.Folder}/{art.AdultSheetPrefix}_idle_4x4.svg",
                ["tree"] = profile.Flight != null,
            });
        }
        return options;
    }

    // A stationary pointer rechecks only its pinned tile, never a new neighbor.
    public bool CanPlaceEntity(int id, Vector2I tile)
    {
        if (_terrain == null || !_terrain.Grid.Bounds.HasPoint(tile))
            return false;
        if (id == HumanPlacementId)
            return _humans.CanPlace(tile);
        return EntityProfiles.TryGet((AnimalSpecies)id, out var animal) && animal.Art != null
            && (animal.Flight != null ? _animals.HasFreePerch(animal, tile) : _humans.CanPlace(tile));
    }

    // Find the initial target when the pointer enters a new tile.
    public Profile PlacementTarget(int id, Vector2I tile)
    {
        if (_terrain == null || !_terrain.Grid.Bounds.HasPoint(tile))
            return new() { ["reason"] = "Outside the map" };
        EntityProfile animal = null;
        if (id != HumanPlacementId && (!EntityProfiles.TryGet((AnimalSpecies)id, out animal) || animal.Art == null))
            return new() { ["reason"] = "Unknown species" };
        bool bird = animal?.Flight != null;
        bool Available(Vector2I p) => bird ? _animals.HasFreePerch(animal, p) : _humans.CanPlace(p);
        if (Available(tile))
            return new() { ["tile"] = tile };

        int radius = bird ? 6 : 3;
        int best = radius * radius + 1;
        Vector2I nearest = tile;
        for (int y = -radius; y <= radius; y++)
        for (int x = -radius; x <= radius; x++)
        {
            int distance = x * x + y * y;
            if (distance == 0 || distance >= best)
                continue;
            var candidate = tile + new Vector2I(x, y);
            if (!_terrain.Grid.Bounds.HasPoint(candidate) || !Available(candidate))
                continue;
            best = distance;
            nearest = candidate;
        }
        if (nearest != tile)
            return new() { ["tile"] = nearest };
        string reason = bird ? "No free habitat tree nearby" : (RegionType)_terrain.RegionTypeAt(tile) switch
        {
            RegionType.Mountain => "Move away from mountains",
            RegionType.Ocean or RegionType.DeepOcean or RegionType.Coast => "Move closer to land",
            _ => "Nearby tiles are blocked"
        };
        return new() { ["reason"] = reason };
    }

    public bool TryPlaceEntity(int id, Vector2I tile)
    {
        if (_terrain == null || !_terrain.Grid.Bounds.HasPoint(tile))
            return false;
        bool placed = id == HumanPlacementId ? _humans.TryPlace(tile)
            : EntityProfiles.TryGet((AnimalSpecies)id, out var profile) && profile.Art != null
                && _animals.TryPlace(profile, tile, _humans.IsOccupied(tile));
        if (placed)
            _placements.Add(new(_tick, id, tile.X, tile.Y));
        return placed;
    }

    public Godot.Collections.Dictionary BuildChunk(Vector2I chunk) => BuildChunkData(chunk, fullDetail: true);

    public Godot.Collections.Dictionary BuildSimplifiedChunk(Vector2I chunk) => BuildChunkData(chunk, fullDetail: false);

    public Image BuildOverview(Color[] regionColors)
    {
        const int neutral = 1;
        const int shadeCount = 3;
        var palette = new (uint Ground, uint Canopy)[regionColors.Length, shadeCount];
        for (int region = 0; region < regionColors.Length; region++)
        {
            for (int shade = 0; shade < shadeCount; shade++)
            {
                Color color = regionColors[region];
                bool mountain = region == (int)RegionType.Mountain;
                color = shade switch
                {
                    0 => mountain ? color.Lightened(0.12f) : color.Darkened(0.07f),
                    2 => mountain ? color.Darkened(0.18f) : color.Lightened(0.08f),
                    _ => color,
                };
                palette[region, shade] = (color.ToRgba32(), color.Darkened(0.22f).ToRgba32());
            }
        }

        const int mountainRegion = (int)RegionType.Mountain;
        var snowTextures = _profiles[mountainRegion]["SNOW_GROUND"].AsGodotArray();
        var snowColors = new uint[snowTextures.Count];
        for (int band = 0; band < snowColors.Length; band++)
        {
            using Image sample = snowTextures[band].As<Texture2D>().GetImage();
            sample.Resize(1, 1, Image.Interpolation.Trilinear);
            Color color = sample.GetPixel(0, 0) * _profiles[mountainRegion]["TINT"].AsColor();
            color.A = 1;
            snowColors[band] = color.ToRgba32();
        }

        var grid = _terrain.Grid;
        var types = _terrain.RegionTypes;
        var pixels = new byte[types.Length * sizeof(uint)];
        for (int index = 0; index < types.Length; index++)
        {
            int region = types[index];
            int shade = neutral;
            if (region == mountainRegion)
            {
                var cell = grid.CellAt(index);
                var chunk = FloorCell((Vector2)cell / ChunkSize);
                shade = _terrain.Terraces.ChunkAt(chunk).LevelAt(cell - chunk * ChunkSize);
                if (shade >= TerrainTerraces.FirstSnowLevel)
                {
                    BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan(index * sizeof(uint)),
                        snowColors[shade - TerrainTerraces.FirstSnowLevel]);
                    continue;
                }
            }
            else if (TerrainKernel.IsInland(region))
                shade = TerrainTerraces.LevelForHeight(region, _terrain.UplandHeight(grid.CellAt(index)));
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
