#nullable enable

using System;
using System.Collections.Generic;
using Kinfield.AI.Fsm;
using Kinfield.Entities;
using Kinfield.People;
using Godot;

namespace Kinfield.Simulation;

public enum GroundAnimalAction { Idle, Roam, Graze, Rest, Flee, Hunt, Produce }

public sealed partial class GroundAnimalBehavior
{
    private const double EmergencyDanger = 0.20;
    private const double ThreatRadius = 4;
    private const float ThreatQueryRadius = 5.5f;
    private const double StallPause = 4;

    private GroundAnimalNavigation _navigation;
    private readonly GroundAnimalNavigation? _terrain;
    private HumanEnvironment? _humans;
    private readonly GroundAnimalMotion _motion;
    private readonly Random _random;
    private readonly Random _routeRandom;
    private readonly PredatorHunt? _hunt;
    private readonly List<Vector2I> _recentRoamTiles = [];
    private readonly StateMachine<GroundAnimalBehavior> _machine;
    private ActiveState? Current => _machine.Current as ActiveState;
    private Func<Vector2I, bool> _consumeForage = null!;
    private Func<AnimalSpecies, bool>? _canHunt;
    private Vector2 _roamHeading;
    private Vector2 _defender;
    private double _repelledFor;
    private double _decisionRemaining;
    private double _roamPause;
    private double _foodRetry;
    private double _outsideSeconds;
    private double _returnRetry;
    private Vector2I? _herdTarget;
    private double _productiveTime;
    internal bool IsProducer { get; set; }
    internal bool HasProduce { get; private set; }

    internal int CollectProduce(HumanInventory inventory)
    {
        int units = Species == AnimalSpecies.Cow ? 3 : 2;
        if (!HasProduce || Life.DeathCause != null || !inventory.StoreFood(units)) return 0;
        HasProduce = false;
        return units;
    }

    public GroundAnimalBehavior(AnimalSpecies species, Vector2I start, GroundAnimalNavigation navigation,
        Random random, double initialAgeSeconds = 0) : this(EntityProfiles.Get(species), start, navigation, random, initialAgeSeconds)
    {
    }

    internal GroundAnimalBehavior(EntityProfile profile, Vector2I start, GroundAnimalNavigation navigation,
        Random random, double initialAgeSeconds = 0)
    {
        Profile = profile;
        Life = new(profile, initialAgeSeconds);
        _navigation = navigation;
        _motion = new(start, Rates.TilesPerSecond);
        if (profile.Hunt is { } hunt)
        {
            _terrain = navigation;
            _navigation = navigation.Excluding(NearVillage);
            _hunt = new(_navigation, _motion, hunt);
        }
        Hunger = Rates.InitialHunger;
        Fatigue = Rates.InitialFatigue;
        _random = random;
        double decisionOffset = random.NextDouble();
        _decisionRemaining = decisionOffset * Rates.DecisionSeconds;
        _routeRandom = new SimulationRandom((int)(decisionOffset * int.MaxValue));
        _machine = new(this, WaitingState.Instance);
    }

    internal int WildlifeId { get; set; }

    internal void BindNavigation() => _terrain?.BindExclusion(_navigation, NearVillage);

    internal EntityProfile Profile { get; }
    private EntityRates Rates => Profile.Rates;
    public AnimalSpecies Species => Profile.Species;
    public string DisplayName => Profile.Name;
    public AnimalLife Life { get; }
    internal GroundAnimalNavigation Navigation => _navigation;
    // Each newborn gets its own village filter, never a chain of its parents' filters.
    internal GroundAnimalNavigation SpawnNavigation => _terrain ?? _navigation;
    internal LivestockPasture? Pasture { get; private set; }
    public Vector2 Position => _motion.Position;
    public Vector2I Tile => _motion.Tile;
    internal Vector2I StepTarget => _motion.Target;
    internal Vector2I? RouteDestination => Current is RouteState route ? route.Choice.Target : null;
    internal Vector2I? ForageDestination => Current is GrazeState graze ? graze.Choice.Target : null;
    public bool IsAtTile => _motion.IsAtTile;
    public GroundAnimalAction Action => Current?.Choice.Action ?? GroundAnimalAction.Idle;
    internal bool IsFeeding => Current is GrazeState { IsFeeding: true };
    internal PredatorHuntStage? HuntStage => Action == GroundAnimalAction.Hunt ? _hunt?.Stage : null;
    internal PredatorHunt.Target? PackTarget => Action == GroundAnimalAction.Hunt ? _hunt?.ActiveTarget : null;
    internal bool PursuingHuman => _hunt?.PursuingHuman == true;
    internal float? HuntTargetX => _hunt?.PreyX;
    public double Hunger { get; private set; }
    public double Fatigue { get; private set; }
    public double Danger { get; private set; }

    public bool CanBreed => Action != GroundAnimalAction.Produce && Life.CanBreed(Hunger, Fatigue, Danger);
    public bool TryBeginBreedingAttempt(bool isFemale) =>
        isFemale && IsAtTile && CanBreed && Life.TryBeginBreedingAttempt();

    // Consume only after a successful forage claim; relief is also used for managed livestock feeding.
    public void Feed(double relief) => Hunger = Math.Max(0, Hunger - relief);

    internal void RepelFrom(Vector2 defender)
    {
        _defender = defender;
        _repelledFor = 5;
    }

