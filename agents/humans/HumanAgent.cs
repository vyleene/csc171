using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Kinfield.AI.Utility;
using Kinfield.Entities;

namespace Kinfield.People;

internal enum HumanActionKind
{
    Idle, Roam, Rest, Flee, Gather, Eat, GatherWood, OfferFood, ReceiveFood, Hunt,
    GatherStone, CraftAxe, Chop, StockpileDeposit, StockpileWithdraw, BuildStructure, ShelterRest, FollowGuardian,
    Till, Plant, Harvest, HomeDeposit, HomeWithdraw, BuildPasture, TameLivestock, FeedLivestock, HarvestLivestock, Water, Weed, Fight,
    CollectEggs, MilkCow, FetchProvisions, StockPantry, TreatWounds, ReceiveCare, PlantTree,
}

internal sealed partial class HumanAgent
{
    private const double Urgent = 0.80;
    private const double GatherAt = 0.40;
    private const double RestAt = 0.55;
    private const double HomeRestAt = 0.46;
    private const double HomeRested = 0.09;
    private readonly HumanEnvironment _world;
    private readonly Random _random;
    private readonly List<Vector2I> _recentSectors = [];
    private Vector2 _roamHeading;
    private Vector2I? _lastObserved;
    private readonly List<HumanSighting> _threats = [];
    private readonly List<Vector2> _avoidance = [];
    private (HumanResource Kind, Vector2I Tile, double Until)? _resume;
    private double _huntRetryAt;
    private double _fightRetryAt;
    private HumanVillage _village;
    private HumanAgent _incomingFood;
    private ActionState _active;

