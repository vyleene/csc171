using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Kinfield.Entities;
using Kinfield.Simulation;
using Kinfield.Structures;

namespace Kinfield.People;

internal readonly record struct HumanSighting(int Id, Vector2 Position, bool PursuingHuman = true);
internal readonly record struct HumanPrey(int Id, Vector2 Position, int FoodUnits, AnimalSpecies? Species = null, bool Female = false);
internal enum HuntResult { Miss, Wounded, Captured }
internal enum HumanTickPhase { Perception, Action, Social, Families }
internal enum ExpansionReserve { Standard, Always, AtCapacity, BaseCapacity }

// A simulation fixture or world adapter supplies terrain and live sites.
// Claims are shared by all humans in the environment; read queries don't mutate sites.
internal sealed class HumanEnvironment(Func<Vector2I, bool> walkable, int seed = 0,
    FamilyPolicy policy = FamilyPolicy.Exchange, GeneticMode genetics = GeneticMode.NonGA)
{
    internal const float ThreatSightRadius = 4;
    private readonly Dictionary<Vector2I, HumanAgent> _sites = [];
    private readonly Dictionary<int, HumanAgent> _preyClaims = [];
    private readonly HashSet<Vector2I> _pastureTiles = [];
    private readonly List<LivestockPasture> _pastures = [];
    private readonly List<HumanAgent> _humans = [];
    private readonly Dictionary<Vector2I, int> _traffic = [];
    private readonly HashSet<Vector2I> _roamTargets = [];
    private readonly Dictionary<Vector2I, List<HumanAgent>> _neighborhoods = [];
    private readonly HumanGroups _groups = new();
    private HumanReachability _decisionSearch;
    private double _time;

    internal IReadOnlyList<HumanAgent> Humans => _humans;
    internal HumanFamilies Families { get; } = new(seed, policy, genetics);
    // Only the headless control runs opt into the pre-capacity rules.
    internal bool LegacyHousing { get; init; }
    internal bool PriorHousingPlans { get; set; }
    internal bool PriorForestryRules { get; set; }
    internal bool PriorDistrictRules { get; set; }
    internal Func<Vector2I, bool> CanPlantTree { get; init; } = _ => false;
    internal Func<Vector2I, HumanAgent, bool> PlantTree { get; init; } = (_, _) => false;
    internal bool LocalHousing => !LegacyHousing && !PriorHousingPlans;
    // Versions 1–3 required three clear tiles and drew numeric steps conditionally.
    internal bool PriorBirthRules { get; init; }
    internal bool LegacyTraits { get; init; }
    internal ExpansionReserve HousingReserve { get; set; }
    internal bool UseVillageJobs { get; set; } = true;
    internal HumanCharacteristicSeeds CharacteristicSeeds { get; } = new(seed);
    internal HumanNames Names { get; } = new();
    internal PopulationLedger Ledger { get; init; }
    internal double Time => _time;
    internal Func<Vector2I, bool> Walkable { get; } = walkable;
    internal Func<HumanResource, Vector2I, bool> HasResource { get; init; } = (_, _) => false;
    internal Func<HumanAgent, bool> CanGatherMaterials { get; init; } = _ => true;
    internal HumanFood Food { get; set; } = HumanFood.Current;
    internal bool PriorDistributionRules { get; set; }
    internal bool PredatorsAvoidVillages { get; set; } = true;
    internal bool NearVillage(Vector2I tile) => PredatorsAvoidVillages && _groups.NearVillage(tile);
    // A successful take returns a nonempty marker for one resource site.
    internal Func<HumanResource, Vector2I, string> TakeResource { get; init; } = (_, _) => null;
    internal Func<Vector2, IEnumerable<HumanSighting>> Threats { get; init; } = _ => [];
    internal Func<int, Vector2, int, bool> RepelPredator { get; init; }
    internal Action<Vector2, List<HumanSighting>> CollectThreats { get; init; }
    internal Func<Vector2, IEnumerable<HumanPrey>> Prey { get; init; } = _ => [];
    internal Func<int, HumanPrey?> ResolvePrey { get; init; } = _ => null;
    internal Func<int, Vector2, int, HuntResult> StrikePrey { get; init; } = (_, _, _) => HuntResult.Miss;
    internal Func<int, LivestockPasture, bool> AdoptPrey { get; init; }
    internal Func<Vector2I, bool> PastureSiteOpen { get; init; }
    internal Func<Vector2I, bool> BirthSiteOpen { get; init; } = _ => true;
    internal Func<Vector2I, bool> StockpileSiteOpen { get; init; }
    internal Func<Vector2I, bool> BuildingSiteOpen { get; init; }
    internal Func<Vector2I, bool> FarmSiteOpen { get; init; }
    internal Func<Vector2I, int> FarmElevation { get; init; } = _ => 0;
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
        || (UseVillageJobs && village.Pastures.Count == 1 && village.Pastures[0].Species != null && village.Beds >= 6);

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
    internal StudyStreams Study { get; init; }
    internal Action<string, bool> RecordAccess { get; set; }

    // Match the six-step terrain limit on village negotiations. Ignore temporary danger.
    internal bool MeetingAllowed(string kind, HumanAgent person, Vector2I destination)
    {
        if (Study == null && RecordAccess == null) return true;
        var search = RentDecisionSearch(person.Motion, avoidDanger: false);
        bool reachable = search.Within(6).Contains(destination);
        ReturnDecisionSearch(search);
        RecordAccess?.Invoke(kind, reachable);
        return Study == null || reachable;
    }

    internal Action<HumanActionKind, HumanActionStatus> RecordOutcome { get; set; }
    internal Action<FamilyObservation> RecordOpportunity { get; set; }
    internal bool DetailedChecks { get; set; }
    // Optional stress instrumentation. Values are Stopwatch ticks.
    internal Action<long> RecordDecisionTime { get; set; }
    internal Action<HumanTickPhase, long> RecordTickTime { get; set; }
    // Optional pre-birth observer. A null village marks a check with no settled members.
    internal Action<HumanFamilies, HumanVillage, HumanAgent[], double> RecordFamilyCheck { get; set; }
    // One observation per village check with a spare bed and elapsed cooldown.
    internal Action<HumanFamilies.PairStage, int> RecordSelection { get; set; }
    internal Action<HumanAgent, HumanAgent, int, double, int> RecordBirth { get; set; }
    internal Action<string, HumanAgent, HumanAgent> RecordFamilyEvent { get; set; }
    internal Action<HumanAgent, HumanExchange.Visit, HumanExchange.Barrier?> RecordVisit { get; set; }

    internal int Register(HumanAgent human)
    {
        int id = _humans.Count;
        _humans.Add(human);
        var tile = human.Motion.Tile;
        AddNeighbor(Bucket(tile), human);
        ChangeTraffic(tile, 1);
        return id;
    }

    internal void Advance(double delta)
    {
        if (delta <= 0)
            return;
        _time += delta;
        Farms.Advance(_time);
        foreach (var human in _humans)
            human.Advance(delta);
        var record = RecordTickTime;
        long started = record == null ? 0 : Stopwatch.GetTimestamp();
        if (StockpileSiteOpen != null)
            _groups.Advance(this, Families, _time);
        Families.Advance(this, _time);
        record?.Invoke(HumanTickPhase.Families, Stopwatch.GetTimestamp() - started);
    }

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
        var reuse = _decisionSearch;
        _decisionSearch = null;
        return motion.Search(avoidDanger, reuse);
    }

    internal void ReturnDecisionSearch(HumanReachability search) => _decisionSearch ??= search;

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
