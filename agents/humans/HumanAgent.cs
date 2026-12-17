using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.AI.Utility;
using Kinfield.Entities;
using T = Kinfield.People.HumanTrait;

namespace Kinfield.People;

internal enum HumanActionKind
{
    Idle, Roam, Rest, Flee, Gather, Eat, GatherWood, OfferFood, ReceiveFood, Hunt,
    GatherStone, CraftAxe, Chop, StockpileDeposit, StockpileWithdraw, BuildStructure, ShelterRest, FollowGuardian,
    Till, Plant, Harvest, HomeDeposit, HomeWithdraw, BuildPasture, TameLivestock, FeedLivestock, HarvestLivestock, Water, Weed, Fight,
    CollectEggs, MilkCow, FetchProvisions, StockPantry, TreatWounds, ReceiveCare, PlantTree, CraftGear, Mine, DeliverOre, Forge, CollectGear, Assist, Regroup, Accompany, ProvisionTrip, Salvage, ReturnHome,
}

// Only these fields belong to a historical profile in a world snapshot.
[AttributeUsage(AttributeTargets.Field)]
internal sealed class HistoricalAttribute(int since = 19) : Attribute
{
    internal int Since { get; } = since;
}

internal sealed partial class HumanAgent
{
    private const double Urgent = 0.80;
    private const double GatherAt = 0.40;
    private const double RestAt = 0.55;
    private const double HomeRestAt = 0.46;
    private const double HomeRested = 0.09;
    private HumanEnvironment _world;
    private Random _random;
    private List<Vector2I> _recentSectors = [];
    private Vector2 _roamHeading;
    private Vector2I? _lastObserved;
    private List<HumanSighting> _threats = [];
    private List<Vector2> _avoidance = [];
    private (HumanResource Kind, Vector2I Tile, double Until)? _resume;
    private double _huntRetryAt;
    private double _fightRetryAt;
    private HumanVillage _village;
    private HumanAgent _incomingFood;
    private ActionState _active;

    internal HumanAgent(HumanEnvironment world, Vector2I start, int seed,
        double age = HumanLife.AdultAge, bool female = false, IReadOnlyList<HumanAgent> parents = null,
        EntryOrigin origin = EntryOrigin.Founder, HumanAttributes? attributes = null,
        int? characteristicSeed = null)
    {
        _world = world;
        BirthTime = world.Time - age;
        _random = new SimulationRandom(seed);
        // Founders use the decision seed for their profile. Newborn and placement profiles have separate streams.
        int profileSeed = characteristicSeed ?? seed;
        Attributes = attributes ?? HumanAttributes.Generate(profileSeed);
        Traits = HumanTraits.Express(Attributes);

        Inventory = new();
        Needs = new(MaximumHealth);
        Memory = new(RecallDuration);
        Life = new(age);
        ApplyTraitLimits();
        // Keep the seeded hunger and movement sequence stable.
        _random.NextDouble(); // formerly curiosity
        Needs.Hunger += 0.08 * _random.NextDouble() - 0.04;
        _random.NextDouble(); // formerly endurance
        Motion = new(start, world.Walkable, (tile, target) => world.Move(this, tile, target), seed, world.Routes);
        Female = female;
        Parents = parents ?? Array.Empty<HumanAgent>();
        Name = world.Names.Assign(profileSeed, female, Parents);
        Origin = Parents.Count > 0 ? EntryOrigin.Birth : origin;
        Generation = Parents.Count == 0 ? 0 : 1 + Parents.Max(p => p.Generation);
        Id = world.Register(this);
        if (origin == EntryOrigin.Placement)
            Village = world.VillageForPlacement(this);
        // Families provide both parents. Fixtures may construct unrelated children.
        long mother = 0, father = 0;
        foreach (var parent in Parents)
        {
            if (parent.Female)
                mother = parent.PopulationId;
            else
                father = parent.PopulationId;
        }
        PopulationId = world.Ledger?.Enter(HumanEntityProfile.Name, Origin,
            world.Time, start, age, female, mother, father) ?? 0;
    }

