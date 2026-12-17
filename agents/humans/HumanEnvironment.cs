using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Godot;
using Kinfield.Entities;
using Kinfield.Simulation;
using Kinfield.Structures;

namespace Kinfield.People;

internal readonly record struct HumanSighting(int Id, Vector2 Position, bool PursuingHuman = true)
{
    [field: Historical(25)] internal int? PursuedId { get; init; }
}
internal readonly record struct HumanPrey(int Id, Vector2 Position, int FoodUnits, AnimalSpecies? Species = null, bool Female = false);
internal enum HuntResult { Miss, Wounded, Captured }

[Flags]
internal enum Pressure
{
    None = 0, Tundra = 1, Mountain = 2, Forest = 4, Savanna = 8, Beach = 16, Village = 32,
    All = Tundra | Mountain | Forest | Savanna | Beach | Village,
}

// A simulation fixture or world adapter supplies terrain and live sites.
// Claims are shared by all humans in the environment; read queries don't mutate sites.
internal sealed class HumanEnvironment(Func<Vector2I, bool> walkable, int seed = 0)
{
    internal const float ThreatSightRadius = 4;
    private readonly Dictionary<Vector2I, HumanAgent> _sites = [];
    private readonly Dictionary<int, HumanAgent> _preyClaims = [];
    private readonly HashSet<Vector2I> _pastureTiles = [];
    private readonly List<LivestockPasture> _pastures = [];
    private readonly List<HumanAgent> _humans = [];
    private readonly List<HumanAgent> _living = [];
    private bool _hasDeaths;
    private readonly Dictionary<Vector2I, int> _traffic = [];
    private readonly HashSet<Vector2I> _roamTargets = [];
    private readonly Dictionary<Vector2I, List<HumanAgent>> _neighborhoods = [];
    private readonly HumanGroups _groups = new();
    [NonSerialized] private HumanReachability _decisionSearch;
    internal HumanRouteGrid Routes { get; init; }
    private HumanReachability _gridOwner;
    [NonSerialized] private RouteJob[] _jobs;
    private RouteJob _prepared;
    private double _time;
    [Historical(27)] private Random _exposure = new SimulationRandom(seed ^ 0x37ac91);
    [Historical(28)] private Random _cancer = new SimulationRandom(seed ^ 0x5b72f93);

    private sealed class RouteJob(HumanRouteGrid grid)
    {
        internal HumanMotion Motion;
        internal HumanReachability Search;

        internal void Prepare()
        {
            Search = Motion.Search(reuse: Search);
            Search.UseGrid(grid);
            Search.Within(16); // Common roaming and farming radius; extend on demand.
        }
    }

    internal IReadOnlyList<HumanAgent> Humans => _humans;
    internal IReadOnlyList<HumanAgent> Living => _living;
    internal HumanFamilies Families { get; } = new(seed);

    internal Func<Vector2I, bool> CanPlantTree { get; set; } = _ => false;
    internal Func<Vector2I, HumanAgent, bool> PlantTree { get; set; } = (_, _) => false;

    internal HumanCharacteristicSeeds CharacteristicSeeds { get; } = new(seed);
    internal HumanNames Names { get; } = new();
    internal PopulationLedger Ledger { get; init; }
    internal double Time => _time;
    internal Func<Vector2I, bool> Walkable { get; set; } = walkable;
    internal Pressure Pressures { get; set; } = Pressure.All;
    internal Func<Vector2I, RegionType> RegionAt { get; set; } = _ => RegionType.Coast;
    internal Func<Vector2I, Climate> ClimateAt { get; set; } = _ => default;

    internal Pressure PressureAt(Vector2I tile) => Pressures & (RegionAt(tile) switch
    {
        RegionType.Tundra => Pressure.Tundra,
        RegionType.Forest or RegionType.BirchWoods => Pressure.Forest,
        RegionType.Savanna => Pressure.Savanna,
        RegionType.Beach => Pressure.Beach,
        _ => Pressure.None,
    });