    internal HumanAgent(HumanEnvironment world, Vector2I start, int seed,
        double age = HumanLife.AdultAge, bool female = false, IReadOnlyList<HumanAgent> parents = null,
        EntryOrigin origin = EntryOrigin.Founder, HumanAttributes? attributes = null, HumanTrait? traits = null,
        int? characteristicSeed = null)
    {
        _world = world;
        _random = new(seed);
        // Founders keep their original rolls. Newborn and placement profiles have separate streams.
        int profileSeed = characteristicSeed ?? seed;
        ProfileSeed = profileSeed;
        Attributes = attributes ?? HumanAttributes.Generate(profileSeed);
        Traits = traits ?? HumanTraits.Generate(profileSeed, Attributes);
        // New rolls and inheritance loci come last, so the low bits replay exactly.
        if (world.LegacyTraits) Traits &= HumanTraits.LegacyMask;
        Inventory = Traits.Has(HumanTrait.PackRat)
            ? new(HumanInventory.BaseFood + 4, HumanInventory.BaseWood + 4, HumanInventory.BaseStone + 2)
            : new();
        if (Traits.Has(HumanTrait.Lucky))
            _luck = new Random(seed ^ 0x4C55434B);
        int maximum = 100 + (Traits.Has(HumanTrait.BigGuy) ? 20 : Traits.Has(HumanTrait.Tiny) ? -15 : 0)
            - (Traits.Has(HumanTrait.Frail) ? 25 : 0);
        Needs = new(Attributes.HealingRate * (Traits.Has(HumanTrait.Regenerative) ? 2 : 1), maximum,
            Traits.Has(HumanTrait.Glutton) ? 1.35 : Traits.Has(HumanTrait.SmallAppetite) ? 0.75 : 1);
        Skills = new(Traits);
        Stamina = Attributes.Stamina / (Traits.Has(HumanTrait.Tireless) ? 0.6 : 1);
        _walkingStamina = Stamina;
        if (!world.LegacyTraits)
        {
            if (Traits.Has(HumanTrait.Tiny)) _walkingStamina /= 0.9;
            if (Traits.Has(HumanTrait.Sluggish)) _walkingStamina /= 0.85;
        }
        MaximumAge = HumanLife.MaximumAge * (Traits.Has(HumanTrait.LongLived) ? 1.3 : 1);
        Memory = new(Attributes.RecallSeconds);
        // Preserve the original hunger and movement stream across the trait migration.
        _random.NextDouble(); // formerly curiosity
        Needs.Hunger += 0.08 * _random.NextDouble() - 0.04;
        _random.NextDouble(); // formerly endurance
        Life = new(age);
        Motion = new(start, world.Walkable, (tile, target) => world.Move(this, tile, target), routeSeed: world.Study == null ? seed : StudyStreams.RouteSeed(seed));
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

    internal int ProfileSeed { get; }
    internal HumanAttributes Attributes { get; }
    internal HumanLife Life { get; }
    internal HumanMotion Motion { get; }
    private readonly Random _luck;
    internal HumanTrait Traits { get; }
    internal double Stamina { get; }
    private readonly double _walkingStamina;
    internal double TravelStamina => Traits.Has(HumanTrait.PackRat) && Inventory.ExtraLoad ? _walkingStamina / 1.2 : _walkingStamina;
    internal bool SecondChanceSpent { get; private set; }
    internal double MaximumAge { get; }
    internal float Pace => Life.Pace * (Traits.Has(HumanTrait.LightningFast) ? 1.4f : Traits.Has(HumanTrait.Sluggish) ? 0.75f : 1);
    internal float BodyScale => Traits.Has(HumanTrait.BigGuy) ? 1.25f : Traits.Has(HumanTrait.Tiny) ? 0.8f : 1;
    internal HumanSkills Skills { get; }
    internal HumanNeeds Needs { get; }
    internal bool PriorFoodRules => _world.Food == HumanFood.Original;
    internal bool PriorDistributionRules => _world.PriorDistributionRules;
    internal HumanInventory Inventory { get; }
    internal HumanMemory Memory { get; }
    internal int Id { get; }
    internal long PopulationId { get; }
    internal HumanName Name { get; }
    internal bool Female { get; }
    internal IReadOnlyList<HumanAgent> Parents { get; }
    internal EntryOrigin Origin { get; }
    internal int Generation { get; }
    internal HumanFamilies.BirthSelection Selection { get; init; }
    internal HumanGenetics.Inheritance Inheritance { get; init; }
    internal double LastBirth { get; set; } = double.NegativeInfinity;
    internal HumanWork? Job { get; set; }
    internal HumanVillage Village
    {
        get => _village;
        set
        {
            if (_village == value)
                return;
            _village?.Jobs.Leave(this);
            _village = value;
            if (_world.UseVillageJobs && Life.Stage == HumanStage.Adult && Death == HumanDeath.None)
                _village?.Jobs.Join(this);
            Home = null;
            FamilyHome = null;
        }
    }
    internal HumanVillage.Shelter Home { get; set; }
    internal HumanAgent Guardian { get; set; }
    internal Vector2I? FamilyHome { get; set; }
    internal HumanDeath Death { get; private set; }
    internal bool CanBeHunted => Death == HumanDeath.None && !IsIndoors;
    internal bool HasThreat => _threats.Count != 0;
    internal HumanActionKind? Action => _incomingFood != null ? HumanActionKind.ReceiveFood
        : _medic != null ? HumanActionKind.ReceiveCare : _active?.Plan.Kind;
    internal Vector2I? Destination => _active?.Target;

    internal void Advance(double delta)
    {
        if (Death != HumanDeath.None || delta <= 0)
            return;
        Memory.Now += delta;
        var stage = Life.Stage;
        Life.Advance(delta);
        if (Life.Age >= MaximumAge)
        {
            Die(HumanDeath.OldAge);
            return;
        }
        if (stage != Life.Stage)
        {
            Finish(HumanActionStatus.Cancelled);
            if (_world.UseVillageJobs && Life.Stage == HumanStage.Adult)
                Village?.Jobs.Join(this);
            else
                Village?.Jobs.Leave(this);
        }

        var record = _world.RecordTickTime;
        long started = record == null ? 0 : Stopwatch.GetTimestamp();
        if (!IsIndoors)
            Observe();
        if (record != null)
        {
            long observed = Stopwatch.GetTimestamp();
            record(HumanTickPhase.Perception, observed - started);
            started = observed;
        }
        ChooseAndAct(delta);
        record?.Invoke(HumanTickPhase.Action, Stopwatch.GetTimestamp() - started);
        double distance = Motion.Advance(delta);
        if (_active != null)
            _active.Distance += distance;
        Needs.Advance(delta, distance, TravelStamina, Life.Stage, _world.Food);
        if (Needs.Health == 0)
            Die(HumanDeath.Deprivation);
        else if (!IsIndoors)
        {
            started = record == null ? 0 : Stopwatch.GetTimestamp();
            ScanSocial();
            record?.Invoke(HumanTickPhase.Social, Stopwatch.GetTimestamp() - started);
        }
    }

    internal bool TryTakePredatorHit(int damage)
    {
        if (!CanBeHunted)
            return false;
        double amount = damage * (Traits.Has(HumanTrait.IronBody) ? 0.75 : 1);
        if (Needs.HP.Damage(amount, spareOnFatalHit: Traits.Has(HumanTrait.SecondChance) && !SecondChanceSpent))
            SecondChanceSpent = true;
        if (Needs.Health == 0)
            Die(HumanDeath.Predation);
        return true;
    }

    private void Die(HumanDeath cause)
    {
        Needs.HP.Damage(Needs.HP.Current);
        Death = cause;
        Village?.Jobs.Leave(this);
        if (GuestVisit is { } visit)
        {
            _world.RecordVisit?.Invoke(this, visit, null);
            visit.Host.ExpectedGuest = null;
            GuestVisit = null;
        }
        _world.Ledger?.Die(PopulationId, HumanEntityProfile.Name, cause.ToString(), _world.Time, Motion.Tile, Life.Age, Female);
        if (!IsIndoors)
            _world.RemoveFromSpace(this);
        Finish(HumanActionStatus.Cancelled);
        _incomingFood = null;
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
            double caution = 3 - Attributes.Courage / 100.0 + (Traits.Has(HumanTrait.Coward) ? 1 : 0);
            for (int i = _threats.Count - 1; i >= 0; i--)
                if (!_threats[i].PursuingHuman
                    && Motion.Position.DistanceSquaredTo(_threats[i].Position) > caution * caution)
                    _threats.RemoveAt(i);
        }
        foreach (var threat in _threats)
            Memory.ObserveThreat(threat.Id, threat.Position);
        if (HasThreat || Motion.HasAvoidance)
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

        if (HasThreat && _active?.Plan.Kind != HumanActionKind.Fight
            && (_active?.Plan.Kind != HumanActionKind.Flee || (Motion.AtAnchor && FightTarget() != null)))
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
        var record = _world.RecordDecisionTime;
        long started = record == null ? 0 : Stopwatch.GetTimestamp();
        var search = _world.RentDecisionSearch(Motion, !HasThreat);
        try
        {
            var idle = new Plan(HumanActionKind.Idle, Motion.Tile, 0.06, HasThreat ? 0.4 : 0.9);
            List<Plan> options = [idle];
            if (HasThreat)
                AddEscape(options, search);
            else
                AddNormalOptions(options, search);
            var selected = UtilitySelector.SelectBest(options, option => Math.Clamp(option.Score, 0, 1), idle, Compare);
            if (selected.Kind is not (HumanActionKind.Idle or HumanActionKind.Rest or HumanActionKind.Flee or HumanActionKind.Fight))
                _resume = null;
#if DEBUG
            if (InspectOption != null)
                foreach (var option in options)
                    InspectOption(option.Kind, option.Score, option == selected);
#endif
            Start(selected, search);
        }
        finally
        {
            _world.ReturnDecisionSearch(search);
            record?.Invoke(Stopwatch.GetTimestamp() - started);
        }
    }