    [field: Historical]
    internal HumanAttributes Attributes { get; }
    [field: Historical]
    internal HumanLife Life { get; }
    internal HumanMotion Motion { get; private set; }
    [field: Historical]
    internal HumanTrait Traits { get; private set; }
    private int MaximumHealth => Attributes.MaxHealth + 12 * Traits.Bias(T.Robust, T.Fragile);
    private double RecallDuration => Attributes.RecallSeconds *
        (Traits.Has(T.Retentive) ? 1.4 : Traits.Has(T.Forgetful) ? 0.7 : 1);

    private void ApplyTraitLimits()
    {
        double years = Attributes.BaseLifespanYears + 5 * Traits.Bias(T.LongLived, T.ShortLived);
        MaximumAge = years * HumanLife.SecondsPerYear;
        Life.ElderThreshold = MaximumAge * 2 / 3;
        Inventory?.SetBuild(Traits.Bias(T.Brawny, T.Delicate));
    }

    internal void RestoreTraitLimits(bool legacy)
    {
        if (legacy) Traits = HumanTraits.Express(Attributes);
        ApplyTraitLimits();
        if (Death != HumanDeath.None) return;
        if (legacy)
        {
            Needs.HP.Resize(MaximumHealth);
            Memory.SetRecall(RecallDuration);
        }
        // The new elder threshold can move a legacy resident into or out
        // of the workforce without a birthday on the next tick.
        if (Village != null && Life.Stage == HumanStage.Adult && Job == null)
            Village.Jobs.Join(this);
        else if (Village != null && Life.Stage != HumanStage.Adult && Job != null)
            Village.Jobs.Leave(this);
    }

    private double Effective(Gene gene) => Attributes.Effective(gene, Life.Stage);
    private Pressure LocalPressure => _world.PressureAt(Motion.Tile);
    internal double ThermalRate
    {
        get
        {
            if (IsIndoors || LocalPressure == Pressure.None) return 0;
            double rate = _world.ClimateAt(Motion.Tile).ThermalRate;
            if (rate == 0) return 0;
            if (rate < 0) return Traits.Has(T.ColdAdapted) ? rate * 0.65 : rate;
            return Traits.Has(T.HeatAdapted) ? rate * 0.8 : rate;
        }
    }
    private bool InForest => LocalPressure == Pressure.Forest;
    internal int WoodYield(Vector2I site) => _world.PressureAt(site) == Pressure.Beach
        ? HumanInventory.ChopYield - 1 : HumanInventory.ChopYield;
    internal double Stamina => Attributes.Stamina(Life.Stage) / (1 - 0.15 * Traits.Bias(T.Energetic, T.Lethargic));
    internal double TravelStamina
    {
        get
        {
            double cost = 1;
            if ((_world.Pressures & Pressure.Mountain) != 0 && _world.MountainTrail(Motion.Tile))
                cost *= 1.35 - (Effective(Gene.Strength) + Effective(Gene.Agility) + Effective(Gene.Endurance)) / 1200;
            return Stamina / cost;
        }
    }

    private double EatAt => 0.45 + 0.09 * Traits.Bias(T.LightEater, T.Gluttonous);
    internal double HungerFactor
    {
        get
        {
            double rate = 1 + 0.08 * Traits.Bias(T.Brawny, T.Delicate);
            if (Traits.Has(T.Energetic)) rate *= 1.06;
            if (Traits.Has(T.Lethargic) && Action is HumanActionKind.Rest or HumanActionKind.ShelterRest)
                rate *= 0.85;
            if (IsIndoors) return rate;
            int climate = Traits.Bias(T.ColdAdapted, T.HeatAdapted);
            var pressure = LocalPressure;
            if (pressure != Pressure.None)
                rate *= 1 + _world.ClimateAt(Motion.Tile).Exposure;
            return pressure switch
            {
                Pressure.Tundra => rate * (1.25 - (Effective(Gene.Vitality) + Effective(Gene.Endurance)) / 1000)
                    * (1 - 0.15 * climate),
                Pressure.Savanna => rate * (1 + 0.15 * climate),
                _ => rate,
            };
        }
    }

