using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Kinfield.People;
using Kinfield.Regions;
using Kinfield.Simulation;
using Kinfield.Structures;
using Kinfield.Terrain;
using Batch = Godot.Collections.Dictionary;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.Entities;

public sealed partial class WorldHumans : RefCounted
{
    private readonly Batch _art = HumanEntityProfile.BuildArt();
    private readonly ConditionalWeakTable<GroundAnimalBehavior, WildlifeIdentity> _wildlifeIds = new();
    private readonly Dictionary<int, GroundAnimalBehavior> _predators = [];
    private readonly List<HumanSighting> _threats = [];
    private readonly Dictionary<Vector2I, List<int>> _threatBuckets = [];
    private readonly Stack<List<int>> _unusedThreatBuckets = [];
    private readonly List<int> _nearbyThreats = [];
    private readonly List<HumanPrey> _prey = [];
    private readonly Dictionary<int, AnimalMember<GroundAnimalBehavior>> _preyById = [];
    private int _nextWildlifeId;
    private readonly HumanEnvironment _environment = null!;
    private readonly WorldAnimals _animals = null!;
    private readonly Random _placementRandom;
    private float[] _renderHealth = [];
    private int[] _renderIds = [];
    private Vector2[] _renderPositions = [];
    private int[] _renderPoses = [];

    public bool IsGeneticAlgorithmEnabled() => _environment.Families.Mode is GeneticMode.GA or GeneticMode.LegacyGA;
    public string PolicyLabel() => _environment.Families.Mode switch
    {
        GeneticMode.RandomSelection => "Non-GA (uniform selection) · fresh rolls",
        GeneticMode.NonGA => "First pair · fresh rolls",
        GeneticMode.Inheritance => "Uniform · inheritance",
        GeneticMode.LegacyGA => "Legacy GA · inheritance",
        _ => (_environment.Study == null ? "GA" : "Study GA") + " · weighted · inherit + mutate",
    };

    public double SimulationSeconds() => _environment.Time;
    public int WorldYear() => 1 + (int)(_environment.Time / HumanLife.SecondsPerYear);

    // Family indices are stable even when people die or leave the renderer indoors.
    public Vector2 HumanPosition(int index) =>
        (uint)index < _environment.Humans.Count && _environment.Humans[index].Death == HumanDeath.None
            ? _environment.Humans[index].Motion.Position : Vector2.Inf;

    public int NextLivingHuman(int index, int direction)
    {
        var people = _environment.Humans;
        int step = direction < 0 ? -1 : 1;
        if ((uint)index >= people.Count)
            index = step > 0 ? -1 : 0;
        for (int i = 0; i < people.Count; i++)
        {
            index = (index + step + people.Count) % people.Count;
            if (people[index].Death == HumanDeath.None)
                return index;
        }
        return -1;
    }

    internal WorldHumans(string seed, TerrainKernel terrain, WorldAnimals animals, VegetationKernel vegetation,
        PopulationLedger ledger, int founderCount, bool legacyHousing, FamilyPolicy policy, bool groupFounders,
        GeneticMode mode, bool legacyTraits, bool priorBirthRules, bool study = false)
    {
        _animals = animals;
        int humanSeed = unchecked((int)TerrainMath.TextSeed("humans:" + seed));
        var streams = study ? new StudyStreams(humanSeed) : null;
        _placementRandom = streams?.Placement ?? new(humanSeed);
        _environment = new(animals.IsWalkable, humanSeed, policy, mode)
        {
            Study = streams,
            Ledger = ledger,
            LegacyHousing = legacyHousing,
            PriorBirthRules = priorBirthRules,
            LegacyTraits = legacyTraits,
            // Until a group has a stockpile, leave founders free to meet and forage.
            CanGatherMaterials = human => human.Village != null,
            CanPlantTree = tile => vegetation.IsStump(tile) && RegrowthSiteOpen(tile, null),
            PlantTree = vegetation.PlantTree,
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
            FarmSiteOpen = tile => IsInland(tile) && VillageSiteOpen(tile),
            PastureSiteOpen = tile => IsInland(tile) && vegetation.IsClearVillageSite(tile, allowForage: true)
                && !animals.Ground.IsOccupied(tile),
            FarmElevation = FarmLevel,
            BirthSiteOpen = tile => !animals.Ground.IsOccupied(tile),
            Threats = _ => _threats,
            CollectThreats = FindThreats,
            RepelPredator = RepelPredator,
            Prey = _ => _prey,
            ResolvePrey = id => LivePrey(id) is { } prey ? Sighting(id, prey) : null,
            StrikePrey = StrikePrey,
            AdoptPrey = Adopt,
        };
        animals.Ground.Humans = _environment;
        UpdateWildlife();
        SeedFounders(terrain, vegetation, new Random(humanSeed), founderCount, groupFounders);

        bool VillageSiteOpen(Vector2I tile) => animals.IsWalkable(tile) && vegetation.IsClearVillageSite(tile)
            && !animals.Ground.IsOccupied(tile);

        bool IsInland(Vector2I tile) => (RegionType)terrain.RegionTypeAt(tile) is
            RegionType.Forest or RegionType.BirchWoods or RegionType.Savanna;

        int FarmLevel(Vector2I tile)
        {
            var chunk = TerrainGrid.FloorCell((Vector2)tile / TerrainGrid.ChunkSize);
            return terrain.Terraces.ChunkAt(chunk).LevelAt(tile - chunk * TerrainGrid.ChunkSize);
        }

        string HarvestTree(Vector2I tile)
        {
            if (animals.Flying.IsOccupied(tile) || vegetation.TakeMaterial(HumanResource.Tree, tile) is not { } wood)
                return null;
            animals.RemovePerch(tile);
            return wood;
        }
    }