    private bool ShouldInterrupt(ActionState action)
    {
        var plan = action.Plan;
        if (plan.Kind == HumanActionKind.TreatWounds && !plan.Recipient.CanReceiveCare(this))
            return true;
        if (plan.Visit is { } contact && (!FreeToVisit || contact.Death != HumanDeath.None
            || contact.HasThreat || contact.Life.Stage != HumanStage.Adult))
            return true;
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
            HumanActionKind.CraftAxe or HumanActionKind.GatherWood or HumanActionKind.GatherStone or HumanActionKind.Chop
                or HumanActionKind.StockpileDeposit or HumanActionKind.HomeDeposit =>
                Math.Max(Needs.Hunger, Needs.Fatigue) >= Urgent,
            HumanActionKind.BuildStructure or HumanActionKind.Till or HumanActionKind.Plant or HumanActionKind.PlantTree
                or HumanActionKind.Water or HumanActionKind.Weed or HumanActionKind.BuildPasture =>
                Math.Max(Needs.Hunger, Needs.Fatigue) >= Urgent,
            HumanActionKind.Harvest or HumanActionKind.HarvestLivestock or HumanActionKind.CollectEggs
                or HumanActionKind.MilkCow => Needs.Fatigue >= Urgent,
            HumanActionKind.ShelterRest => Needs.Hunger >= Urgent,
            HumanActionKind.Roam or HumanActionKind.FollowGuardian => Needs.Fatigue >= RestAt
                || (!PriorDistributionRules && Needs.Hunger >= 0.45 && (Inventory.Food > 0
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
        !PriorDistributionRules || group.UseLocalPantries ? SafeDestination(tile) : ResourceOpen(tile);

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