    internal int ResourceRange => Attributes.ResourceRange(Life.Stage)
        + 3 * Traits.Bias(T.Observant, T.Oblivious) - (InForest ? 4 : 0);
    internal double MaximumAge { get; private set; }
    internal float Pace => Attributes.PaceFactor(Life.Stage) * (1 + 0.12f * Traits.Bias(T.Nimble, T.Clumsy));
    [field: Historical]
    internal double NetValue { get; private set; }
    internal HumanNeeds Needs { get; private set; }

    internal HumanInventory Inventory { get; private set; }
    internal HumanMemory Memory { get; private set; }
    [field: Historical]
    internal int Id { get; }
    [field: Historical]
    internal long PopulationId { get; }
    [field: Historical]
    internal HumanName Name { get; }
    [field: Historical]
    internal bool Female { get; }
    [field: Historical]
    internal IReadOnlyList<HumanAgent> Parents { get; }
    [field: Historical]
    internal EntryOrigin Origin { get; }
    [field: Historical]
    internal int Generation { get; }

    [field: Historical]
    internal HumanGenetics.Inheritance Inheritance { get; init; }
    internal double LastBirth { get; set; } = double.NegativeInfinity;
    internal HumanAgent Partner { get; private set; }

    internal bool CanPairWith(HumanAgent other) =>
        Death == HumanDeath.None && other.Death == HumanDeath.None &&
        ((Partner == null && other.Partner == null) || (Partner == other && other.Partner == this));

    internal void PairWith(HumanAgent other)
    {
        if (other == this || !CanPairWith(other))
            throw new System.InvalidOperationException("Invalid or already committed partners.");
        Partner = other;
        other.Partner = this;
    }
    internal HumanWork? Job { get; set; }
    internal HumanVillage Village
    {
        get => _village;
        set
        {
            if (_village == value)
                return;
            _village?.Jobs.Leave(this);
            if (Death == HumanDeath.None)
            {
                _village?.RemoveResident(this);
                value?.AddResident(this);
            }
            _village = value;
            if (value == null && Memory != null) Memory.Away = false;
            if (Life.Stage == HumanStage.Adult && Death == HumanDeath.None)
                _village?.Jobs.Join(this);
            Home = null;
            FamilyHome = null;
        }
    }
    internal HumanVillage.Shelter Home { get; set; }
    internal HumanAgent Guardian { get; set; }
    internal Vector2I? FamilyHome { get; set; }
    [field: Historical]
    internal HumanDeath Death { get; private set; }
    [field: Historical(20)]
    internal double? BirthTime { get; private set; }
    [field: Historical(20)]
    internal double? DeathTime { get; private set; }
    [field: Historical(20)]
    internal Vector2 DeathPosition { get; private set; }
    internal bool CanBeHunted => Death == HumanDeath.None && !IsIndoors;
    internal bool HasThreat => _threats is { Count: > 0 };
    internal HumanActionKind? Action => _incomingFood != null ? HumanActionKind.ReceiveFood
        : _medic != null ? HumanActionKind.ReceiveCare : _active?.Plan.Kind;
    internal Vector2I? Destination => _active?.Target;

    internal double Resistance => Math.Clamp(0.15 + 0.006 * Attributes.Effective(Gene.Vitality, Life.Stage)
        - (Needs.Starving ? 0.25 : 0) - (Needs.Exhausted ? 0.15 : 0), 0, 1);