    internal HumanEnvironment Environment => _environment;

    internal bool RegrowthSiteOpen(Vector2I tile, HumanAgent planter) =>
        !_environment.IsVillageSite(tile) && !_environment.IsAgriculturalSite(tile)
        && !_environment.Layout.IsRoad(tile) && !_environment.HasTraffic(tile)
        && _environment.SiteOpen(tile, planter) && !_environment.HasRoamTarget(tile)
        && !_animals.Ground.IsOccupied(tile);

    internal bool IsOccupied(Vector2I tile) => _environment.HasTraffic(tile) || !_environment.SiteOpen(tile, null)
        || _environment.IsVillageSite(tile) || _environment.IsAgriculturalSite(tile);

    internal bool CanPlace(Vector2I tile) =>
        _environment.Walkable(tile) && !IsOccupied(tile) && !_animals.Ground.IsOccupied(tile);

    internal bool TryPlace(Vector2I tile)
    {
        if (!CanPlace(tile))
            return false;
        _ = new HumanAgent(_environment, tile, _placementRandom.Next(), female: _placementRandom.Next(2) == 0,
            origin: EntryOrigin.Placement, characteristicSeed: _environment.CharacteristicSeeds.NextPlacement());
        return true;
    }

    public void Advance(double delta)
    {
        UpdateWildlife();
        _environment.Advance(delta);
    }

    public int GetFarmRevision() => _environment.Farms.Revision;

    public Godot.Collections.Dictionary<Vector2I, int> GetFarmRenderState() =>
        StructureRenderState.FarmPlots(_environment.Farms);

    public int GetPastureRevision() => _environment.Pastures.Count;

    public Godot.Collections.Array<Rect2I> GetPastureRenderState()
    {
        Godot.Collections.Array<Rect2I> bounds = [];
        foreach (var pasture in _environment.Pastures)
            bounds.Add(pasture.Bounds);
        return bounds;
    }

    public Godot.Collections.Dictionary<Vector2I, int> GetVillageRenderState() =>
        StructureRenderState.Villages(_environment.Villages);

    public int GetPathRevision() => _environment.Layout.Revision;

    public Godot.Collections.Dictionary<Vector2I, int> GetPathRenderState() =>
        StructureRenderState.Paths(_environment.Layout);

    private HumanAgent HumanAt(Vector2 point, float radius)
    {
        HumanAgent closest = null;
        float best = radius * radius;
        foreach (var human in _environment.Humans)
        {
            if (human.Death != HumanDeath.None || human.IsIndoors)
                continue;
            var center = human.Motion.Position + Vector2.Up * (0.25f * human.BodyScale);
            float distance = point.DistanceSquaredTo(center);
            if (distance >= best)
                continue;
            best = distance;
            closest = human;
        }
        return closest;
    }

    public Vector2 HoverHuman(Vector2 point, float radius) =>
        HumanAt(point, radius)?.Motion.Position ?? Vector2.Inf;

    public string HumanNameAt(Vector2 point, float radius) =>
        HumanAt(point, radius)?.Name.Full ?? "";

    // Only build the full profile on click.
    public Batch InspectTraits(Vector2 point) => InspectNearby(point, 0.5f);

    public Batch InspectNearby(Vector2 point, float radius) => Profile(HumanAt(point, radius));

