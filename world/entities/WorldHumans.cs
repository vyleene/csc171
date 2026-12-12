using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Kinfield.People;
using Kinfield.Regions;
using Kinfield.Simulation;
using Kinfield.Terrain;
using Batch = Godot.Collections.Dictionary;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.Entities;

public sealed partial class WorldHumans : RefCounted
{
    private readonly Batch _art = HumanEntityProfile.BuildArt();
    private readonly ConditionalWeakTable<GroundAnimalBehavior, WildlifeIdentity> _wildlifeIds = new();
    private readonly List<HumanSighting> _threats = [];
    private readonly Dictionary<Vector2I, List<int>> _threatBuckets = [];
    private readonly Stack<List<int>> _unusedThreatBuckets = [];
    private readonly List<int> _nearbyThreats = [];
    private readonly List<HumanSighting> _prey = [];
    private readonly Dictionary<int, GroundAnimalBehavior> _preyById = [];
    private int _nextWildlifeId;
    private readonly HumanEnvironment _environment = null!;
    private readonly WorldAnimals _animals = null!;
    private readonly Random _placementRandom;
    private int[] _renderIds = [];
    private Vector2[] _renderPositions = [];
    private byte[] _renderPoses = [];

    internal WorldHumans(string seed, TerrainKernel terrain, WorldAnimals animals, VegetationKernel vegetation)
    {
        _animals = animals;
        int humanSeed = unchecked((int)TerrainMath.TextSeed("humans:" + seed));
        _placementRandom = new(humanSeed);
        _environment = new(animals.IsWalkable, humanSeed)
        {
            // Until a group has a stockpile, leave founders free to meet and forage.
            CanGatherMaterials = human => human.Village != null,
            HasResource = (kind, tile) => kind switch
            {
                HumanResource.Food => animals.Ground.HasForage(tile),
                HumanResource.Tree => vegetation.HasMaterial(kind, tile) && !animals.Flying.IsOccupied(tile),
                _ => vegetation.HasMaterial(kind, tile),
            },
            TakeResource = (kind, tile) => kind switch
            {
                HumanResource.Food => animals.Ground.TryTakeForage(tile) ? "food_forage_berries" : null,
                HumanResource.Tree => HarvestTree(tile),
                _ => vegetation.TakeMaterial(kind, tile),
            },
            StockpileSiteOpen = VillageSiteOpen,
            BuildingSiteOpen = VillageSiteOpen,
            FarmSiteOpen = tile => (RegionType)terrain.RegionTypeAt(tile) is
                (RegionType.Forest or RegionType.BirchWoods or RegionType.Savanna) && VillageSiteOpen(tile),
            BirthSiteOpen = tile => !animals.Ground.IsOccupied(tile),
            Threats = _ => _threats,
            CollectThreats = FindThreats,
            Prey = _ => _prey,
            ResolvePrey = id => LivePrey(id) is { } prey ? WorldPosition(prey) : null,
            CapturePrey = Capture,
        };
        UpdateWildlife();
        SeedFounders(terrain, new Random(humanSeed));

        bool VillageSiteOpen(Vector2I tile) => animals.IsWalkable(tile) && vegetation.IsClearVillageSite(tile)
            && !animals.Ground.IsOccupied(tile);

        string HarvestTree(Vector2I tile)
        {
            if (animals.Flying.IsOccupied(tile) || vegetation.TakeMaterial(HumanResource.Tree, tile) is not { } wood)
                return null;
            animals.RemovePerch(tile);
            return wood;
        }
    }

    internal HumanEnvironment Environment => _environment;

    internal bool IsOccupied(Vector2I tile) => _environment.HasTraffic(tile) || !_environment.SiteOpen(tile, null)
        || _environment.IsVillageSite(tile) || _environment.IsFarmSite(tile);

    internal bool TryPlace(Vector2I tile)
    {
        if (!_environment.Walkable(tile) || IsOccupied(tile) || _animals.Ground.IsOccupied(tile))
            return false;
        _ = new HumanAgent(_environment, tile, _placementRandom.Next(), female: _placementRandom.Next(2) == 0);
        return true;
    }

    public void Advance(double delta)
    {
        UpdateWildlife();
        _environment.Advance(delta);
    }

    public int GetFarmRevision() => _environment.Farms.Revision;