    internal void CheckExposure(Random random)
    {
        double risk = 1 - Resistance;
        if (Needs.HP.RecoveryDelay > 0 && random.NextDouble() < 0.08 * risk)
            Needs.Illness.InfectWound();
        if (Needs.Illness.Contagious)
        {
            _world.FindNearby(Motion.Position, 2, _neighbors);
            foreach (var other in _neighbors)
                if (other != this && !other.IsIndoors && other.Death == HumanDeath.None
                    && random.NextDouble() < 0.24 * (1 - other.Resistance))
                    other.Needs.Illness.Expose(Needs.Illness.Active);
        }
        else if (Needs.Illness.Active == Disease.None && random.NextDouble() < 0.008 * risk)
            Needs.Illness.Expose(random.NextDouble() < 0.7 ? Disease.Cold : Disease.Fever);
    }

    internal void Advance(double delta)
    {
        if (Death != HumanDeath.None || delta <= 0)
            return;
        Memory.Now += delta;
        var stage = Life.Stage;
        Life.Advance(delta);
        if (Needs.Illness.AdvanceCancer(delta))
        {
            Die(HumanDeath.Cancer);
            return;
        }
        if (Life.Age >= MaximumAge)
        {
            Die(HumanDeath.OldAge);
            return;
        }
        if (stage != Life.Stage)
        {
            Finish(HumanActionStatus.Cancelled);
            if (Life.Stage == HumanStage.Adult)
                Village?.Jobs.Join(this);
            else
            {
                Memory.Away = false;
                Village?.Jobs.Leave(this);
            }
        }

        bool seekingRelief = Needs.SeekRelief;
        var thermalDeath = Needs.AdvanceTemperature(delta, ThermalRate, IsIndoors);
        if (thermalDeath != HumanDeath.None)
        {
            Die(thermalDeath);
            return;
        }
        if (!IsIndoors)
            Observe();
        if (!seekingRelief && Needs.SeekRelief && !HasThreat && Needs.Hunger < Urgent
            && _active is { Plan.Kind: not (HumanActionKind.ShelterRest or HumanActionKind.Eat
                or HumanActionKind.Flee or HumanActionKind.Fight or HumanActionKind.Assist) })
            Finish(HumanActionStatus.Cancelled);

        ChooseAndAct(delta);

        double distance = RestOnJourney(delta) ? 0 : Motion.Advance(delta * Needs.Mobility);
        if (_active != null)
            _active.Distance += distance;
        Needs.Advance(delta, distance, distance > 0 ? TravelStamina : 1, Life.Stage, _world.Food,
            HungerFactor, NaturalHealingRate);
        if (Needs.Health == 0)
            Die(HumanDeath.Deprivation);
        else
        {
            bool infection = Needs.Illness.WoundInfection > 0;
            double damage = Needs.Illness.Advance(delta, !Motion.IsMoving &&
                Action is HumanActionKind.Rest or HumanActionKind.ShelterRest or HumanActionKind.ReceiveCare);
            if (damage > 0) Needs.HP.Damage(damage, combat: false);
            if (Needs.Health == 0)
                Die(infection ? HumanDeath.Infection : HumanDeath.Disease);
        }
        if (Death == HumanDeath.None && !IsIndoors)
            ScanSocial();
    }

    internal double NaturalHealingRate
    {
        get
        {
            if (HasThreat || Action is HumanActionKind.Fight or HumanActionKind.Flee or HumanActionKind.Assist
                or HumanActionKind.Hunt || Needs.Hunger >= GatherAt) return 0;
            double rate = Attributes.HealingRate(Life.Stage) * Needs.Illness.Capacity
                * (1 + 0.35 * Traits.Bias(T.FastHealer, T.SlowHealer));
            if (IsIndoors && Action == HumanActionKind.ShelterRest) return rate * 3;
            if (Action == HumanActionKind.Rest) return rate * 2;
            return Motion.IsMoving ? rate * 0.5 : rate;
        }
    }

    internal bool TryTakePredatorHit(int damage)
    {
        if (!CanBeHunted)
            return false;
        RememberAttack(wounded: true);
        Needs.HP.Damage(damage * (1 - 0.10 * Traits.Bias(T.Robust, T.Fragile)));
        if (Needs.Health == 0)
            Die(HumanDeath.Predation);
        return true;
    }