    public Batch InspectHuman(int index) =>
        (uint)index < _environment.Humans.Count ? Profile(_environment.Humans[index]) : new();

    private static string Source(HumanAgent person, HumanTrait trait)
    {
        var record = person.Inheritance;
        if (record == null) return "Fresh roll";
        if (record.Rerolled.Has(trait)) return "Redraw";
        return record.FatherTraits.Has(trait) ? "Father" : "Mother";
    }

    private Batch Profile(HumanAgent closest)
    {
        if (closest == null || closest.Death != HumanDeath.None)
            return new();
        Batch traits = new(), catalog = new();
        foreach (var entry in HumanTraits.Catalog)
        {
            if (_environment.LegacyTraits && entry.Icon >= HumanTraits.LegacyCount) break;
            var info = new Batch
            {
                ["icon"] = entry.Icon, ["rarity"] = entry.Rarity.ToString(),
                ["effect"] = entry.Description(_environment.LegacyTraits) + VillageJobs.FitHint(entry.Trait),
                ["source"] = closest.Traits.Has(entry.Trait) ? Source(closest, entry.Trait) : "",
                ["chance"] = entry.Chance(closest.Attributes), ["opposite"] = entry.OppositeName,
            };
            catalog[entry.Name] = info;
            if (closest.Traits.Has(entry.Trait)) traits[entry.Name] = info;
        }
        Batch origins = new(), changes = new();
        for (int i = 0; i < Attributes.Length; i++)
        {
            var r = closest.Inheritance;
            string parent = r == null ? "Fresh roll" : (r.FatherAttributes & (1 << i)) == 0 ? "Mother" : "Father";
            if (r != null && (r.MutatedAttributes & (1 << i)) != 0)
            {
                var (name, read) = Attributes[i];
                int previous = read(closest.Parents[(r.FatherAttributes >> i) & 1].Attributes);
                changes[name] = new Batch { ["before"] = previous, ["step"] = (int)r.Steps[i] };
            }
            origins[Attributes[i].Name] = r != null && (r.MutatedAttributes & (1 << i)) != 0
                ? parent + " + mutation attempt" : parent;
        }
        return new()
        {
            ["sources"] = origins, ["changes"] = changes,
            ["id"] = closest.PopulationId,
            ["full_name"] = closest.Name.Full,
            ["index"] = closest.Id,
            ["traits"] = traits,
            ["catalog"] = catalog,
            ["max_hp"] = closest.Needs.HP.Maximum,
            ["vitals"] = InspectVitals(closest.Id),
            ["skills"] = InspectSkills(closest.Id),
            ["scores"] = Scores(closest.Attributes),
        };
    }

    // The order matches the twelve independent draws in HumanGenetics.InheritAttributes.
    private static readonly (string Name, Func<HumanAttributes, byte> Read)[] Attributes =
    [
        (nameof(HumanAttributes.Curiosity), a => a.Curiosity), (nameof(HumanAttributes.Endurance), a => a.Endurance),
        (nameof(HumanAttributes.Strength), a => a.Strength), (nameof(HumanAttributes.Intelligence), a => a.Intelligence),
        (nameof(HumanAttributes.Sociability), a => a.Sociability), (nameof(HumanAttributes.Generosity), a => a.Generosity),
        (nameof(HumanAttributes.Courage), a => a.Courage), (nameof(HumanAttributes.Diligence), a => a.Diligence),
        (nameof(HumanAttributes.Recall), a => a.Recall), (nameof(HumanAttributes.Vitality), a => a.Vitality),
        (nameof(HumanAttributes.Dexterity), a => a.Dexterity), (nameof(HumanAttributes.Empathy), a => a.Empathy),
    ];

    private static Batch Scores(HumanAttributes attributes)
    {
        Batch values = new();
        foreach (var (name, read) in Attributes) values[name] = read(attributes);
        return values;
    }

    private Variant Portrait(HumanAgent human)
    {
        var art = _art[HumanEntityProfile.ArtId(human.Life.Stage, human.Female)].AsGodotDictionary();
        return art["clips"].AsGodotDictionary()[(int)HumanClip.Idle].AsGodotDictionary()["path"];
    }

    private Batch FamilyCard(HumanAgent h) => new()
    {
        ["index"] = h.Id, ["id"] = h.PopulationId, ["female"] = h.Female,
        ["given_name"] = h.Name.Given, ["family_name"] = h.Name.Family, ["full_name"] = h.Name.Full,
        ["generation"] = h.Generation, ["portrait"] = Portrait(h),
        ["stage"] = h.Life.Stage.ToString(), ["dead"] = h.Death != HumanDeath.None,
    };

