using System;
using System.Collections.Generic;
using System.Linq;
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
    [NonSerialized] private readonly Batch _art = HumanEntityProfile.BuildArt();
    private readonly Dictionary<int, GroundAnimalBehavior> _predators = [];
    private readonly List<HumanSighting> _threats = [];
    private readonly Dictionary<Vector2I, List<int>> _threatBuckets = [];
    [NonSerialized] private readonly Stack<List<int>> _unusedThreatBuckets = [];
    private readonly List<int> _nearbyThreats = []; // Legacy scratch buffer in v19/v20 snapshots.
    private readonly List<HumanPrey> _prey = [];
    private readonly Dictionary<int, AnimalMember<GroundAnimalBehavior>> _preyById = [];
    private int _nextWildlifeId;
    private readonly HumanEnvironment _environment = null!;
    private readonly WorldAnimals _animals = null!;
    private readonly SimulationRandom _placementRandom;
    [NonSerialized] private float[] _renderHealth = [];
    [NonSerialized] private int[] _renderIds = [];
    [NonSerialized] private Vector2[] _renderPositions = [];
    [NonSerialized] private int[] _renderPoses = [];
    [NonSerialized] private int _renderCount = -1;

    public double SimulationSeconds() => _environment.Time;
    // Repeated 1/30 or 1/60 steps can land a few nanoseconds short of a boundary.
    public int WorldYear() => 1 + (int)((_environment.Time + 1e-7) / HumanLife.SecondsPerYear);

    // Family indices are stable even when people die or leave the renderer indoors.
    public Vector2 HumanPosition(int index) =>
        (uint)index < _environment.Humans.Count && _environment.Humans[index].Death == HumanDeath.None
            ? _environment.Humans[index].Motion.Position : Vector2.Inf;

    // The simulation can be one batch ahead of the sprites. Render IDs are
    // packed in family-index order; indoor residents have no sprite to follow.
    public Vector2 DisplayedHumanPosition(int index)
    {
        var current = HumanPosition(index);
        if (_renderCount <= 0 || !current.IsFinite())
            return current;
        int slot = Array.BinarySearch(_renderIds, 0, _renderCount, index);
        return slot >= 0 ? _renderPositions[slot] : current;
    }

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

    internal WorldHumans() { }

    internal WorldHumans(string seed, TerrainKernel terrain, WorldAnimals animals, VegetationKernel vegetation,
        PopulationLedger ledger, int founderCount)
    {
        _animals = animals;
        int humanSeed = unchecked((int)TerrainMath.TextSeed("humans:" + seed));
        _placementRandom = new(humanSeed);
        _environment = new(animals.IsWalkable, humanSeed)
        {
            Ledger = ledger,
            Routes = new(terrain.Grid),
        };
        Bind(terrain, vegetation);
        UpdateWildlife();
        SeedFounders(terrain, vegetation, new Random(humanSeed), founderCount);
        _history.Add(MeasurePopulation());
    }

    internal void Bind(TerrainKernel terrain, VegetationKernel vegetation)
    {
        var animals = _animals;
        _environment.RegionAt = tile => (RegionType)terrain.RegionTypeAt(tile);
        _environment.ClimateAt = vegetation.ClimateAt;
        _environment.Walkable = animals.IsWalkable;
        // Until a group has a stockpile, leave founders free to meet and forage.
        _environment.OreAt = vegetation.OreAt;
        _environment.TakeOre = vegetation.TakeOre;
        _environment.CanGatherMaterials = human => human.Village != null;
        bool ForestGround(Vector2I tile) =>
            _environment.RegionAt(tile) is RegionType.Forest or RegionType.BirchWoods && animals.IsWalkable(tile);
        _environment.CanPlantTree = tile => ForestGround(tile) && vegetation.SparsePlantingSite(tile)
            && RegrowthSiteOpen(tile, null);
        _environment.PlantTree = (tile, planter) => ForestGround(tile) && vegetation.PlantTree(tile, planter);
        _environment.HasResource = (kind, tile) => kind switch
        {
            HumanResource.Food => animals.Ground.HasForage(tile) && _environment.Edible(tile),
            HumanResource.Tree => vegetation.HasMaterial(kind, tile) && !animals.Flying.IsOccupied(tile),
            _ => vegetation.HasMaterial(kind, tile),
        };
        _environment.TakeResource = (kind, tile) => kind switch
        {
            HumanResource.Food => _environment.Edible(tile) && animals.Ground.TryTakeForage(tile) ? "food_forage_berries" : null,
            HumanResource.Tree => HarvestTree(tile),
            _ => vegetation.TakeMaterial(kind, tile),
        };
        _environment.StockpileSiteOpen = VillageSiteOpen;
        _environment.BuildingSiteOpen = VillageSiteOpen;
        _environment.FarmSiteOpen = tile => IsInland(tile) && VillageSiteOpen(tile);
        _environment.PastureSiteOpen = tile => IsInland(tile) && vegetation.IsClearVillageSite(tile, allowForage: true)
            && !animals.Ground.IsOccupied(tile);
        _environment.FarmElevation = FarmLevel;
        _environment.BirthSiteOpen = tile => !animals.Ground.IsOccupied(tile);
        _environment.Threats = _ => _threats;
        _environment.CollectThreats = FindThreats;
        _environment.RepelPredator = RepelPredator;
        _environment.Prey = _ => _prey;
        _environment.ResolvePrey = id => LivePrey(id) is { } prey ? Sighting(id, prey) : null;
        _environment.StrikePrey = StrikePrey;
        _environment.AdoptPrey = Adopt;
        vegetation.TravelChanged += _environment.Routes.Invalidate;
        animals.Ground.Humans = _environment;
        foreach (var human in _environment.Living)
            if (human.Death == HumanDeath.None)
                human.Motion.Bind(_environment, human);
        foreach (var pasture in _environment.Pastures)
            pasture.Navigation.Bind(pasture.Bounds.HasPoint, pasture.Bounds.HasPoint);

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
            // Construction lots are reserved before the clearing request is issued.
            bool clearing = _environment.IsVillageSite(tile) || _environment.Layout.IsRoad(tile)
                || _environment.IsAgriculturalSite(tile);
            if (animals.Flying.IsOccupied(tile) || vegetation.TakeMaterial(HumanResource.Tree, tile, clearing) is not { } wood)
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
        if (WorldYear() > _history[^1].Year)
            _history.Add(MeasurePopulation());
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
        // Headless callers may not have requested a render snapshot yet.
        bool displayed = _renderCount >= 0;
        int count = displayed ? _renderCount : _environment.Humans.Count;
        for (int slot = 0; slot < count; slot++)
        {
            var human = _environment.Humans[displayed ? _renderIds[slot] : slot];
            if (human.Death != HumanDeath.None || (!displayed && human.IsIndoors))
                continue;
            var position = displayed ? _renderPositions[slot] : human.Motion.Position;
            var center = position + Vector2.Up * 0.25f;
            float distance = point.DistanceSquaredTo(center);
            if (distance >= best)
                continue;
            best = distance;
            closest = human;
        }
        return closest;
    }

    public Vector2 HoverHuman(Vector2 point, float radius) =>
        HumanAt(point, radius) is { } human ? DisplayedHumanPosition(human.Id) : Vector2.Inf;

    public string HumanNameAt(Vector2 point, float radius) =>
        HumanAt(point, radius)?.Name.Full ?? "";

    // Only build the full profile on click.
    public Batch InspectTraits(Vector2 point) => InspectNearby(point, 0.5f);

    public Batch InspectNearby(Vector2 point, float radius) => Profile(HumanAt(point, radius));

    public Batch InspectHuman(int index) =>
        (uint)index < _environment.Humans.Count ? Profile(_environment.Humans[index]) : new();

    public Batch InspectFamilyMember(int index) =>
        (uint)index < _environment.Humans.Count ? Profile(_environment.Humans[index], includeDeceased: true) : new();

    public bool AreBloodRelatives(int first, int second)
    {
        var roster = _environment.Humans;
        return (uint)first < roster.Count && (uint)second < roster.Count
            && _environment.Families.AreBloodRelatives(roster[first], roster[second]);
    }

    private Batch Profile(HumanAgent closest, bool includeDeceased = false)
    {
        if (closest == null || (!includeDeceased && closest.Death != HumanDeath.None))
            return new();
        Batch traits = new(), catalog = new();
        foreach (var entry in HumanTraits.Catalog)
        {
            var info = new Batch
            {
                ["icon"] = entry.Icon, ["category"] = entry.Category.ToString(),
                ["effect"] = entry.Effect,
                ["rule"] = entry.Rule, ["opposite"] = entry.OppositeName,
            };
            catalog[entry.Name] = info;
            if (closest.Traits.Has(entry.Trait)) traits[entry.Name] = info;
        }
        Batch origins = new(), changes = new();
        foreach (var gene in HumanAttributes.Genes)
        {
            int i = (int)gene;
            string name = gene.ToString();
            var record = closest.Inheritance;
            if (record == null)
            {
                origins[name] = closest.Origin.ToString();
                continue;
            }
            int parent = (record.FatherAttributes >> i) & 1;
            string side = parent == 0 ? "Mother" : "Father";
            origins[name] = record.SbxScores == null ? side : $"SBX ({side} side)";
            int before = record.SbxScores?[i] ?? closest.Parents[parent].Attributes[gene];
            int step = record.Steps?[i] ?? 0;
            if (step != 0 || before != closest.Attributes[gene])
                changes[name] = new Batch { ["before"] = before, ["step"] = step };
        }
        return new()
        {
            ["sources"] = origins, ["changes"] = changes,
            ["id"] = closest.PopulationId,
            ["full_name"] = closest.Name.Full,
            ["generation"] = closest.Generation,
            ["index"] = closest.Id,
            ["traits"] = traits,
            ["catalog"] = catalog,
            ["max_hp"] = closest.Needs?.HP.Maximum ?? 0,
            ["vitals"] = closest.Death == HumanDeath.None ? InspectVitals(closest.Id) : new Batch
            {
                ["dead"] = true, ["portrait"] = Portrait(closest),
                ["birth_date"] = HistoryDate(closest.BirthTime),
                ["death_date"] = HistoryDate(closest.DeathTime),
                ["cause"] = closest.Death == HumanDeath.OldAge ? "Old age" : closest.Death.ToString(),
                ["stage"] = closest.Life.Stage.ToString(),
                ["age"] = (int)(closest.Life.Age / HumanLife.SecondsPerYear),
            },
            ["scores"] = Scores(closest.Attributes),
        };
    }

    private static string HistoryDate(double? time)
    {
        if (time == null) return "Unknown";
        int year = (int)Math.Floor((time.Value + 1e-7) / HumanLife.SecondsPerYear);
        return year < 0 ? $"{-year} yr before Year 1" : $"Year {year + 1}";
    }

    private static Batch Scores(HumanAttributes attributes)
    {
        Batch values = new();
        foreach (var gene in HumanAttributes.Genes) values[gene.ToString()] = attributes[gene];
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

    // Bound the view by relationship, not by absolute generation. In particular,
    // a parent's half-siblings and their children still belong on that side.
    public Godot.Collections.Array<Batch> FamilyLineage(int index)
    {
        Godot.Collections.Array<Batch> result = [];
        var roster = _environment.Humans;
        if ((uint)index >= roster.Count) return result;
        var root = roster[index];
        var children = roster.SelectMany(child => child.Parents.Select(parent => (parent, child)))
            .ToLookup(pair => pair.parent, pair => pair.child);
        var cards = new Dictionary<HumanAgent, Batch>();

        bool Add(HumanAgent person, int row, string role, string side = "")
        {
            if (person == root) return false;
            if (cards.TryGetValue(person, out var existing))
            {
                if (side != "" && (string)existing["role"] == role && (string)existing["side"] != side)
                    existing["side"] = "Both sides";
                return false;
            }
            var card = FamilyCard(person);
            card["distance"] = row;
            card["role"] = role;
            card["side"] = side;
            cards.Add(person, card);
            return true;
        }

        // Direct relatives take precedence if branches meet in the same person.
        foreach (var parent in root.Parents)
            Add(parent, -1, parent.Female ? "Mother" : "Father");
        foreach (var child in children[root])
            Add(child, 1, child.Female ? "Daughter" : "Son");
        foreach (var parent in root.Parents)
        foreach (var sibling in children[parent])
        {
            bool half = !sibling.Parents.All(root.Parents.Contains);
            string role = half ? (sibling.Female ? "Half-sister" : "Half-brother")
                               : (sibling.Female ? "Sister" : "Brother");
            Add(sibling, 0, role);
        }

        var branches = new List<HumanAgent>();
        foreach (var parent in root.Parents.OrderByDescending(p => p.Female))
        {
            string side = parent.Female ? "Maternal" : "Paternal";
            foreach (var grandparent in parent.Parents.OrderByDescending(p => p.Female))
            {
                Add(grandparent, -2, grandparent.Female ? "Grandmother" : "Grandfather", side);
                foreach (var relative in children[grandparent])
                    if (Add(relative, -1, relative.Female ? "Aunt" : "Uncle", side))
                        branches.Add(relative);
            }
        }
        foreach (var relative in branches)
        foreach (var cousin in children[relative])
            Add(cousin, 0, "Cousin", (string)cards[relative]["side"]);

        // Keep the other parents of the inspected person's children, but don't
        // expand their families or the partners of every collateral relative.
        foreach (var child in children[root])
        foreach (var partner in child.Parents)
            if (Add(partner, 0, "Partner"))
                cards[partner]["partner_of"] = index;

        foreach (var (person, card) in cards)
        {
            int row = (int)card["distance"];
            card["parent_ids"] = person.Parents.Where(p => p == root ? row == 1 :
                cards.TryGetValue(p, out var parent) && (int)parent["distance"] == row - 1)
                .Select(p => p.Id).ToArray();
            card["parent_names"] = string.Join("\n", person.Parents.Select(p =>
                $"{(p.Female ? "Mother" : "Father")}: {p.Name.Full}"));
            result.Add(card);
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
        var partners = new HashSet<int>();
        foreach (var parent in person.Parents.OrderByDescending(p => p.Female))
        {
            var card = FamilyCard(parent);
            card["scores"] = Scores(parent.Attributes);
            parents.Add(card);
        }
        foreach (var child in roster)
        {
            if (!child.Parents.Contains(person)) continue;
            children.Add(FamilyCard(child));
            foreach (var parent in child.Parents)
                if (parent != person) partners.Add(parent.Id);
        }
        data["partner_indices"] = partners.Order().ToArray();
        data["parents"] = parents;
        data["children"] = children;

        var record = person.Inheritance;
        if (record != null)
        {
            data["father_mask"] = (int)record.FatherAttributes;
            if (record.SbxScores != null) data["sbx_scores"] = record.SbxScores;
            data["mutation_mask"] = (int)record.MutatedAttributes;
            data["steps"] = record.Steps?.Select(step => (int)step).ToArray() ?? new int[HumanAttributes.Genes.Length];
        }
        Batch traits = new(), icons = new(), categories = new(), comparisons = new();
        foreach (var entry in HumanTraits.Catalog)
        {
            bool expressed = person.Traits.Has(entry.Trait);
            bool mother = person.Parents.Any(p => p.Female && p.Traits.Has(entry.Trait));
            bool father = person.Parents.Any(p => !p.Female && p.Traits.Has(entry.Trait));
            if (!expressed && !mother && !father) continue;
            icons[entry.Name] = entry.Icon;
            categories[entry.Name] = entry.Category.ToString();
            if (expressed) traits[entry.Name] = entry.Rule;
            string source = (mother, father) switch
            {
                (true, true) => "Both parents",
                (true, false) => "Mother",
                (false, true) => "Father",
                _ => "Newly expressed",
            };
            comparisons[entry.Name] = record == null ? entry.Rule : expressed ? source :
                $"{source} only: " + string.Join(", ", entry.Requirements
                    .Where(r => !r.Met(person.Attributes))
                    .Select(r => $"{r} (child: {person.Attributes[r.Gene]})"));
        }
        data["comparisons"] = comparisons;
        data["traits"] = traits;
        data["trait_icons"] = icons;
        data["trait_categories"] = categories;
        return data;
    }

    public Batch FamilySummary()
    {
        int latest = -1, births = 0, alive = 0, adults = 0, elders = 0;
        foreach (var person in _environment.Humans)
        {
            if (person.Origin == EntryOrigin.Birth)
            {
                births++;
                latest = person.Id;
            }
            if (person.Death != HumanDeath.None) continue;
            alive++;
            if (person.Life.Stage == HumanStage.Adult) adults++;
            if (person.Life.Stage == HumanStage.Elder) elders++;
        }
        return new()
        {
            ["count"] = _environment.Humans.Count, ["alive"] = alive, ["births"] = births,
            ["latest"] = latest, ["depth"] = _environment.DeepestGeneration, ["adults"] = adults, ["elders"] = elders,
        };
    }

    private static double Diversity(IEnumerable<HumanAgent> people, Batch means = null)
    {
        double spread = 0;
        foreach (var gene in HumanAttributes.Genes)
        {
            double mean = people.Average(h => (double)h.Attributes[gene]);
            if (means != null) means[gene.ToString()] = mean;
            spread += Math.Sqrt(people.Average(h => Math.Pow(h.Attributes[gene] - mean, 2)));
        }
        return spread / HumanAttributes.Genes.Length;
    }

    public Godot.Collections.Array<Batch> FamilyGenerations()
    {
        Godot.Collections.Array<Batch> result = [];
        foreach (var group in _environment.Humans.GroupBy(h => h.Generation).OrderBy(g => g.Key))
        {
            Batch means = new();
            double diversity = Diversity(group, means);
            var traits = HumanTraits.Catalog.Select(t => (t.Name, Count: group.Count(h => h.Traits.Has(t.Trait))))
                .OrderByDescending(t => t.Count).FirstOrDefault();
            result.Add(new()
            {
                ["generation"] = group.Key, ["total"] = group.Count(),
                ["alive"] = group.Count(h => h.Death == HumanDeath.None),
                ["trait"] = traits.Count == 0 ? "-" : traits.Name, ["carriers"] = traits.Count,
                ["index"] = group.Last().Id, ["means"] = means,
                ["diversity"] = diversity,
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
            ["elder_age"] = human.Life.ElderThreshold / HumanLife.SecondsPerYear,
            ["lifespan"] = human.MaximumAge / HumanLife.SecondsPerYear,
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
                HumanWork.Blacksmith => "Blacksmith",
                HumanWork.Medicine => "Medic",
                _ => "",
            },
            ["defense"] = human.DefenseDescription.TrimEnd(),
            ["weapon_damage"] = human.WeaponDamage,
            ["job_detail"] = human.DefenseDescription + human.GearDescription + (human.Job switch
            {
                HumanWork.Foraging => "Gathers food, tracks wild game and can lead hunting parties.",
                HumanWork.Farming => "Plants, tends and harvests village crops.",
                HumanWork.Livestock => "Cares for livestock and collects milk and eggs.",
                HumanWork.Materials => "Gathers wood and stone, mines ore and recovers abandoned supplies.",
                HumanWork.Construction => "Builds and upgrades homes and town halls.",
                HumanWork.Provisioning => "Brings surplus food to empty home pantries.",
                HumanWork.Blacksmith => "Forges pickaxes and swords from delivered ore.",
                HumanWork.Medicine => "Treats wounded neighbors while the village needs care.",
                _ => "",
            }),
            ["action"] = (human.Action ?? Kind.Idle).ToString(),
            ["region"] = _environment.RegionAt(human.Motion.Tile).ToString(),
            ["mountain_trail"] = _environment.MountainTrail(human.Motion.Tile),
            ["range"] = human.ResourceRange,
            ["travel_cost"] = HumanNeeds.TravelFatigue(1, human.TravelStamina),
            ["large_village"] = human.Village is { UseLocalPantries: true },
            ["age_effects"] = stage == HumanStage.Adult ? "Adult: full gene scores for actions." :
                "Age-adjusted scores for actions (not inherited):\n" + string.Join("\n",
                    HumanAttributes.Genes.Where(g => human.Attributes.Effective(g, stage) != human.Attributes[g])
                        .Select(g => $"{g}: {human.Attributes[g]} -> {human.Attributes.Effective(g, stage):0.##}")),
            ["fitness"] = HumanGenetics.Fitness(human),
            ["efficiency"] = HumanGenetics.Efficiency(human),
            ["net_value"] = human.NetValue,
            ["hp"] = human.Needs.HP.Current,
            ["condition"] = human.Needs.HP.Condition.ToString(),
            ["recovery_delay"] = human.Needs.HP.RecoveryDelay,
            ["healing_rate"] = human.NaturalHealingRate,
            ["mobility"] = human.Needs.Mobility,
            ["disease"] = human.Needs.Illness.Active.ToString(),
            ["thermal_condition"] = human.Needs.ThermalCondition,
            ["thermal_stress"] = human.Needs.ThermalStress,
            ["thermal_seconds"] = human.Needs.SecondsToThermalDeath(human.ThermalRate),
            ["thermal_rate"] = human.ThermalRate,
            ["cancer_years_left"] = human.Needs.Illness.CancerRemaining / HumanLife.SecondsPerYear,
            ["capacity"] = human.Needs.Illness.Capacity,
            ["incubation"] = human.Needs.Illness.Incubation,
            ["symptoms"] = human.Needs.Illness.Symptoms,
            ["infection"] = human.Needs.Illness.WoundInfection,
            ["illness_damage"] = human.Needs.Illness.TotalDamageRate,
            ["cold_immunity"] = human.Needs.Illness.ColdImmunity,
            ["fever_immunity"] = human.Needs.Illness.FeverImmunity,
            ["resistance"] = human.Resistance,
            ["starving"] = human.Needs.Starving,
            ["exhausted"] = human.Needs.Exhausted,
            ["satiety"] = 1 - human.Needs.Hunger,
            ["energy"] = 1 - human.Needs.Fatigue,
        };
    }

    public Batch GetRenderState()
    {
        int count = 0;
        Godot.Collections.Dictionary<Vector2I, int> treeHits = [];
        // The living roster retains family-ID order without scanning past generations.
        var humans = _environment.Living;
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
            if (human.MiningSite is { } rock && rock.X != human.Motion.Tile.X)
                facesLeft = rock.X < human.Motion.Tile.X;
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
            _renderPoses[count] = HumanEntityProfile.ArtId(stage, human.Female)
                | ((int)Clip(human, stage) << 3) | (facesLeft ? 256 : 0) | (actionFrame << 9);
            count++;
        }
        _renderCount = count;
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
        if (human.Camping) return HumanClip.Rest;
        if (human.Motion.IsMoving)
            return human.Action switch
            {
                Kind.Flee or Kind.Assist => HumanClip.Flee,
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
            Kind.Mine when human.IsWorking => human.MiningClip,
            Kind.Forge when human.IsWorking => HumanClip.Forge,
            Kind.CraftGear when human.IsWorking => HumanClip.CraftAxe,
            Kind.DeliverOre or Kind.CollectGear or Kind.Salvage when human.IsWorking => HumanClip.Stockpile,
            Kind.Fight => human.ArmedClip,
            Kind.Weed when human.IsWorking => HumanClip.Weed,
            Kind.GatherStone when human.IsWorking => HumanClip.GatherStone,
            Kind.CraftAxe when human.IsWorking => HumanClip.CraftAxe,
            Kind.Chop when human.IsWorking => HumanClip.Chop,
            Kind.Eat when human.IsWorking => HumanClip.Eat,
            Kind.OfferFood => HumanClip.Give,
            Kind.ReceiveFood => HumanClip.Receive,
            Kind.Hunt when human.IsWorking => human.Inventory.Weapon == Weapon.None ? HumanClip.Hunt : human.ArmedClip,
            Kind.StockpileWithdraw when human.IsWorking && stage != HumanStage.Adult => HumanClip.Receive,
            Kind.StockpileDeposit or Kind.StockpileWithdraw when human.IsWorking => HumanClip.Stockpile,
            Kind.BuildStructure or Kind.BuildPasture when human.IsWorking => HumanClip.Build,
            _ => HumanClip.Idle,
        };
    }

    private void SeedFounders(TerrainKernel terrain, VegetationKernel vegetation, Random random, int founderCount)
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
                // Place the core group first. Only extend it on safe, food-rich tiles.
                if (founders.Count >= HumanEntityProfile.OriginalFounderCount && (!ClearOfThreats(tile) || !HasStartingFood(tile)))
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
        _nearbyThreats.Clear();
        _threats.Clear();
        _predators.Clear();
        _prey.Clear();
        _preyById.Clear();
        foreach (var member in _animals.Ground.Members)
        {
            var animal = member.Agent;
            if (animal.Life.DeathCause != null || animal.Pasture != null)
                continue;
            bool threat = HumanEntityProfile.IsThreat(animal.Species) && (animal.Species != AnimalSpecies.Wolf || animal.Life.IsMature);
            int food = _environment.Food.Meat(animal.Species);
            if (!threat && food == 0)
                continue;
            if (animal.WildlifeId == 0) animal.WildlifeId = ++_nextWildlifeId;
            int id = animal.WildlifeId;
            var position = WorldPosition(animal);
            if (threat)
            {
                // Index the sight box once per predator, not once per observer.
                // Each bucket already follows the tick's wildlife order.
                var extent = Vector2.One * HumanEnvironment.ThreatSightRadius;
                var first = ThreatBucket(position - extent);
                var last = ThreatBucket(position + extent);
                for (int y = first.Y; y <= last.Y; y++)
                for (int x = first.X; x <= last.X; x++)
                {
                    Vector2I tile = new(x, y);
                    if (!_threatBuckets.TryGetValue(tile, out var bucket))
                    {
                        bucket = _unusedThreatBuckets.TryPop(out var reuse) ? reuse : [];
                        _threatBuckets.Add(tile, bucket);
                    }
                    bucket.Add(_threats.Count);
                }
                _threats.Add(new(id, position, animal.PursuingHuman) { PursuedId = animal.PackTarget?.Human?.Id });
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
        if (!_threatBuckets.TryGetValue(ThreatBucket(position), out var bucket)) return;
        foreach (int index in bucket)
        {
            var threat = _threats[index];
            if (position.DistanceSquaredTo(threat.Position) <= radius * radius
                && _predators[threat.Id].Life.DeathCause == null)
                results.Add(threat);
        }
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

}