    private void Die(HumanDeath cause)
    {
        Needs.HP.Damage(Needs.HP.Current);
        Death = cause;
        DeathTime = _world.Time;
        if (Partner != null)
        {
            Partner.Partner = null;
            Partner = null;
        }
        ReturnEquipment();
        Village?.RemoveResident(this);
        _world.RecordDeath();
        Village?.Jobs.Leave(this);
        GuestVisit = null;
        _world.Ledger?.Die(PopulationId, HumanEntityProfile.Name, cause.ToString(), _world.Time, Motion.Tile, Life.Age, Female);
        if (!IsIndoors)
            _world.RemoveFromSpace(this);
        Finish(HumanActionStatus.Cancelled);
        ReleaseSimulationState();
    }

    partial void CaptureFinalObservations();

    // Keep the same object so family links and outstanding references stay valid.
    // A predator may still be feeding at the final position.
    private void ReleaseSimulationState()
    {
        CaptureFinalObservations();
        DeathPosition = Motion.Position;
        _world = null;
        _random = null;
        _recentSectors = null;
        _threats = null;
        _avoidance = null;
        _neighbors = null;
        _relationships = null;
        _incomingFood = _medic = Guardian = null;
        _village = null;
        Home = null;
        FamilyHome = null;
        Job = null;
        Motion = null;
        Memory = null;
        Inventory = null;
        Needs = null;
    }

    internal void UpgradeLegacyProfile(double now)
    {
        if (Death == HumanDeath.None)
            BirthTime = now - Life.Age;
        else
            ReleaseSimulationState(); // v19 did not record when death occurred.
    }

    private void Observe()
    {
        var sector = HumanMotion.Cell(Motion.Position / 5);
        if (_recentSectors.Count == 0 || _recentSectors[^1] != sector)
        {
            _recentSectors.Remove(sector);
            _recentSectors.Add(sector);
            if (_recentSectors.Count > 18)
                _recentSectors.RemoveAt(0);
        }
        if (Motion.AtAnchor && _lastObserved != Motion.Tile)
        {
            _lastObserved = Motion.Tile;
            ObserveResource(HumanResource.Food, Motion.Tile);
            if (_world.CanGatherMaterials(this))
            {
                ObserveResource(HumanResource.Wood, Motion.Tile);
                ObserveResource(HumanResource.Stone, Motion.Tile);
            }
        }
        _world.FindThreats(Motion.Position, _threats);
        // Adults give passing wildlife space without abandoning work at the edge of sight.
        if (Life.Stage == HumanStage.Adult && _threats.Count > 0)
        {
            double caution = 3 - Attributes.Courage / 100.0 + (Effective(Gene.Perception) - 50) / 200.0
                + 0.65 * Traits.Bias(T.Fearful, T.Fearless) + 0.35 * Traits.Bias(T.Anxious, T.Calm);
            for (int i = _threats.Count - 1; i >= 0; i--)
                if (!_threats[i].PursuingHuman
                    && Motion.Position.DistanceSquaredTo(_threats[i].Position) > caution * caution)
                    _threats.RemoveAt(i);
        }
        foreach (var threat in _threats)
        {
            Memory.ObserveThreat(threat.Id, threat.Position);
            if (threat.PursuingHuman || Motion.Position.DistanceSquaredTo(threat.Position) <= 2.5f * 2.5f)
                SoundAlarm(threat);
        }
        if (HasThreat || Memory.Alerted || Motion.HasAvoidance)
        {
            Memory.UpdateActiveThreats(_avoidance);
            Motion.Avoid(_avoidance);
        }
    }