    public Godot.Collections.Dictionary<Vector2I, int> GetFarmRenderState()
    {
        Godot.Collections.Dictionary<Vector2I, int> plots = new();
        foreach (var (tile, plot) in _environment.Farms.Plots)
            plots.Add(tile, (int)plot.Stage);
        return plots;
    }

    public Godot.Collections.Dictionary<Vector2I, int> GetVillageRenderState()
    {
        Godot.Collections.Dictionary<Vector2I, int> sites = new();
        // A stockpile is -1. Houses use 0–8 and town halls 9–17, with three textures per tier.
        foreach (var village in _environment.Villages)
        {
            sites.Add(village.Stockpile, -1);
            if (village.TownHall is { } hall)
                sites.Add(hall.Access, 9 + BuildingTexture(hall, village.Pending));
            foreach (var home in village.Homes)
                sites.Add(home.Access, BuildingTexture(home, village.Pending));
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

    public Batch GetRenderState()
    {
        int count = 0;
        var humans = _environment.Humans;
        for (int index = 0; index < humans.Count; index++)
        {
            var human = humans[index];
            if (human.Death != HumanDeath.None)
                continue;
            if (count == _renderIds.Length)
            {
                int capacity = Math.Max(8, count * 2);
                Array.Resize(ref _renderIds, capacity);
                Array.Resize(ref _renderPositions, capacity);
                Array.Resize(ref _renderPoses, capacity);
            }

            var stage = human.Life.Stage;
            _renderIds[count] = human.Id;
            _renderPositions[count] = human.Motion.Position;
            // Low 3 bits: art variant. Next 4: animation. High bit: facing left.
            _renderPoses[count] = (byte)(HumanEntityProfile.ArtId(stage, human.Female)
                | ((int)Clip(human, stage) << 3) | (human.Motion.FacesLeft ? 128 : 0));
            count++;
        }
        // Godot copies these buffers into packed arrays; count excludes spare capacity.
        using var ids = Variant.CreateFrom(_renderIds);
        using var positions = Variant.CreateFrom(_renderPositions);
        using var poses = Variant.CreateFrom(_renderPoses);
        return new()
        {
            ["count"] = count, ["ids"] = ids, ["positions"] = positions, ["poses"] = poses,
            ["art"] = _art, ["species_name"] = HumanEntityProfile.Name,
        };
    }

    private static HumanClip Clip(HumanAgent human, HumanStage stage)
    {
        if (human.Motion.IsMoving)
            return human.Action switch
            {
                Kind.Flee => HumanClip.Flee,
                Kind.Hunt when human.IsPursuing => HumanClip.Flee,
                Kind.StockpileDeposit when stage == HumanStage.Adult => HumanClip.Carry,
                _ => HumanClip.Move,
            };
        return human.Action switch
        {
            Kind.Rest or Kind.ShelterRest => HumanClip.Rest,
            Kind.Gather or Kind.GatherWood or Kind.Till or Kind.Plant or Kind.Harvest when human.IsWorking => HumanClip.Gather,
            Kind.GatherStone when human.IsWorking => HumanClip.GatherStone,
            Kind.CraftAxe when human.IsWorking => HumanClip.CraftAxe,
            Kind.Chop when human.IsWorking => HumanClip.Chop,
            Kind.Eat when human.IsWorking => HumanClip.Eat,
            Kind.OfferFood => HumanClip.Give,
            Kind.ReceiveFood => HumanClip.Receive,
            Kind.Hunt when human.IsWorking => HumanClip.Hunt,
            Kind.StockpileDeposit or Kind.StockpileWithdraw when human.IsWorking => HumanClip.Stockpile,
            Kind.BuildStructure when human.IsWorking => HumanClip.Build,
            _ => HumanClip.Idle,
        };
    }

    private void SeedFounders(TerrainKernel terrain, Random random)
    {
        var occupied = _animals.Ground.Members.Select(member => member.Agent.Tile).ToHashSet();
        List<(Vector2I Tile, int Rank)> candidates = [];
        var grid = terrain.Grid;
        for (int index = 0; index < grid.CellCount; index++)
        {
            var tile = grid.CellAt(index);
            if (occupied.Contains(tile) || !_environment.Walkable(tile))
                continue;
            bool clear = _threats.All(threat => threat.Position.DistanceSquaredTo(HumanMotion.Anchor(tile))
                > HumanEntityProfile.ThreatClearance * HumanEntityProfile.ThreatClearance);
            bool preferred = HumanEntityProfile.Prefers((RegionType)terrain.RegionTypeAt(tile));
            candidates.Add((tile, (clear ? 0 : 2) + (preferred ? 0 : 1)));
        }
        // Keep the first group near the center of the starting view, without
        // sacrificing safer inland placement when the center is blocked.
        var ordered = candidates.OrderBy(candidate => candidate.Rank).ThenBy(candidate => candidate.Tile.LengthSquared())
            .Select(candidate => candidate.Tile).ToArray();
        List<Vector2I> founders = [];
        Place(HumanEntityProfile.FounderSpacing);
        Place(1);

        void Place(int spacing)
        {
            foreach (var tile in ordered)
            {
                if (founders.Count == HumanEntityProfile.Founders)
                    return;
                if (founders.Any(other => (tile - other).LengthSquared() < spacing * spacing))
                    continue;
                _ = new HumanAgent(_environment, tile, random.Next(), female: founders.Count % 2 == 0);
                founders.Add(tile);
            }
        }
    }

    private void UpdateWildlife()
    {
        foreach (var bucket in _threatBuckets.Values)
        {
            bucket.Clear();
            _unusedThreatBuckets.Push(bucket);
        }
        _threatBuckets.Clear();
        _threats.Clear();
        _prey.Clear();
        _preyById.Clear();
        foreach (var member in _animals.Ground.Members)
        {
            var animal = member.Agent;
            if (animal.Life.DeathCause != null)
                continue;
            bool threat = HumanEntityProfile.IsThreat(animal.Species);
            if (!threat && !HumanEntityProfile.IsPrey(animal.Species))
                continue;
            int id = _wildlifeIds.GetValue(animal, _ => new WildlifeIdentity(++_nextWildlifeId)).Id;
            var sighting = new HumanSighting(id, WorldPosition(animal));
            if (threat)
            {
                var tile = ThreatBucket(sighting.Position);
                if (!_threatBuckets.TryGetValue(tile, out var bucket))
                {
                    bucket = _unusedThreatBuckets.TryPop(out var reuse) ? reuse : [];
                    _threatBuckets.Add(tile, bucket);
                }
                bucket.Add(_threats.Count);
                _threats.Add(sighting);
            }
            else
            {
                _prey.Add(sighting);
                _preyById.Add(id, animal);
            }
        }
    }

    private void FindThreats(Vector2 position, List<HumanSighting> results)
    {
        const float radius = HumanEnvironment.ThreatSightRadius;
        var extent = Vector2.One * radius;
        var first = ThreatBucket(position - extent);
        var last = ThreatBucket(position + extent);
        _nearbyThreats.Clear();
        for (int y = first.Y; y <= last.Y; y++)
            for (int x = first.X; x <= last.X; x++)
                if (_threatBuckets.TryGetValue(new(x, y), out var bucket))
                    foreach (int index in bucket)
                        if (position.DistanceSquaredTo(_threats[index].Position) <= radius * radius)
                            _nearbyThreats.Add(index);
        // Preserve the tick's wildlife order, including when sightings span buckets.
        _nearbyThreats.Sort();
        foreach (int index in _nearbyThreats)
            results.Add(_threats[index]);
    }

    private static Vector2I ThreatBucket(Vector2 position)
    {
        var tile = HumanMotion.Cell(position);
        return new(tile.X >> 3, tile.Y >> 3);
    }

    private GroundAnimalBehavior LivePrey(int id) =>
        _preyById.TryGetValue(id, out var animal) && animal.Life.DeathCause == null ? animal : null;

    private bool Capture(int id)
    {
        if (LivePrey(id) is not { } prey)
            return false;
        prey.Life.MarkPredation();
        _prey.RemoveAll(sighting => sighting.Id == id);
        return true;
    }

    // Animal coordinates use integers for tile anchors; human coordinates already
    // include the shared ground anchor used by the scene's Y sorting.
    private static Vector2 WorldPosition(GroundAnimalBehavior animal) =>
        animal.Position + HumanMotion.Anchor(Vector2I.Zero);

    private sealed record WildlifeIdentity(int Id);
}