    // Peaks block travel. The walkable approaches can also be forest, tundra, etc.
    internal bool MountainTrail(Vector2I tile) =>
        RegionAt(tile + Vector2I.Left) == RegionType.Mountain || RegionAt(tile + Vector2I.Right) == RegionType.Mountain
        || RegionAt(tile + Vector2I.Up) == RegionType.Mountain || RegionAt(tile + Vector2I.Down) == RegionType.Mountain;

    // Some savanna grazing patches feed wildlife but not humans. A stable
    // tile mask keeps observations and harvests consistent without RNG draws.
    internal bool Edible(Vector2I tile) => ((tile.X ^ tile.Y) & 1) == 0 || PressureAt(tile) != Pressure.Savanna;
    internal Func<HumanResource, Vector2I, bool> HasResource { get; set; } = (_, _) => false;
    internal Func<Vector2I, string> OreAt { get; set; }
    internal Func<Vector2I, string> TakeOre { get; set; }
    internal Func<HumanAgent, bool> CanGatherMaterials { get; set; } = _ => true;
    internal HumanFood Food { get; } = HumanFood.Current;

    internal bool NearVillage(Vector2I tile, bool coreOnly = false) => _groups.NearVillage(tile, coreOnly);
    // A successful take returns a nonempty marker for one resource site.
    internal Func<HumanResource, Vector2I, string> TakeResource { get; set; } = (_, _) => null;
    internal Func<Vector2, IEnumerable<HumanSighting>> Threats { get; set; } = _ => [];
    internal Func<int, Vector2, int, bool> RepelPredator { get; set; }
    internal Action<Vector2, List<HumanSighting>> CollectThreats { get; set; }
    internal Func<Vector2, IEnumerable<HumanPrey>> Prey { get; set; } = _ => [];
    internal Func<int, HumanPrey?> ResolvePrey { get; set; } = _ => null;
    internal Func<int, Vector2, int, HuntResult> StrikePrey { get; set; } = (_, _, _) => HuntResult.Miss;
    internal Func<int, LivestockPasture, bool> AdoptPrey { get; set; }
    internal Func<Vector2I, bool> PastureSiteOpen { get; set; }
    internal Func<Vector2I, bool> BirthSiteOpen { get; set; } = _ => true;
    internal Func<Vector2I, bool> StockpileSiteOpen { get; set; }
    internal Func<Vector2I, bool> BuildingSiteOpen { get; set; }
    internal Func<Vector2I, bool> FarmSiteOpen { get; set; }
    internal Func<Vector2I, int> FarmElevation { get; set; } = _ => 0;
    internal HumanFarms Farms { get; } = new();
    internal IEnumerable<HumanVillage> Villages => _groups.Villages;
    internal VillageLayout Layout => _groups.Layout;
    internal HumanVillage VillageForPlacement(HumanAgent person) => _groups.VillageForPlacement(person);
    internal void MeetVillage(HumanAgent first, HumanAgent second) => _groups.Meet(first, second);

    internal bool IsVillageSite(Vector2I cell) => _groups.IsVillageSite(cell);
    internal bool IsFarmSite(Vector2I cell) => Farms.Plots.ContainsKey(cell);
    internal bool IsAgriculturalSite(Vector2I cell) => IsFarmSite(cell) || _pastureTiles.Contains(cell);
    internal IReadOnlyList<LivestockPasture> Pastures => _pastures;

    internal bool CanExpandHerd(HumanVillage village) => village.Pastures.Count == 0
        || (village.Pastures.Count == 1 && village.Pastures[0].Species != null && village.Beds >= 6);

    internal bool CanBuildPasture(Vector2I center, HumanVillage village, HumanAgent actor)
    {
        if (!CanExpandHerd(village) || PastureSiteOpen == null || AdoptPrey == null)
            return false;
        int elevation = FarmElevation(center);
        var bounds = LivestockPasture.AreaAt(center);
        for (int y = bounds.Position.Y; y < bounds.End.Y; y++)
            for (int x = bounds.Position.X; x < bounds.End.X; x++)
            {
                var tile = new Vector2I(x, y);
                if (!Walkable(tile) || !AgriculturalGroundOpen(tile, village, PastureSiteOpen)
                    || !SiteOpen(tile, actor) || HasTraffic(tile, actor) || FarmElevation(tile) != elevation)
                    return false;
            }
        return true;
    }