    private void ChooseAndAct(double delta)
    {
        if (_medic != null)
        {
            if (CanReceiveCare(_medic)) return;
            _medic = null;
        }
        if (_incomingFood != null)
        {
            if (CanReceiveFood && _incomingFood.Death == HumanDeath.None)
                return;
            _incomingFood = null;
        }

        if (_active?.Plan.Kind == HumanActionKind.Assist)
        {
            if (Motion.AtAnchor && FightTarget() is { } enemy)
                Finish(enemy.Id == _active.Plan.Opponent ? HumanActionStatus.Success : HumanActionStatus.Cancelled);
            else if (!CanAssist || Memory.Alarm.Id != _active.Plan.Opponent)
                Finish(HumanActionStatus.Cancelled);
        }
        else if (HasThreat && _active?.Plan.Kind != HumanActionKind.Fight
            && (_active?.Plan.Kind != HumanActionKind.Flee || (Motion.AtAnchor && (FightTarget() != null || CanAssist))))
        {
            if (!Motion.AtAnchor)
            {
                Motion.Cancel();
                return;
            }
            if (_active is { Plan.Kind: not HumanActionKind.Idle })
                Finish(HumanActionStatus.Cancelled);
            else if (_active is { Elapsed: >= 0.4 })
                Finish(HumanActionStatus.Success);
        }
        else if (_active is { } active && ShouldInterrupt(active))
            Finish(HumanActionStatus.Cancelled);

        if (_active == null && !Motion.IsMoving)
            ChooseAction();
        if (_active != null && TickAction(_active, delta) is { } status)
            Finish(status);
    }

    private void ChooseAction()
    {
        var search = _world.RentDecisionSearch(Motion, !HasThreat && !CanAssist);
        try
        {
            var idle = new Plan(HumanActionKind.Idle, Motion.Tile, 0.06, HasThreat ? 0.4 : 0.9);
            List<Plan> options = [idle];
            if (HasThreat)
                AddEscape(options, search);
            else if (!TryAssist(options, search))
            {
                if (CanAssist)
                {
                    // No reachable intercept. Keep the danger memory but stop retrying this report.
                    Memory.AlarmUntil = Memory.Now;
                    Motion.Search(avoidDanger: true, reuse: search);
                }
                AddNormalOptions(options, search);
            }
            var selected = UtilitySelector.SelectBest(options, option => Math.Clamp(option.Score, 0, 1), idle, Compare);
            if (selected.Kind is not (HumanActionKind.Idle or HumanActionKind.Rest or HumanActionKind.Flee or HumanActionKind.Fight))
                _resume = null;

            Start(selected, search);
        }
        finally
        {
            _world.ReturnDecisionSearch(search);
        }
    }