    // Walk each direction separately so a co-parent's unrelated branches stay out of the tree.
    public Godot.Collections.Array<Batch> FamilyLineage(int index)
    {
        Godot.Collections.Array<Batch> result = [];
        var roster = _environment.Humans;
        if ((uint)index >= roster.Count) return result;
        var children = roster.SelectMany(child => child.Parents.Select(parent => (parent, child)))
            .ToLookup(pair => pair.parent, pair => pair.child);
        var seen = new HashSet<int> { index };
        foreach (int direction in new[] { -1, 1 })
        {
            var pending = new Queue<(HumanAgent, int)>();
            pending.Enqueue((roster[index], 0));
            while (pending.TryDequeue(out var item))
            {
                var (person, distance) = item;
                IEnumerable<HumanAgent> relatives = direction < 0
                    ? person.Parents.OrderByDescending(p => p.Female) : children[person];
                foreach (var relative in relatives)
                {
                    if (!seen.Add(relative.Id)) continue;
                    var card = FamilyCard(relative);
                    card["distance"] = distance + direction;
                    card["parent_ids"] = relative.Parents.Select(p => p.Id).ToArray();
                    result.Add(card);
                    pending.Enqueue((relative, distance + direction));
                }
            }
        }
        return result;
    }

    public Batch InspectFamily(int index)
    {
        var roster = _environment.Humans;
        if ((uint)index >= roster.Count) return new();
        var person = roster[index];
        var data = FamilyCard(person);
        data["origin"] = person.Origin.ToString();
        data["scores"] = Scores(person.Attributes);
        Godot.Collections.Array<Batch> parents = [], children = [];
        foreach (var parent in person.Parents.OrderByDescending(p => p.Female))
        {
            var card = FamilyCard(parent);
            card["scores"] = Scores(parent.Attributes);
            parents.Add(card);
        }
        foreach (var child in roster)
            if (child.Parents.Contains(person)) children.Add(FamilyCard(child));
        data["parents"] = parents;
        data["children"] = children;
        if (person.Selection is { } selection)
        {
            data["first_child"] = selection.FirstChild;
            data["birth_size"] = selection.Size;
            data["pairs"] = selection.Pairs;
            data["probability"] = selection.Probability;
        }
        var record = person.Inheritance;
        if (record != null)
        {
            data["fitness"] = record.Fitness;
            data["legacy_fitness"] = _environment.Families.UsesLegacyGenetics;
            data["probability"] = record.Probability;
            data["pairs"] = record.Pairs;
            data["father_mask"] = (int)record.FatherAttributes;
            data["mutation_mask"] = (int)record.MutatedAttributes;
            data["steps"] = record.Steps?.Select(step => (int)step).ToArray() ?? new int[12];
        }
        Godot.Collections.Array<string> absent = [];
        Batch traits = new(), icons = new();
        foreach (var entry in HumanTraits.Catalog)
            if (person.Traits.Has(entry.Trait))
            {
                icons[entry.Name] = entry.Icon;
                traits[entry.Name] = Source(person, entry.Trait);
            }
            else if (record != null && record.Rerolled.Has(entry.Trait)
                && !person.Traits.Has(entry.Opposite)
                && (entry.Opposite == HumanTrait.None || (ulong)entry.Trait < (ulong)entry.Opposite))
            {
                absent.Add(entry.Opposite == HumanTrait.None ? entry.Name : entry.Name + " / " + entry.OppositeName);
            }
        data["absent_redraws"] = absent;
        data["traits"] = traits;
        data["trait_icons"] = icons;
        return data;
    }

    public Batch FamilySummary()
    {
        int latest = -1, births = 0, depth = 0, alive = 0, adults = 0, elders = 0;
        foreach (var person in _environment.Humans)
        {
            if (person.Origin == EntryOrigin.Birth)
            {
                births++;
                latest = person.Id;
                depth = Math.Max(depth, person.Generation);
            }
            if (person.Death != HumanDeath.None) continue;
            alive++;
            if (person.Life.Stage == HumanStage.Adult) adults++;
            if (person.Life.Stage == HumanStage.Elder) elders++;
        }
        return new()
        {
            ["count"] = _environment.Humans.Count, ["alive"] = alive, ["births"] = births,
            ["latest"] = latest, ["depth"] = depth, ["adults"] = adults, ["elders"] = elders,
        };
    }