    internal bool TryBuildPasture(Vector2I center, HumanVillage village, HumanAgent actor)
    {
        if (!CanBuildPasture(center, village, actor))
            return false;
        var pasture = new LivestockPasture(center);
        village.Pastures.Add(pasture);
        _pastures.Add(pasture);
        var bounds = pasture.Bounds;
        for (int y = bounds.Position.Y; y < bounds.End.Y; y++)
            for (int x = bounds.Position.X; x < bounds.End.X; x++)
                _pastureTiles.Add(new(x, y));
        // Route after reserving the enclosure so the trail cannot cross the herd.
        Layout.ConnectPasture(this, village, new(center.X, bounds.End.Y));
        return true;
    }
    internal bool CanTill(Vector2I cell, HumanVillage village, HumanAgent actor)
        => SiteOpen(cell, actor) && !HasTraffic(cell, actor) && FarmGroundOpen(cell, village);

    internal bool FarmGroundOpen(Vector2I cell, HumanVillage village) => AgriculturalGroundOpen(cell, village, FarmSiteOpen);

    private bool AgriculturalGroundOpen(Vector2I cell, HumanVillage village, Func<Vector2I, bool> groundOpen)
    {
        int distance = village.DistanceSquaredToCenter(cell);
        return distance >= 9 && distance <= village.Radius * village.Radius
            && !IsVillageSite(cell) && !IsAgriculturalSite(cell) && !Layout.IsRoad(cell)
            && groundOpen?.Invoke(cell) == true
            && !VillageLayout.HasNeighbor(cell, IsVillageSite);
    }

    internal bool TryTill(Vector2I cell, HumanVillage village, HumanAgent actor)
    {
        if (!CanTill(cell, village, actor))
            return false;
        int elevation = FarmElevation(cell);
        if (!Farms.TryField(cell, village, elevation, out var field, out _))
            return false;
        Layout.EnsureHub(this, village);
        if (field == null && village.TownHall is { Complete: true })
        {
            var routes = Layout.FindRoutes(this, village);
            if (!routes.Cells.TryGetValue(cell, out var route))
                return false;
            Farms.Till(cell, village, elevation, field);
            Layout.ConnectField(this, village, routes, route.Parent, cell);
            return true;
        }
        Farms.Till(cell, village, elevation, field);
        return true;
    }

    internal int DeepestGeneration { get; private set; }

    internal int Register(HumanAgent human)
    {
        DeepestGeneration = Math.Max(DeepestGeneration, human.Generation);
        int id = _humans.Count;
        _humans.Add(human);
        _living.Add(human);
        var tile = human.Motion.Tile;
        AddNeighbor(Bucket(tile), human);
        ChangeTraffic(tile, 1);
        return id;
    }

    internal void RecordDeath() => _hasDeaths = true;