    private bool ShouldInterrupt(ActionState action)
    {
        var plan = action.Plan;
        if (plan.Kind == HumanActionKind.Roam && Needs.SeekRelief && Needs.Hunger < Urgent
            && _world.ClimateAt(plan.Target).ThermalRate == 0 && !Memory.Alerted)
            return false;
        if (plan.Kind == HumanActionKind.Accompany && (Needs.Fatigue >= Urgent || Needs.Hunger >= 0.65))
            return true;
        if (Memory.Alerted && !IsIndoors && plan.Kind is not (HumanActionKind.Fight or HumanActionKind.Flee
            or HumanActionKind.Eat or HumanActionKind.TreatWounds or HumanActionKind.Assist)
            && (CanAssist || (IsFieldWork(plan.Kind) && !Motion.IsSafe(plan.Target))))
            return true;
        if (plan.Kind == HumanActionKind.TreatWounds && !plan.Recipient.CanReceiveCare(this))
            return true;
        if (plan.Visit is { } contact && (!FreeToVisit || contact.Death != HumanDeath.None
            || contact.HasThreat || contact.Life.Stage != HumanStage.Adult))
            return true;
        if (plan.Expedition)
            return plan.Group != Village || Life.Stage != HumanStage.Adult || Needs.HP.SeriouslyInjured
                || (Needs.Hunger >= Urgent && Inventory.Food == 0);
        if (plan.Work != null && (plan.Group != Village || !Village.Specialization
            || Life.Stage != HumanStage.Adult || Math.Max(Needs.Hunger, Needs.Fatigue) >= Urgent
            || (Village.WorkRadius < 14 && Village.DistanceToStorage(this) > Village.WorkRadius)))
            return true;
        if (plan.Group != null && plan.Group != Village)
            return true;
        if (plan.Home != null && plan.Home != Home)
            return true;
        if (plan.Kind is HumanActionKind.StockpileDeposit or HumanActionKind.StockpileWithdraw
            && !plan.Group.IsStorage(plan.Target))
            return true;
        return plan.Kind switch
        {
            HumanActionKind.CraftGear or HumanActionKind.Mine or HumanActionKind.DeliverOre
                or HumanActionKind.Forge or HumanActionKind.CollectGear or HumanActionKind.CraftAxe or HumanActionKind.GatherWood or HumanActionKind.GatherStone or HumanActionKind.Chop
                or HumanActionKind.StockpileDeposit or HumanActionKind.HomeDeposit =>
                Math.Max(Needs.Hunger, Needs.Fatigue) >= Urgent,
            HumanActionKind.BuildStructure or HumanActionKind.Till or HumanActionKind.Plant or HumanActionKind.PlantTree
                or HumanActionKind.Water or HumanActionKind.Weed or HumanActionKind.BuildPasture =>
                Math.Max(Needs.Hunger, Needs.Fatigue) >= Urgent,
            HumanActionKind.Harvest or HumanActionKind.HarvestLivestock or HumanActionKind.CollectEggs
                or HumanActionKind.MilkCow => Needs.Fatigue >= Urgent,
            HumanActionKind.ShelterRest => Needs.Hunger >= Urgent,
            HumanActionKind.Roam or HumanActionKind.FollowGuardian => Needs.Fatigue >= RestAt
                || (Needs.Hunger >= EatAt && (Inventory.Food > 0
                    || (Motion.AtAnchor && EmergencyStockpileAvailable())))
                || (Needs.Hunger >= Urgent && (Inventory.Food > 0
                    || (Needs.Hunger >= 0.90 && EmergencyStockpileAvailable()))),
            HumanActionKind.OfferFood => !CanPause || Needs.Hunger >= 0.45,
            _ => false,
        };
    }

    private bool EmergencyStockpileAvailable() => Village is { } group
        && ((Home is { } home && home.Stored.Food > 0 && CanCollectFood(group, home.Access))
            || (CanCollectFood(group, group.NearestStorage(this))
                && group.Transfers(this, Members(group), HasHungryDependent()).Any(option => option.Transfer == HumanTransfer.WithdrawFood)));

    private bool CanCollectFood(HumanVillage group, Vector2I tile) =>
        SafeDestination(tile);

    private static int Compare(Plan left, Plan right)
    {
        // Gathering and delivering can both hit the utility ceiling. Finish
        // a priority delivery before starting another trip in that case.
        if (left.PriorityDelivery != right.PriorityDelivery)
            return left.PriorityDelivery ? -1 : 1;
        int kind = left.Kind.CompareTo(right.Kind);
        if (kind != 0)
            return kind;
        int row = left.Target.Y.CompareTo(right.Target.Y);
        return row != 0 ? row : left.Target.X.CompareTo(right.Target.X);
    }

    private sealed record Plan(HumanActionKind Kind, Vector2I Target, double Score, double Duration = 0)
    {
        // Each decision owns its plans. Adjust scores in place without cloning candidates.
        public double Score { get; set; } = Score;
        [field: Historical(26)] internal bool Expedition { get; init; }
        [field: Historical(26)] internal HumanVillage Cache { get; init; }
        internal Vector2I? Site { get; init; }
        internal HumanVillage Group { get; init; }
        internal Kinfield.Simulation.LivestockPasture Pasture { get; init; }
        internal HumanVillage.Shelter Home { get; init; }
        internal HumanVillage.Shelter Pantry { get; init; }
        internal HumanVillage.Construction Construction { get; init; }
        internal HumanTransfer? Transfer { get; init; }
        internal bool PriorityDelivery { get; init; }
        internal HumanWork? Work { get; init; }
        internal int Prey { get; init; }
        internal int Opponent { get; init; }
        internal HumanAgent Recipient { get; init; }
        internal HumanAgent Visit { get; init; }
    }
}
