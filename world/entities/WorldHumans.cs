using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Kinfield.People;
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
    private readonly List<HumanSighting> _prey = [];
    private readonly Dictionary<int, GroundAnimalBehavior> _preyById = [];
    private int _nextWildlifeId;
    private readonly HumanEnvironment _environment = null!;
    private readonly WorldAnimals _animals = null!;

    internal WorldHumans(string seed, TerrainKernel terrain, WorldAnimals animals)
    {
        _animals = animals;
        int humanSeed = unchecked((int)TerrainMath.TextSeed("humans:" + seed));
        _environment = new(animals.IsWalkable, humanSeed)
        {
            HasResource = (kind, tile) => kind == HumanResource.Food && animals.Ground.HasForage(tile),
            TakeResource = (kind, tile) => kind == HumanResource.Food && animals.Ground.TryTakeForage(tile)
                ? "food_forage_berries" : null,
            Threats = _ => _threats,
            Prey = _ => _prey,
            ResolvePrey = id => LivePrey(id) is { } prey ? WorldPosition(prey) : null,
            CapturePrey = Capture,
        };
        UpdateWildlife();
        SeedFounders(terrain, new Random(humanSeed));
    }

    internal HumanEnvironment Environment => _environment;

    public void Advance(double delta)
    {
        UpdateWildlife();
        _environment.Advance(delta);
    }

    public Batch GetRenderState()
    {
        var living = _environment.Humans.Where(human => human.Death == HumanDeath.None).ToArray();
        var ids = new long[living.Length];
        var artIds = new long[living.Length];
        var positions = new Vector2[living.Length];
        var facing = new byte[living.Length];
        var clips = new string[living.Length];
        for (int index = 0; index < living.Length; index++)
        {
            var human = living[index];
            ids[index] = human.Id;
            artIds[index] = HumanEntityProfile.ArtId(human.Life.Stage, human.Female);
            positions[index] = human.Motion.Position;
            facing[index] = human.Motion.FacesLeft ? (byte)1 : (byte)0;
            clips[index] = Clip(human);
        }
        return new()
        {
            ["count"] = living.Length, ["ids"] = ids, ["art_ids"] = artIds, ["positions"] = positions,
            ["facing"] = facing, ["clips"] = clips, ["art"] = _art, ["species_name"] = HumanEntityProfile.Name,
        };
    }

    private static string Clip(HumanAgent human)
    {
        if (human.Motion.IsMoving)
            return human.Action switch
            {
                Kind.Flee => "flee",
                Kind.Hunt when human.IsPursuing => "flee",
                Kind.StockpileDeposit when human.Life.Stage == HumanStage.Adult => "carry",
                _ => "move",
            };
        return human.Action switch
        {
            Kind.Rest or Kind.ShelterRest => "rest",
            Kind.Gather or Kind.GatherWood when human.IsWorking => "gather",
            Kind.GatherStone when human.IsWorking => "gather_stone",
            Kind.CraftAxe when human.IsWorking => "craft_axe",
            Kind.Chop when human.IsWorking => "chop",
            Kind.Eat when human.IsWorking => "eat",
            Kind.OfferFood => "give",
            Kind.ReceiveFood => "receive",
            Kind.Hunt when human.IsWorking => "hunt",
            Kind.StockpileDeposit or Kind.StockpileWithdraw when human.IsWorking => "stockpile",
            Kind.BuildShelter when human.IsWorking => "build",
            _ => "idle",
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
                _threats.Add(sighting);
            else
            {
                _prey.Add(sighting);
                _preyById.Add(id, animal);
            }
        }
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
