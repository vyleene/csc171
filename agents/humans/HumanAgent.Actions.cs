using System;
using System.Linq;
using Godot;
using Kind = Kinfield.People.HumanActionKind;
using T = Kinfield.People.HumanTrait;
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
        or Kind.Mine or Kind.Forge or Kind.CraftGear or Kind.TreatWounds or Kind.FetchProvisions or Kind.StockPantry } state
        ? Math.Clamp((int)(16 * state.PhaseTime * state.WorkRate / state.Plan.Duration), 0, 15) : null;
    internal float? CareTargetX => _active is { Phase: Phase.Work, Plan.Kind: Kind.TreatWounds } care
        ? care.Plan.Recipient.Motion?.Position.X : _medic?.Motion?.Position.X;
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
        [Historical(26)] internal HumanAgent Escort;
        [Historical(26)] internal bool Joined;
        [Historical(26)] internal bool Camping;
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
        if (plan.Kind == Kind.Accompany)
        {
            if (plan.Recipient._active is not { Escort: null } lead)
            {
                Finish(Status.Failure);
                return;
            }
            lead.Escort = this;
            return;
        }
        if (plan.Kind == Kind.OfferFood)
        {
            bool approach = plan.Target != Motion.Tile;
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
            else if (plan.Kind == Kind.Hunt)
                InviteHunter();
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
        float pace = Pace * (plan.Kind is Kind.Flee or Kind.Assist ? 1.6f : 1);
        if (plan.Expedition && plan.Kind is Kind.Mine or Kind.Salvage)
        {
            if (!PrepareJourney(plan, search))
            {
                Finish(Status.Failure);
                return;
            }
            Memory.Away = true;
        }
        if (!Motion.Travel(plan.Target, pace, search, plan.Expedition ? ReturnRange : 48))
            Finish(Status.Failure);
    }

    private Status? TickAction(ActionState state, double delta)
    {
        state.Elapsed += delta;
        state.PhaseTime += delta;
        var plan = state.Plan;
        if (plan.Kind == Kind.Accompany) return TickEscort(state);
        if (plan.Kind == Kind.Assist) return TickAssist(state);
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
            Needs.Rest(0.32 * delta);
            if (Needs.ThermalStress > 0 || Needs.Fatigue > HomeRested || (Needs.NeedsRest && Needs.Hunger < GatherAt))
                return null;
            StoreSurplusAtHome(state);
            return Status.Success;
        }
        if (plan.Kind == Kind.Rest)
        {
            const double rate = 0.22;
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
                if (!_world.RepelPredator(target.Id, Motion.Position, WeaponDamage))
                    return Status.Failure;
                state.Repelled = true;
                state.AttemptFatigue = 0.12 / Stamina;
                Needs.Fatigue = Math.Min(1, Needs.Fatigue + state.AttemptFatigue);
                _fightRetryAt = Memory.Now + (Inventory.Weapon == Weapon.Bow ? 2.8 : 2.2)
                    - 0.5 * Attributes.Agility / 100.0;
            }
        }
        return state.Elapsed >= state.Plan.Duration ? Status.Success : null;
    }

    private double WorkRate(Kind action)
    {
        double rate = Attributes.WorkRate(action, Life.Stage);
        if (action is Kind.Rest or Kind.ShelterRest or Kind.Eat or Kind.Idle or Kind.Roam
            or Kind.FollowGuardian or Kind.Flee or Kind.Fight or Kind.Hunt)
            return rate;

        if (action is Kind.CraftAxe or Kind.BuildStructure or Kind.BuildPasture && Traits.Has(T.Ingenious))
            rate *= 1.18;
        if (action is Kind.Chop or Kind.GatherStone or Kind.BuildStructure or Kind.BuildPasture)
            rate *= 1 + 0.10 * Traits.Bias(T.Brawny, T.Delicate);
        if (action is Kind.CraftAxe or Kind.Plant or Kind.PlantTree or Kind.TreatWounds or Kind.Weed)
            rate *= 1 + 0.10 * Traits.Bias(T.Nimble, T.Clumsy);

        if (action is Kind.GatherWood or Kind.GatherStone or Kind.Chop && LocalPressure == Pressure.Beach)
            rate /= 1.25 - (Effective(Gene.Intelligence) + Attributes.Curiosity) / 1000;
        if (BusyVillage && action is Kind.FetchProvisions or Kind.StockPantry or Kind.TreatWounds)
            rate /= 1.20 - (Attributes.Sociability + Attributes.Empathy + Attributes.Discipline) / 1500.0;
        return rate * Needs.Illness.Capacity;
    }

    private void BeginWork(ActionState state)
    {
        state.Phase = Phase.Work;
        state.WorkRate = WorkRate(state.Plan.Kind);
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
            state.InventoryDelta = units;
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
            case Kind.Eat:
                if (!Inventory.TakeMeal())
                    return false;
                Needs.Eat(_world.Food, 1 + 0.20 * Traits.Bias(T.LightEater, T.Gluttonous));
                state.InventoryDelta = -1;
                return true;
            case Kind.Salvage or Kind.CraftGear or Kind.Mine or Kind.DeliverOre or Kind.Forge or Kind.CollectGear:
                return CompleteGear(state);
            case Kind.CraftAxe:
                return Inventory.Craft();
            case Kind.PlantTree:
                if (Life.Stage != HumanStage.Adult || Village is not { } village || village != plan.Group
                    || _world.Time < village.NextTreePlanting || !village.NearForestEdge(plan.Site.Value)
                    || !_world.PlantTree(plan.Site.Value, this)) return false;
                village.NextTreePlanting = _world.Time + HumanVillage.PlantingInterval;
                return true;
            case Kind.Chop:
                if (!Inventory.HasAxe || !Inventory.HasWoodSpace(HumanInventory.ChopYield)
                    || string.IsNullOrEmpty(_world.TakeResource(HumanResource.Tree, plan.Site.Value)))
                    return false;
                state.InventoryDelta = WoodYield(plan.Site.Value);
                Inventory.Wood += state.InventoryDelta;
                ClearWorksite(plan.Site.Value, HumanResource.Tree);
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
                return _world.Farms.Tend(plan.Target, plan.Group, plan.Kind);
            case Kind.Harvest:
                state.InventoryDelta = _world.Farms.Harvest(plan.Target, plan.Group, Inventory, _world.Food,
                    _world.ClimateAt(plan.Target));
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

    internal bool PackMeal => Inventory.Food == 0 && Needs.Hunger >= GatherAt;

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
        bool tracking = !tame && Job == HumanWork.Foraging && Inventory.Weapon != Weapon.None;
        if (state.Elapsed >= (tracking ? 32 : 10) || Needs.Fatigue >= Urgent || Needs.Hunger >= 0.95
            || _world.ResolvePrey(state.Plan.Prey) is not { } target
            || Motion.Position.DistanceSquaredTo(target.Position) > (tracking ? 1156 : 64))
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
            if (!Motion.CanContact(Motion.Position, prey, tame ? 1.5 : FightReach))
            {
                if (!tracking) return Status.Failure;
                state.Phase = Phase.Move;
                state.Approach = null;
                return null;
            }
            if (tame)
                return _world.AdoptPrey(state.Plan.Prey, pasture) ? Status.Success : Status.Failure;
            switch (_world.StrikePrey(state.Plan.Prey, Motion.Position, WeaponDamage + EscortStrike(state, prey)))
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
        if (Motion.CanContact(Motion.Position, prey, tame ? 1.5 : FightReach))
        {
            Motion.Cancel();
            double cost = state.AttemptFatigue == 0 ? 0.10 : 0.03;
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
        if (Approach(prey, search, tame ? 1.5 : FightReach, tracking ? 34 : 7) is not { } destination || !Motion.Travel(destination, Pace * (pursuing ? 2.3f : 1), search))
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
            recipient.GainAffinity(this, bond, 0.2);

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
        if (plan.Kind == Kind.Accompany && plan.Recipient._active is { } leader && leader.Escort == this)
            leader.Escort = null;
        if (state.ClaimedSite)
            _world.ReleaseSite(plan.Site.Value);
        if (plan.Kind == Kind.BuildStructure && status != Status.Success
            && plan.Group.Pending == plan.Construction)
            plan.Construction.FailedAttempts++;
        if (state.ClaimedRoamTarget)
            _world.ReleaseRoamTarget(plan.Target);
        if (state.ClaimedWork)
            plan.Group.Release(plan.Work.Value, this, status == Status.Success);
        if (status == Status.Cancelled && HasThreat && ResourceFor(plan.Kind) is { } resource)
            _resume = (resource, plan.Site.Value, Memory.Now + 24 + 16 * Traits.Bias(T.Persistent, T.EasilyDiscouraged));
        if (status == Status.Failure && state.Phase == Phase.Move && !PursuesPrey(plan.Kind))
            Memory.Block(plan.Target);
        if (status == Status.Success && plan.Kind == Kind.Roam)
            _roamHeading = state.Origin.DirectionTo(Motion.Position);
        if (status != Status.Success)
            Motion.Cancel();
        if (status == Status.Success)
            NetValue += HumanGenetics.NetValue(plan.Kind, state.InventoryDelta);

        Memory.Record(new(plan.Kind, status, state.Target, Memory.Now, state.Elapsed,
            state.Distance, state.InventoryDelta, state.AttemptFatigue));
    }
}