    public Godot.Collections.Array<Batch> FamilyGenerations()
    {
        Godot.Collections.Array<Batch> result = [];
        foreach (var group in _environment.Humans.GroupBy(h => h.Generation).OrderBy(g => g.Key))
        {
            Batch means = new();
            foreach (var (name, read) in Attributes) means[name] = group.Average(h => (double)read(h.Attributes));
            var traits = HumanTraits.Catalog.Select(t => (t.Name, Count: group.Count(h => h.Traits.Has(t.Trait))))
                .OrderByDescending(t => t.Count).First();
            result.Add(new()
            {
                ["generation"] = group.Key, ["total"] = group.Count(),
                ["alive"] = group.Count(h => h.Death == HumanDeath.None),
                ["trait"] = traits.Count == 0 ? "-" : traits.Name, ["carriers"] = traits.Count,
                ["index"] = group.Last().Id, ["means"] = means,
            });
        }
        return result;
    }

    // Human IDs index the append-only roster for the lifetime of this world.
    public Batch InspectVitals(int index)
    {
        if ((uint)index >= _environment.Humans.Count || _environment.Humans[index].Death != HumanDeath.None)
            return new();
        var human = _environment.Humans[index];
        var stage = human.Life.Stage;
        return new()
        {
            ["portrait"] = Portrait(human),
            ["stage"] = stage.ToString(),
            ["age"] = (int)(human.Life.Age / HumanLife.SecondsPerYear),
            ["indoors"] = human.IsIndoors,
            ["is_leader"] = human.Village?.Leader == human,
            ["leader_id"] = human.Village?.Leader?.PopulationId ?? 0,
            ["leader_name"] = human.Village?.Leader?.Name.Full ?? "",
            ["job"] = human.Job switch
            {
                HumanWork.Foraging => "Hunter / Forager",
                HumanWork.Farming => "Crop Farmer",
                HumanWork.Livestock => "Livestock Keeper",
                HumanWork.Materials => "Resource Gatherer",
                HumanWork.Construction => "Builder",
                HumanWork.Provisioning => "Provisioner",
                HumanWork.Medicine => "Medic",
                _ => "",
            },
            ["job_detail"] = human.Job switch
            {
                HumanWork.Foraging => "Gathers wild food and hunts to replenish village stores.",
                HumanWork.Farming => "Plants, tends and harvests village crops.",
                HumanWork.Livestock => "Cares for livestock and collects milk and eggs.",
                HumanWork.Materials => "Collects wood and stone for construction and replants trees.",
                HumanWork.Construction => "Builds and upgrades homes and town halls.",
                HumanWork.Provisioning => "Brings surplus food to empty home pantries.",
                HumanWork.Medicine => "Treats wounded neighbors while the village needs care.",
                _ => "",
            },
            ["action"] = (human.Action ?? Kind.Idle).ToString(),
            ["hp"] = human.Needs.HP.Current,
            ["satiety"] = 1 - human.Needs.Hunger,
            ["energy"] = 1 - human.Needs.Fatigue,
            ["second_chance_spent"] = human.SecondChanceSpent,
        };
    }

    public Batch InspectSkills(int index)
    {
        if ((uint)index >= _environment.Humans.Count || _environment.Humans[index].Death != HumanDeath.None)
            return new();
        var skills = _environment.Humans[index].Skills;
        var scores = new Batch();
        foreach (var skill in Enum.GetValues<HumanSkill>())
            scores[skill.ToString()] = skills[skill];
        return scores;
    }