    internal void Advance(double delta)
    {
        if (delta <= 0)
            return;
        double previous = _time;
        _time += delta;
        // Check exposure on the simulation clock, independently of rendering and decision RNG.
        if (Math.Floor(previous / 3) != Math.Floor(_time / 3))
        {
            _exposure ??= new SimulationRandom(0); // Pre-27 snapshot.
            foreach (var human in _living)
                if (human.Death == HumanDeath.None && !human.IsIndoors)
                    human.CheckExposure(_exposure);
        }
        Farms.Advance(_time);
        _jobs ??= new RouteJob[Math.Min(8, System.Environment.ProcessorCount)];
        if (Routes != null && _living.Count >= 128 && _jobs.Length > 1)
            AdvanceBatches(delta);
        else
            foreach (var human in _living)
                human.Advance(delta);

        // Death can occur during iteration or in the preceding wildlife tick.
        // Compact in order, leaving the permanent family index untouched.
        if (_hasDeaths)
        {
            _living.RemoveAll(static human => human.Death != HumanDeath.None);
            _hasDeaths = false;
        }

        // Roll after this tick's aging, before births. Include sheltered residents.
        int firstYear = (int)((previous + 1e-7) / HumanLife.SecondsPerYear);
        int lastYear = (int)((_time + 1e-7) / HumanLife.SecondsPerYear);
        for (int year = firstYear; year < lastYear; year++)
        {
            _cancer ??= new SimulationRandom(0x5b72f93);
            foreach (var human in _living)
                human.Needs.Illness.CheckCancer(_cancer.NextDouble());
        }

        if (StockpileSiteOpen != null)
            _groups.Advance(this, Families, _time);
        Families.Advance(this, _time);
    }

    // Predict only terrain searches. Observe, choose, move and claim in the
    // original order, including decisions that weren't predictable at tick start.
    private void AdvanceBatches(double delta)
    {
        int start = 0;
        while (start < _living.Count)
        {
            int end = start, count = 0;
            while (end < _living.Count && count < _jobs.Length)
            {
                var human = _living[end++];
                if (human.Death != HumanDeath.None || human.Action != null || human.Motion.IsMoving
                    || human.Motion.HasAvoidance || human.IsIndoors)
                    continue;
                var job = _jobs[count++] ??= new RouteJob(Routes.Fork());
                job.Motion = human.Motion;
            }

            int revision = Routes.Revision;
            if (count >= Math.Min(6, _jobs.Length))
                Parallel.For(0, count, PrepareRoute);
            else
                count = 0;

            int next = 0;
            for (; start < end; start++)
            {
                var human = _living[start];
                // An earlier villager can chop or plant a tree in this batch.
                if (next < count && Routes.Revision == revision && _jobs[next].Motion == human.Motion)
                    _prepared = _jobs[next++];
                human.Advance(delta);
                _prepared = null;
            }
        }
    }

    private void PrepareRoute(int index) => _jobs[index].Prepare();

    internal bool SiteOpen(Vector2I cell, HumanAgent actor) =>
        !_sites.TryGetValue(cell, out var owner) || owner == actor;

    internal bool ClaimSite(Vector2I cell, HumanAgent actor) => _sites.TryAdd(cell, actor);
    internal void ReleaseSite(Vector2I cell) => _sites.Remove(cell);
    internal bool HasRoamTarget(Vector2I cell) => _roamTargets.Contains(cell);
    internal bool ClaimRoamTarget(Vector2I cell) => _roamTargets.Add(cell);
    internal void ReleaseRoamTarget(Vector2I cell) => _roamTargets.Remove(cell);
    internal bool PreyOpen(int id) => !_preyClaims.ContainsKey(id);
    internal bool ClaimPrey(int id, HumanAgent actor) => _preyClaims.TryAdd(id, actor);
    internal void ReleasePrey(int id) => _preyClaims.Remove(id);

    // Route lists outlive the decision; the incremental search itself does not.
    internal HumanReachability RentDecisionSearch(HumanMotion motion, bool avoidDanger)
    {
        if (_prepared is { } job && job.Motion == motion && avoidDanger && !motion.HasAvoidance
            && job.Search.Origin == motion.Tile)
        {
            _prepared = null;
            return job.Search;
        }
        var reuse = _decisionSearch;
        _decisionSearch = null;
        var search = motion.Search(avoidDanger, reuse);
        // Threat avoidance changes per person. Nested searches also need
        // independent scratch space until the outer search returns.
        if (Routes != null && _gridOwner == null && (!avoidDanger || !motion.HasAvoidance))
        {
            _gridOwner = search;
            search.UseGrid(Routes);
        }
        return search;
    }

    internal void ReturnDecisionSearch(HumanReachability search)
    {
        if (_gridOwner == search) _gridOwner = null;
        else if (search.UsesGrid) return; // Retained by its worker slot.
        _decisionSearch ??= search;
    }