    internal void SetPasture(LivestockPasture pasture, Vector2I tile)
    {
        Finish();
        Pasture = pasture;
        _navigation = pasture.Navigation;
        _motion.Relocate(tile);
        _recentRoamTiles.Clear();
        _roamPause = _foodRetry = _outsideSeconds = _decisionRemaining = 0;
    }

    // Continuous positions are in tile units, with integer positions at tile centers.
    // Threats are positions of predators that can hunt this animal. The caller owns the forage.
    public void Tick(double delta, IReadOnlyList<Vector2> threats, Func<Vector2I, bool> hasForage,
        Func<Vector2I, bool> tryConsumeForage, Vector2I? herdTarget = null) =>
        TickWithWildlife(delta, threats, hasForage, tryConsumeForage, [], herdTarget);

    internal void TickWithWildlife(double delta, IReadOnlyList<Vector2> threats, Func<Vector2I, bool> hasForage,
        Func<Vector2I, bool> tryConsumeForage, IReadOnlyList<GroundAnimalBehavior> animals, Vector2I? herdTarget = null,
        Func<AnimalSpecies, bool>? canHunt = null, Func<Vector2I, int>? foragePenalty = null, HumanEnvironment? humans = null)
    {
        if (Life.DeathCause != null)
            return;
        _canHunt = canHunt;
        _humans = humans;
        if (_herdTarget != herdTarget)
        {
            _herdTarget = herdTarget;
            _decisionRemaining = 0;
        }

        double hungerBefore = Hunger;
        float nearestThreatSquared = ThreatDistanceSquared(Position, threats);
        UpdateNeeds(delta, nearestThreatSquared);
        bool productive = IsProducer && !HasProduce && Life.IsMature
            && Hunger < 0.65 && Fatigue < 0.7 && Danger == 0;
        if (productive) _productiveTime += delta;
        if (IsAtTile)
        {
            if (Action == GroundAnimalAction.Produce && !productive) Finish();
            if (productive && _productiveTime >= (Species == AnimalSpecies.Cow ? 55 : 40)
                && Action is GroundAnimalAction.Idle or GroundAnimalAction.Roam)
                Start(new(GroundAnimalAction.Produce, Tile, 1, []));
            // Finish a safe tile step before changing course, even for an emergency.
            if (Current is RoamState { Guided: true } guided && guided.Choice.Target != _herdTarget)
                Finish();
            if (_navigation.IsInHabitat(Tile))
                _outsideSeconds = 0;
            if (Current is GrazeState graze && !hasForage(graze.Choice.Target))
                Finish();
            if (_terrain != null && NearVillage(Tile))
                LeaveVillage(_terrain);
            else
            {
                if (Danger >= EmergencyDanger && Action != GroundAnimalAction.Flee && Escape(threats, nearestThreatSquared) is { } escape)
                    Start(new(GroundAnimalAction.Flee, escape, Danger, [escape]));
                if (_decisionRemaining <= 0)
                    Decide(threats, nearestThreatSquared, hasForage, animals, foragePenalty, humans);
            }
        }

        _consumeForage = tryConsumeForage;
        _machine.Tick(delta);
        Life.Advance(delta, hungerBefore, Hunger);
    }

    internal bool CanHunt(AnimalSpecies species) => _canHunt?.Invoke(species) != false;

    internal bool NearVillage(Vector2I tile) => _humans?.NearVillage(tile, coreOnly: Species == AnimalSpecies.Wolf) == true;

    private void LeaveVillage(GroundAnimalNavigation terrain)
    {
        // A new settlement can surround an animal mid-route. Only the trip
        // out uses the underlying terrain, including its corner restrictions.
        if (Current is FleeState flee && !NearVillage(flee.Choice.Target)) return;
        if (Current is null or IdleState && _returnRetry > 0) return;
        var exit = terrain.FindRoute(Tile, tile => !NearVillage(tile), 48);
        if (exit is { Count: > 0 })
            Start(new(GroundAnimalAction.Flee, exit[^1], 1, exit));
        else
        {
            // A small island can be entirely inside the buffer.
            _returnRetry = StallPause;
            Start(new(GroundAnimalAction.Idle, Tile, 1, []));
        }
    }

    private void UpdateNeeds(double delta, float nearestThreatSquared)
    {
        Hunger = Math.Min(1, Hunger + Rates.HungerPerSecond * delta);
        double fatigueRate = Current?.FatigueRate(this) ?? Rates.IdleFatiguePerSecond;
        Fatigue = Math.Clamp(Fatigue + fatigueRate * delta, 0, 1);
        Danger = nearestThreatSquared < ThreatRadius * ThreatRadius
            ? 1 - Math.Sqrt(nearestThreatSquared) / ThreatRadius
            : 0;
        _roamPause = Math.Max(0, _roamPause - delta);
        _foodRetry = Math.Max(0, _foodRetry - delta);
        _returnRetry = Math.Max(0, _returnRetry - delta);
        _outsideSeconds += delta;
        _decisionRemaining -= delta;
        _repelledFor = Math.Max(0, _repelledFor - delta);
        _hunt?.AdvanceRetry(delta);
    }

    private void RememberRoamTile()
    {
        _recentRoamTiles.Remove(Tile);
        _recentRoamTiles.Add(Tile);
        if (_recentRoamTiles.Count > 24)
            _recentRoamTiles.RemoveAt(0);
    }
}