    public Batch GetRenderState()
    {
        int count = 0;
        Godot.Collections.Dictionary<Vector2I, int> treeHits = [];
        var humans = _environment.Humans;
        for (int index = 0; index < humans.Count; index++)
        {
            var human = humans[index];
            if (human.Death != HumanDeath.None || human.IsIndoors)
                continue;
            if (count == _renderIds.Length)
            {
                int capacity = Math.Max(8, count * 2);
                Array.Resize(ref _renderHealth, capacity);
                Array.Resize(ref _renderIds, capacity);
                Array.Resize(ref _renderPositions, capacity);
                Array.Resize(ref _renderPoses, capacity);
            }

            var stage = human.Life.Stage;
            _renderIds[count] = human.Id;
            _renderHealth[count] = (float)human.Needs.Health;
            _renderPositions[count] = human.Motion.Position;
            bool facesLeft = human.Motion.FacesLeft;
            int actionFrame = 0;
            if (human.ServiceFrame is { } frame)
                actionFrame = (human.Action == Kind.StockPantry ? 15 - frame : frame) + 1;
            if (human.CareTargetX is { } targetX)
                facesLeft = targetX < human.Motion.Position.X;
            if (human.ChoppingTree is { } chop)
            {
                treeHits[chop.Cell] = chop.Frame;
                if (stage == HumanStage.Adult)
                    actionFrame = chop.Frame + 1;
                if (chop.Cell.X != human.Motion.Tile.X)
                    facesLeft = chop.Cell.X < human.Motion.Tile.X;
            }
            if (human.Fighting is { } fight)
            {
                facesLeft = fight.Left;
                actionFrame = fight.Frame + 1;
            }
            // Bits 0–8: art, clip and facing. Bits 9–13: action frame + 1.
            // Bits 14–15: body size. Bits 16–17: locomotion animation rate.
            int size = human.Traits.Has(HumanTrait.BigGuy) ? 1 : human.Traits.Has(HumanTrait.Tiny) ? 2 : 0;
            int speed = !human.Motion.IsMoving ? 0 : human.Traits.Has(HumanTrait.LightningFast) ? 1
                : human.Traits.Has(HumanTrait.Sluggish) ? 2 : 0;
            _renderPoses[count] = HumanEntityProfile.ArtId(stage, human.Female)
                | ((int)Clip(human, stage) << 3) | (facesLeft ? 256 : 0) | (actionFrame << 9)
                | (size << 14) | (speed << 16);
            count++;
        }
        // Godot copies these buffers into packed arrays; count excludes spare capacity.
        using var health = Variant.CreateFrom(_renderHealth);
        using var ids = Variant.CreateFrom(_renderIds);
        using var positions = Variant.CreateFrom(_renderPositions);
        using var poses = Variant.CreateFrom(_renderPoses);
        return new()
        {
            ["count"] = count, ["health"] = health, ["ids"] = ids, ["positions"] = positions, ["poses"] = poses,
            ["art"] = _art, ["species_name"] = HumanEntityProfile.Name, ["tree_hits"] = treeHits,
        };
    }

    private static HumanClip Clip(HumanAgent human, HumanStage stage)
    {
        if (human.Motion.IsMoving)
            return human.Action switch
            {
                Kind.Flee => HumanClip.Flee,
                Kind.Hunt when human.IsPursuing => HumanClip.Flee,
                Kind.StockpileDeposit or Kind.HomeDeposit or Kind.StockPantry when stage == HumanStage.Adult => HumanClip.Carry,
                _ => HumanClip.Move,
            };
        return human.Action switch
        {
            Kind.Rest or Kind.ShelterRest => HumanClip.Rest,
            Kind.FetchProvisions or Kind.StockPantry or Kind.CollectEggs when human.IsWorking => HumanClip.Basket,
            Kind.MilkCow when human.IsWorking => HumanClip.Milk,
            Kind.TreatWounds when human.IsWorking => HumanClip.Treat,
            Kind.ReceiveCare => HumanClip.Receive,
            Kind.Gather or Kind.GatherWood or Kind.Till or Kind.Plant or Kind.PlantTree or Kind.Harvest or Kind.TameLivestock
                or Kind.FeedLivestock or Kind.HarvestLivestock when human.IsWorking => HumanClip.Gather,
            Kind.Water when human.IsWorking => HumanClip.Water,
            Kind.Fight => HumanClip.Fight,
            Kind.Weed when human.IsWorking => HumanClip.Weed,
            Kind.GatherStone when human.IsWorking => HumanClip.GatherStone,
            Kind.CraftAxe when human.IsWorking => HumanClip.CraftAxe,
            Kind.Chop when human.IsWorking => HumanClip.Chop,
            Kind.Eat when human.IsWorking => HumanClip.Eat,
            Kind.OfferFood => HumanClip.Give,
            Kind.ReceiveFood => HumanClip.Receive,
            Kind.Hunt when human.IsWorking => HumanClip.Hunt,
            Kind.StockpileWithdraw when human.IsWorking && stage != HumanStage.Adult => HumanClip.Receive,
            Kind.StockpileDeposit or Kind.StockpileWithdraw when human.IsWorking => HumanClip.Stockpile,
            Kind.BuildStructure or Kind.BuildPasture when human.IsWorking => HumanClip.Build,
            _ => HumanClip.Idle,
        };
    }