    internal bool HasTraffic(Vector2I tile, HumanAgent except = null) =>
        _traffic.TryGetValue(tile, out int count)
        && (count > 1 || except is not { Death: HumanDeath.None, IsIndoors: false }
            || (tile != except.Motion.Tile && tile != except.Motion.StepTarget));

    internal void Move(HumanAgent human, Vector2I oldTile, Vector2I oldTarget)
    {
        if (human.Death != HumanDeath.None)
            return;
        var tile = human.Motion.Tile;
        var target = human.Motion.StepTarget;
        var oldBucket = Bucket(oldTile);
        var bucket = Bucket(tile);
        if (oldBucket != bucket)
        {
            RemoveNeighbor(oldBucket, human);
            AddNeighbor(bucket, human);
        }
        if (oldTile != tile && oldTile != target)
            ChangeTraffic(oldTile, -1);
        if (oldTarget != oldTile && oldTarget != tile && oldTarget != target)
            ChangeTraffic(oldTarget, -1);
        if (tile != oldTile && tile != oldTarget)
            ChangeTraffic(tile, 1);
        if (target != tile && target != oldTile && target != oldTarget)
            ChangeTraffic(target, 1);
    }

    internal void RemoveFromSpace(HumanAgent human)
    {
        var tile = human.Motion.Tile;
        var target = human.Motion.StepTarget;
        RemoveNeighbor(Bucket(tile), human);
        ChangeTraffic(tile, -1);
        if (target != tile)
            ChangeTraffic(target, -1);
    }

    internal void ReturnToSpace(HumanAgent human)
    {
        AddNeighbor(Bucket(human.Motion.Tile), human);
        ChangeTraffic(human.Motion.Tile, 1);
    }

    internal void FindThreats(Vector2 position, List<HumanSighting> results)
    {
        results.Clear();
        if (CollectThreats != null)
        {
            CollectThreats(position, results);
            return;
        }
        foreach (var threat in Threats(position))
            if (position.DistanceSquaredTo(threat.Position) <= ThreatSightRadius * ThreatSightRadius)
                results.Add(threat);
    }

    internal void FindNearby(Vector2 position, float radius, List<HumanAgent> results, bool ordered = true)
    {
        results.Clear();
        // An agent remains indexed by its last anchor while taking a one-tile step.
        var padding = Vector2.One * (radius + 1);
        var first = Bucket(HumanMotion.Cell(position - padding));
        var last = Bucket(HumanMotion.Cell(position + padding));
        float limit = radius * radius;
        for (int y = first.Y; y <= last.Y; y++)
            for (int x = first.X; x <= last.X; x++)
                if (_neighborhoods.TryGetValue(new(x, y), out var neighbors))
                    foreach (var human in neighbors)
                        if (position.DistanceSquaredTo(human.Motion.Position) <= limit)
                            results.Add(human);
        // Keep utility tie order independent of bucket migration.
        if (ordered)
            results.Sort(static (left, right) => left.Id.CompareTo(right.Id));
    }

    // Arithmetic shift implements floor division by four, including negative tiles.
    private static Vector2I Bucket(Vector2I tile) => new(tile.X >> 2, tile.Y >> 2);

    private void AddNeighbor(Vector2I bucket, HumanAgent human)
    {
        if (!_neighborhoods.TryGetValue(bucket, out var neighbors))
            _neighborhoods.Add(bucket, neighbors = []);
        neighbors.Add(human);
    }

    private void RemoveNeighbor(Vector2I bucket, HumanAgent human)
    {
        var neighbors = _neighborhoods[bucket];
        neighbors.Remove(human);
        if (neighbors.Count == 0)
            _neighborhoods.Remove(bucket);
    }

    private void ChangeTraffic(Vector2I tile, int change)
    {
        int count = _traffic.GetValueOrDefault(tile) + change;
        if (count == 0)
            _traffic.Remove(tile);
        else
            _traffic[tile] = count;
    }
}
