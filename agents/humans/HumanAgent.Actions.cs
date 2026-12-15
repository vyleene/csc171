using System;
using System.Linq;
using Godot;
using Kind = Kinfield.People.HumanActionKind;
using Status = Kinfield.People.HumanActionStatus;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    internal (bool Left, int Frame)? Fighting =>
        _active is { Plan.Kind: Kind.Fight } state
            ? (state.FacingLeft, Math.Clamp((int)(16 * state.Elapsed), 0, 15))
            : null;

    internal bool IsWorking => _active?.Phase == Phase.Work;
    internal int? ServiceFrame => _active is { Phase: Phase.Work, Plan.Kind: Kind.MilkCow or Kind.CollectEggs
        or Kind.TreatWounds or Kind.FetchProvisions or Kind.StockPantry } state
        ? Math.Clamp((int)(16 * state.PhaseTime * state.WorkRate / state.Plan.Duration), 0, 15) : null;
    internal float? CareTargetX => _active is { Phase: Phase.Work, Plan.Kind: Kind.TreatWounds } care
        ? care.Plan.Recipient.Motion.Position.X : _medic?.Motion.Position.X;
    internal bool IsPursuing => _active?.Approach?.Pursuit == true;
    internal bool IsIndoors => _active?.Inside == true;
    internal (Vector2I Cell, int Frame)? ChoppingTree =>
        _active is { Phase: Phase.Work, Plan.Kind: Kind.Chop } state
            ? (state.Plan.Site.Value, Math.Clamp((int)(16 * state.PhaseTime * state.WorkRate
                / state.Plan.Duration), 0, 15))
            : null;

    private enum Phase { Move, Work, Wait }

    private sealed class ActionState(Plan plan, Vector2 origin)
    {
        internal readonly Plan Plan = plan;
        internal readonly Vector2 Origin = origin;
        internal Vector2I Target = plan.Target;
        internal Phase Phase;
        internal bool ClaimedWork;
        internal bool ClaimedSite;
        internal bool ClaimedRoamTarget;
        internal bool ClaimedPrey;
        internal bool Inside;
        internal bool FacingLeft;
        internal bool Repelled;
        internal double WorkRate = 1;
        internal double Elapsed;
        internal double PhaseTime;
        internal double Distance;
        internal int InventoryDelta;
        internal double AttemptFatigue;
        internal (Vector2I Tile, bool Pursuit)? Approach;
    }

    private void Start(Plan plan, HumanReachability search)
    {
        var state = _active = new ActionState(plan, Motion.Position);
        if (plan.Work is { } work && !(state.ClaimedWork = plan.Group.Claim(work, this)))
        {
            Finish(Status.Failure);
            return;
        }
        if (plan.Site is { } site && !(state.ClaimedSite = _world.ClaimSite(site, this)))
        {
            state.Phase = Phase.Wait;
            Finish(Status.Failure);
            return;
        }
        if (plan.Kind == Kind.OfferFood)
        {
            bool approach = !PriorDistributionRules && plan.Target != Motion.Tile;
            state.Phase = approach ? Phase.Move : Phase.Work;
            if (!CanOffer(plan.Recipient, starting: true, approach: approach)
                || (approach && !Motion.Travel(plan.Target, Pace, search)))
                Finish(Status.Failure);
            else
            {
                plan.Recipient.Finish(Status.Cancelled);
                plan.Recipient._incomingFood = this;
            }
            return;
        }
        if (plan.Kind == Kind.TreatWounds)
        {
            plan.Recipient.Finish(Status.Cancelled);
            plan.Recipient._medic = this;
        }
        if (PursuesPrey(plan.Kind))
        {
            state.ClaimedPrey = _world.ClaimPrey(plan.Prey, this);
            if (!state.ClaimedPrey)
                Finish(Status.Failure);
            return;
        }
        if (plan.Target == Motion.Tile)
        {
            BeginWork(state);
            return;
        }
        if (plan.Kind == Kind.Roam && !(state.ClaimedRoamTarget = _world.ClaimRoamTarget(plan.Target)))
        {
            state.Phase = Phase.Wait;
            Finish(Status.Failure);
            return;
        }
        state.Phase = Phase.Move;
        float pace = Pace * (plan.Kind == Kind.Flee ? 1.6f : 1);
        if (!Motion.Travel(plan.Target, pace, search))
            Finish(Status.Failure);
    }

    private Status? TickAction(ActionState state, double delta)
    {
        state.Elapsed += delta;
        state.PhaseTime += delta;
        var plan = state.Plan;
        if (PursuesPrey(plan.Kind))
            return TickPursuit(state);
        if (plan.Kind == Kind.OfferFood)
            return TickOffer(state);
        if (plan.Kind == Kind.Fight)
            return TickFight(state);
        if (state.Phase == Phase.Move)
        {
            if (Motion.IsMoving)
                return null;
            if (Motion.Tile != plan.Target)
                return Status.Failure;
            if (plan.Duration == 0 && plan.Kind != Kind.ShelterRest)
                return Status.Success;
            BeginWork(state);
            return null;
        }
        if (plan.Kind == Kind.ShelterRest)
        {
            Needs.Rest(Traits.RestRate(indoors: true) * delta);
            if (Needs.Fatigue > HomeRested)
                return null;
            StoreSurplusAtHome(state);
            return Status.Success;
        }
        if (plan.Kind == Kind.Rest)
        {
            double rate = Traits.RestRate(indoors: false);
            Needs.Rest(rate * Math.Min(delta, Math.Max(0, plan.Duration - state.PhaseTime + delta)));
        }
        if (state.PhaseTime * state.WorkRate < plan.Duration)
            return null;
        return Commit(state) ? Status.Success : Status.Failure;
    }

    private Status? TickFight(ActionState state)
    {
        if (!state.Repelled)
        {
            int index = _threats.FindIndex(t => t.Id == state.Plan.Opponent);
            if (index < 0 || !Motion.CanContact(Motion.Position, _threats[index].Position, FightReach))
                return Status.Cancelled;
            var target = _threats[index];
            state.FacingLeft = target.Position.X < Motion.Position.X;
            // Frame six is the first full extension. Finish recovery even if the animal leaves.
            if (state.Elapsed >= 6.0 / 16)
            {
                if (!_world.RepelPredator(target.Id, Motion.Position, Attributes.StrikeDamage))
                    return Status.Failure;
                state.Repelled = true;
                state.AttemptFatigue = 0.12 / Stamina;
                Needs.Fatigue = Math.Min(1, Needs.Fatigue + state.AttemptFatigue);
                _fightRetryAt = Memory.Now + 4;
            }
        }
        return state.Elapsed >= state.Plan.Duration ? Status.Success : null;
    }

    private double WorkRate(Kind action, Vector2 location)
    {
        double rate = Attributes.WorkRate(action) * Skills.WorkRate(action) * Traits.Productivity(action);
        if (!Traits.Has(HumanTrait.TeamPlayer | HumanTrait.LoneWolf) || HumanSkills.WorkSkill(action) == null)
            return rate;
        _world.FindNearby(location, 3, _neighbors, ordered: false);
        bool company = _neighbors.Count > 1 || (_neighbors.Count == 1 && _neighbors[0] != this);
        return rate * (company == Traits.Has(HumanTrait.TeamPlayer) ? 1.2 : 0.9);
    }

    private void BeginWork(ActionState state)
    {
        state.Phase = Phase.Work;
        state.WorkRate = WorkRate(state.Plan.Kind, Motion.Position);
        state.PhaseTime = 0;
        var plan = state.Plan;
        if (plan.Home == null && !((plan.Kind is Kind.StockpileDeposit or Kind.StockpileWithdraw)
            && plan.Group.TownHall is { Complete: true } hall && hall.Access == plan.Target))
            return;
        _world.RemoveFromSpace(this);
        state.Inside = true;
    }

    private bool Commit(ActionState state)
    {
        var plan = state.Plan;
        if (ResourceFor(plan.Kind) is { } resource)
        {
            int units = resource == HumanResource.Food ? _world.Food.Forage : 1;
            bool hasSpace = resource switch
            {
                HumanResource.Food => Inventory.CanStoreFood(units),
                HumanResource.Wood => Inventory.HasWoodSpace(1),
                _ => Inventory.Stone < Inventory.StoneCapacity,
            };
            if (!hasSpace)
                return false;
            var site = plan.Site.Value;
            var item = _world.TakeResource(resource, site);
            Memory.Observe(resource, site, false);
            if (string.IsNullOrEmpty(item))
                return false;
            bool bonus = _luck?.Next(5) == 0 && (resource switch
            {
                HumanResource.Food => Inventory.CanStoreFood(units + 1),
                HumanResource.Wood => Inventory.HasWoodSpace(2),
                _ => Inventory.Stone + 2 <= Inventory.StoneCapacity,
            });
            state.InventoryDelta = bonus ? units + 1 : units;
            if (resource == HumanResource.Food)
                Inventory.StoreFood(state.InventoryDelta);
            else if (resource == HumanResource.Wood)
            {
                Inventory.Wood += state.InventoryDelta;
                ClearWorksite(site, resource);
            }
            else
                Inventory.Stone += state.InventoryDelta;
            return true;
        }
        switch (plan.Kind)
        {
            case Kind.Rest:
                if (Traits.Has(HumanTrait.Scatterbrain))
                {
                    Memory.ForgetResources();
                    _resume = null;
                    _lastObserved = null;
                }
                return true;
            case Kind.Eat:
                if (!Inventory.TakeMeal())
                    return false;
                Needs.Eat(_world.Food);
                if (!_world.LegacyTraits && Traits.Has(HumanTrait.Glutton)) Needs.Rest(0.08);
                state.InventoryDelta = -1;
                return true;
            case Kind.CraftAxe:
                return Inventory.Craft();
            case Kind.PlantTree:
                return Life.Stage == HumanStage.Adult && _world.PlantTree(plan.Site.Value, this);
            case Kind.Chop:
                if (!Inventory.HasAxe || !Inventory.HasWoodSpace(HumanInventory.ChopYield)
                    || !CanChop(plan.Site.Value)
                    || string.IsNullOrEmpty(_world.TakeResource(HumanResource.Tree, plan.Site.Value)))
                    return false;
                Inventory.Wood += HumanInventory.ChopYield;
                ClearWorksite(plan.Site.Value, HumanResource.Tree);
                state.InventoryDelta = HumanInventory.ChopYield;
                return true;
            case Kind.StockpileDeposit or Kind.StockpileWithdraw:
                var group = plan.Group;
                int members = Members(group);
                if (!group.IsStorage(plan.Target)
                    || !group.Transfers(this, members, HasHungryDependent()).Any(option => option.Transfer == plan.Transfer))
                    return false;
                state.InventoryDelta = group.Transfer(this, plan.Transfer.Value, members);
                if (state.InventoryDelta < 0)
                    plan.Group.RecordSupplies(this, plan.Transfer.Value, -state.InventoryDelta);
                return state.InventoryDelta != 0;
            case Kind.HomeWithdraw when plan.Pantry is { } pantry:
                if (!plan.Group.Homes.Contains(pantry) || !pantry.Complete || Inventory.Food != 0)
                    return false;
                state.InventoryDelta = pantry.Stored.GiveFood(Inventory, HumanVillage.FoodReserve);
                return state.InventoryDelta > 0;
            case Kind.HomeDeposit or Kind.HomeWithdraw:
                if (plan.Home != Home || !plan.Group.HomeTransfers(this, Home, Members(plan.Group), HasHungryDependent())
                    .Contains(plan.Transfer.Value))
                    return false;
                state.InventoryDelta = HumanVillage.TransferAtHome(Inventory, Home, plan.Transfer.Value, PackMeal);
                return state.InventoryDelta != 0;
            case Kind.BuildStructure:
                if (!plan.Group.BuildStage(plan.Construction))
                    return false;
                _world.Layout.EnsureHub(_world, plan.Group);
                return true;
            case Kind.Till:
                return _world.TryTill(plan.Target, plan.Group, this);
            case Kind.Plant:
                return _world.Farms.Plant(plan.Target, plan.Group);
            case Kind.Water:
            case Kind.Weed:
                if (!_world.Farms.Tend(plan.Target, plan.Group, plan.Kind))
                    return false;
                if (plan.Kind == Kind.Water && Traits.Has(HumanTrait.Rainmaker))
                    foreach (var offset in Cardinal)
                    {
                        var neighbor = plan.Target + offset;
                        if (_world.SiteOpen(neighbor, this))
                            _world.Farms.Tend(neighbor, plan.Group, Kind.Water);
                    }
                return true;
            case Kind.Harvest:
                state.InventoryDelta = _world.Farms.Harvest(plan.Target, plan.Group, Inventory, _world.Food,
                    replantWeeded: Traits.Has(HumanTrait.SeedSaver));
                return state.InventoryDelta > 0;
            case Kind.BuildPasture:
                return _world.TryBuildPasture(plan.Target, plan.Group, this);
            case Kind.FeedLivestock:
                if (Inventory.Food <= HumanVillage.FoodReserve || !plan.Pasture.Feed(Inventory))
                    return false;
                state.InventoryDelta = -1;
                return true;
            case Kind.MilkCow or Kind.CollectEggs:
                if (!plan.Group.Pastures.Contains(plan.Pasture)) return false;
                state.InventoryDelta = plan.Pasture.Collect(Inventory);
                return state.InventoryDelta > 0;
            case Kind.HarvestLivestock:
                state.InventoryDelta = plan.Pasture.Harvest(Inventory, _world.Food);
                return state.InventoryDelta > 0;
            case Kind.TreatWounds:
                return Treat(plan.Recipient);
            case Kind.FetchProvisions or Kind.StockPantry:
                state.InventoryDelta = MoveProvisions(plan);
                return state.InventoryDelta != 0;
            default:
                return true;
        }
    }

    internal bool PackMeal => !PriorDistributionRules && Inventory.Food == 0 && Needs.Hunger >= GatherAt;

    private void StoreSurplusAtHome(ActionState state)
    {
        var plan = state.Plan;
        foreach (var transfer in plan.Group.HomeTransfers(this, plan.Home, Members(plan.Group), HasHungryDependent()))
            if (transfer is HumanTransfer.DepositFood or HumanTransfer.DepositWood or HumanTransfer.DepositStone)
                state.InventoryDelta += HumanVillage.TransferAtHome(Inventory, plan.Home, transfer);
    }

    private void ClearWorksite(Vector2I cell, HumanResource resource)
    {
        foreach (var human in _world.Humans)
            if (human.Village?.Clearing is { } requests
                && requests.TryGetValue(cell, out var request) && request.Resource == resource)
                requests.Remove(cell);
    }

    private static bool PursuesPrey(Kind kind) => kind is Kind.Hunt or Kind.TameLivestock;

    private Status? TickPursuit(ActionState state)
    {
        const double clip = 16.0 / 12;
        if (state.InventoryDelta > 0)
            return state.PhaseTime >= clip ? Status.Success : null;
        bool tame = state.Plan.Kind == Kind.TameLivestock;
        var pasture = state.Plan.Pasture;
        if (state.Elapsed >= 10 || Needs.Fatigue >= Urgent || _world.ResolvePrey(state.Plan.Prey) is not { } target
            || Motion.Position.DistanceSquaredTo(target.Position) > 64)
            return Status.Failure;
        if (tame ? pasture == null || target.Species is not { } species || !pasture.Wants(species, target.Female)
            : !Inventory.CanStoreFood(target.FoodUnits))
            return Status.Failure;
        var prey = target.Position;
        state.Target = HumanMotion.Cell(prey);
        if (state.Phase == Phase.Work)
        {
            if (state.PhaseTime * state.WorkRate < 8.0 / 12)
                return null;
            if (!Motion.CanContact(Motion.Position, prey, 1.5))
                return Status.Failure;
            if (tame)
                return _world.AdoptPrey(state.Plan.Prey, pasture) ? Status.Success : Status.Failure;
            switch (_world.StrikePrey(state.Plan.Prey, Motion.Position, Attributes.StrikeDamage))
            {
                case HuntResult.Miss:
                    return Status.Failure;
                case HuntResult.Wounded:
                    state.Phase = Phase.Move;
                    state.Approach = null;
                    return null;
            }
            Inventory.StoreFood(target.FoodUnits);
            state.InventoryDelta = target.FoodUnits;
            return state.PhaseTime >= clip ? Status.Success : null;
        }
        if (!Motion.AtAnchor)
            return null;
        if (Motion.CanContact(Motion.Position, prey, 1.5))
        {
            Motion.Cancel();
            double cost = state.AttemptFatigue == 0 ? 0.10 : 0.03;
            if (!tame)
                cost *= Skills.HuntingEffort * (Traits.Has(HumanTrait.Tracker) ? 0.8 : 1);
            double fatigue = Math.Min(1 - Needs.Fatigue, cost / Stamina);
            state.AttemptFatigue += fatigue;
            Needs.Fatigue += fatigue;
            BeginWork(state);
            return null;
        }
        bool pursuing = state.Elapsed >= 0.65;
        var approach = (state.Target, pursuing);
        if (Motion.IsMoving && state.Approach == approach)
            return null;
        Motion.Cancel();
        var search = Motion.Search();
        if (Approach(prey, search) is not { } destination || !Motion.Travel(destination, Pace * (pursuing ? 2.3f : 1), search))
            return Status.Failure;
        state.Approach = approach;
        return null;
    }

    private Status? TickOffer(ActionState state)
    {
        var recipient = state.Plan.Recipient;
        if (state.Phase == Phase.Move)
        {
            if (recipient._incomingFood != this || !NeedsDelivery(recipient)) return Status.Cancelled;
            if (Motion.IsMoving) return null;
            if (Motion.Tile != state.Target) return Status.Failure;
            state.Phase = Phase.Work;
            state.PhaseTime = 0;
        }
        if (state.InventoryDelta == 0)
        {
            if (recipient._incomingFood != this || !CanOffer(recipient, starting: false))
                return Status.Failure;
            if (state.PhaseTime < 8.0 / 12)
                return null;
            if (Inventory.GiveFood(recipient.Inventory, HandoffReserve(recipient)) == 0)
                return Status.Failure;
            RelationshipWith(recipient).FoodGiven++;
            var bond = recipient.RelationshipWith(this);
            bond.FoodReceived++;
            bond.Affinity = Math.Min(1, bond.Affinity + 0.2);
            _world.RecordOutcome?.Invoke(Kind.ReceiveFood, Status.Success);
            recipient.Memory.Record(new(Kind.ReceiveFood, Status.Success, Motion.Tile, recipient.Memory.Now, state.Elapsed, 0, 1, 0));
            state.InventoryDelta = -1;
        }
        return state.PhaseTime >= 16.0 / 12 ? Status.Success : null;
    }

    private void Finish(Status status)
    {
        if (_active is not { } state)
            return;
        _active = null;
        if (state.Inside && Death == HumanDeath.None)
            _world.ReturnToSpace(this);
        var plan = state.Plan;
        if (PursuesPrey(plan.Kind))
        {
            _huntRetryAt = Memory.Now + 5;
            if (state.ClaimedPrey)
                _world.ReleasePrey(plan.Prey);
            if (state.InventoryDelta > 0)
                status = Status.Success;
        }
        if (plan.Kind == Kind.OfferFood)
        {
            if (plan.Recipient._incomingFood == this)
                plan.Recipient._incomingFood = null;
            if (state.InventoryDelta < 0)
                status = Status.Success;
        }
        if (plan.Kind == Kind.TreatWounds && plan.Recipient._medic == this)
            plan.Recipient._medic = null;
        if (state.ClaimedSite)
            _world.ReleaseSite(plan.Site.Value);
        if (_world.LocalHousing && plan.Kind == Kind.BuildStructure && status != Status.Success
            && plan.Group.Pending == plan.Construction)
            plan.Construction.FailedAttempts++;
        if (state.ClaimedRoamTarget)
            _world.ReleaseRoamTarget(plan.Target);
        if (state.ClaimedWork)
            plan.Group.Release(plan.Work.Value, this, status == Status.Success);
        if (status == Status.Cancelled && HasThreat && ResourceFor(plan.Kind) is { } resource)
            _resume = (resource, plan.Site.Value, Memory.Now + 24);
        if (status == Status.Failure && state.Phase == Phase.Move && !PursuesPrey(plan.Kind))
            Memory.Block(plan.Target);
        if (status == Status.Success && plan.Kind == Kind.Roam)
            _roamHeading = state.Origin.DirectionTo(Motion.Position);
        if (status != Status.Success)
            Motion.Cancel();
        if (status == Status.Success)
            Skills.Practice(plan.Kind, Attributes, legacyWork: !_world.UseVillageJobs);
        _world.RecordOutcome?.Invoke(plan.Kind, status);
        Memory.Record(new(plan.Kind, status, state.Target, Memory.Now, state.Elapsed,
            state.Distance, state.InventoryDelta, state.AttemptFatigue));
    }
}