    private void SeedFounders(TerrainKernel terrain, VegetationKernel vegetation, Random random, int founderCount,
        bool groupFounders)
    {
        var occupied = _animals.Ground.Members.Select(member => member.Agent.Tile).ToHashSet();
        List<(Vector2I Tile, int Rank)> candidates = [];
        var grid = terrain.Grid;
        for (int index = 0; index < grid.CellCount; index++)
        {
            var tile = grid.CellAt(index);
            if (occupied.Contains(tile) || !_environment.Walkable(tile))
                continue;
            bool clear = ClearOfThreats(tile);
            bool preferred = HumanEntityProfile.Prefers((RegionType)terrain.RegionTypeAt(tile));
            candidates.Add((tile, (clear ? 0 : 2) + (preferred ? 0 : 1)));
        }
        // Keep the first group near the center of the starting view, without
        // sacrificing safer inland placement when the center is blocked.
        var centered = candidates.OrderBy(candidate => candidate.Rank).ThenBy(candidate => candidate.Tile.LengthSquared())
            .Select(candidate => candidate.Tile).ToArray();
        if (groupFounders)
        {
            if (founderCount != 12)
                throw new ArgumentException("Grouped placement requires twelve founders.");
            var sites = FindFounderGroups(centered, tile => ClearOfThreats(tile) && HasStartingFood(tile));
            // Pick every site before consuming any founder randomness.
            for (int i = 0; i < sites.Length; i++)
                _ = new HumanAgent(_environment, sites[i], random.Next(), female: i % 2 == 0);
            return;
        }
        if (centered.Length == 0)
            return;
        // A patch across a river or behind a cliff cannot sustain the first settlement.
        var center = centered.FirstOrDefault(tile => HasStartingFood(tile), centered[0]);
        var ordered = centered.OrderBy(tile => (tile - center).LengthSquared());
        List<Vector2I> founders = [];
        Place(HumanEntityProfile.FounderSpacing);
        Place(1);

        bool ClearOfThreats(Vector2I tile) => _threats.All(threat =>
            threat.Position.DistanceSquaredTo(HumanMotion.Anchor(tile))
                > HumanEntityProfile.ThreatClearance * HumanEntityProfile.ThreatClearance);

        bool HasStartingFood(Vector2I tile)
        {
            var scout = new HumanMotion(tile, _environment.Walkable, (_, _) => { });
            int patches = 0;
            foreach (var reachable in scout.Search().Within(6))
                if (vegetation.HasForage(reachable, 0) && ++patches >= 10)
                    return true;
            return false;
        }

        void Place(int spacing)
        {
            foreach (var tile in ordered)
            {
                if (founders.Count == founderCount)
                    return;
                if (founders.Any(other => (tile - other).LengthSquared() < spacing * spacing))
                    continue;
                // Preserve the control's starting group. Only extend it on safe, food-rich tiles.
                if (founders.Count >= HumanEntityProfile.OriginalFounderCount && (!ClearOfThreats(tile) || !HasStartingFood(tile)))
                    continue;
                _ = new HumanAgent(_environment, tile, random.Next(), female: founders.Count % 2 == 0);
                founders.Add(tile);
            }
        }
    }

    // Experimental placement only. Groups start beyond greeting range and must
    // still form villages through ordinary encounters. No free stockpiles or beds.
    private Vector2I[] FindFounderGroups(Vector2I[] candidates, Func<Vector2I, bool> suitable)
    {
        const int spacing = HumanEntityProfile.FounderSpacing;
        var open = candidates.ToHashSet();
        Dictionary<Vector2I, bool> cache = [];
        HumanReachability Search(Vector2I tile) =>
            new HumanMotion(tile, _environment.Walkable, (_, _) => { }).Search();

        bool Eligible(Vector2I tile)
        {
            if (!cache.TryGetValue(tile, out bool ok))
                cache[tile] = ok = open.Contains(tile) && suitable(tile);
            return ok;
        }

        Vector2I[] Group(Vector2I anchor)
        {
            if (!Eligible(anchor)) return [];
            List<Vector2I> members = [];
            foreach (var tile in Search(anchor).Within(3))
            {
                if (members.Any(p => (p - tile).LengthSquared() < spacing * spacing) || !Eligible(tile))
                    continue;
                members.Add(tile);
                if (members.Count == 4) return members.ToArray();
            }
            return [];
        }

        static bool Separate(Vector2I[] a, Vector2I[] b) =>
            a.All(x => b.All(y => (x - y).LengthSquared() > 16));

        foreach (var anchor in candidates)
        {
            var first = Group(anchor);
            if (first.Length == 0) continue;
            // Try a triangle near the original start, favouring twelve tiles
            // between anchors. Check actual walking routes on all three sides.
            var nearby = Search(anchor).Within(HumanExchange.Range).ToArray()
                .Where(p => (p - anchor).LengthSquared() >= 81)
                .OrderBy(p => Math.Abs((p - anchor).LengthSquared() - 144)).ToArray();
            foreach (var second in nearby)
            {
                var middle = Group(second);
                if (middle.Length == 0 || !Separate(first, middle)) continue;
                var reachable = Search(second).Within(HumanExchange.Range).ToArray().ToHashSet();
                foreach (var third in nearby.Where(p => (p - second).LengthSquared() >= 81 && reachable.Contains(p))
                    .OrderBy(p => Math.Abs((p - second).LengthSquared() - 144) + Math.Abs((p - anchor).LengthSquared() - 144)))
                {
                    var last = Group(third);
                    if (last.Length != 0 && Separate(first, last) && Separate(middle, last))
                        return [.. first, .. middle, .. last];
                }
            }
        }
        throw new InvalidOperationException("No three connected, safe founder groups with reachable food.");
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
        _predators.Clear();
        _prey.Clear();
        _preyById.Clear();
        foreach (var member in _animals.Ground.Members)
        {
            var animal = member.Agent;
            if (animal.Life.DeathCause != null || animal.Pasture != null)
                continue;
            bool threat = HumanEntityProfile.IsThreat(animal.Species);
            int food = _environment.Food.Meat(animal.Species);
            if (!threat && food == 0)
                continue;
            int id = _wildlifeIds.GetValue(animal, _ => new WildlifeIdentity(++_nextWildlifeId)).Id;
            var position = WorldPosition(animal);
            if (threat)
            {
                var tile = ThreatBucket(position);
                if (!_threatBuckets.TryGetValue(tile, out var bucket))
                {
                    bucket = _unusedThreatBuckets.TryPop(out var reuse) ? reuse : [];
                    _threatBuckets.Add(tile, bucket);
                }
                bucket.Add(_threats.Count);
                _threats.Add(new(id, position, animal.PursuingHuman));
                _predators.Add(id, animal);
            }
            else
            {
                _prey.Add(Sighting(id, member));
                _preyById.Add(id, member);
            }
        }
    }

    private bool RepelPredator(int id, Vector2 defender, int damage)
    {
        if (!_predators.TryGetValue(id, out var animal) || animal.Life.DeathCause != null)
            return false;
        animal.Life.TakeHit(damage, AnimalDeathCause.HumanDefense);
        if (animal.Life.DeathCause == null)
            animal.RepelFrom(defender - HumanMotion.Anchor(Vector2I.Zero));
        return true;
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
                        if (position.DistanceSquaredTo(_threats[index].Position) <= radius * radius
                            && _predators[_threats[index].Id].Life.DeathCause == null)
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

    private AnimalMember<GroundAnimalBehavior> LivePrey(int id) =>
        _preyById.TryGetValue(id, out var prey) && prey.Agent is { Pasture: null, Life.DeathCause: null } ? prey : null;

    private HumanPrey Sighting(int id, AnimalMember<GroundAnimalBehavior> prey) =>
        new(id, WorldPosition(prey.Agent), _environment.Food.Meat(prey.Agent.Species), prey.Agent.Species, prey.IsFemale);

    private HuntResult StrikePrey(int id, Vector2 hunter, int damage)
    {
        if (LivePrey(id) is not { } prey)
            return HuntResult.Miss;
        prey.Agent.Life.TakeHit(damage, AnimalDeathCause.HumanHunt);
        if (prey.Agent.Life.DeathCause == null)
        {
            prey.Agent.RepelFrom(hunter - HumanMotion.Anchor(Vector2I.Zero));
            return HuntResult.Wounded;
        }
        _prey.RemoveAll(sighting => sighting.Id == id);
        return HuntResult.Captured;
    }

    private bool Adopt(int id, LivestockPasture pasture)
    {
        if (LivePrey(id) is not { } prey || !_animals.Ground.TryAdopt(prey, pasture))
            return false;
        _prey.RemoveAll(sighting => sighting.Id == id);
        return true;
    }

    // Animal coordinates use integers for tile anchors; human coordinates already
    // include the shared ground anchor used by the scene's Y sorting.
    private static Vector2 WorldPosition(GroundAnimalBehavior animal) =>
        animal.Position + HumanMotion.Anchor(Vector2I.Zero);

    private sealed record WildlifeIdentity(int Id);
}
