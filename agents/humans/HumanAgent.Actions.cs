using System;
using System.Linq;
using Godot;
using Kind = Kinfield.People.HumanActionKind;
using Status = Kinfield.People.HumanActionStatus;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    internal bool IsWorking => _active?.Phase == Phase.Work;
    internal bool IsPursuing => _active?.Approach?.Pursuit == true;

    private enum Phase { Move, Work, Wait }

    private sealed class ActionState(Plan plan, Vector2 origin)
    {
        internal readonly Plan Plan = plan;
        internal readonly Vector2 Origin = origin;
        internal Vector2I Target = plan.Target;
        internal Phase Phase;
        internal bool ClaimedWork;
        internal bool ClaimedSite;
        internal bool ClaimedPrey;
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
            state.Phase = Phase.Work;
            if (!CanOffer(plan.Recipient, starting: true))
                Finish(Status.Failure);
            else
            {
                plan.Recipient.Finish(Status.Cancelled);
                plan.Recipient._incomingFood = this;
            }
            return;
        }
        if (plan.Kind == Kind.Hunt)
        {
            state.ClaimedPrey = _world.ClaimPrey(plan.Prey, this);
            if (!state.ClaimedPrey)
                Finish(Status.Failure);
            return;
        }
        if (plan.Target == Motion.Tile)
        {
            state.Phase = Phase.Work;
            return;
        }
        state.Phase = Phase.Move;
        float pace = Life.Pace * (plan.Kind == Kind.Flee ? 1.6f : 1);
        if (!Motion.Travel(plan.Target, pace, search))
            Finish(Status.Failure);
    }

    private Status? TickAction(ActionState state, double delta)
    {
        state.Elapsed += delta;
        state.PhaseTime += delta;
        var plan = state.Plan;
        if (plan.Kind == Kind.Hunt)
            return TickHunt(state);
        if (plan.Kind == Kind.OfferFood)
            return TickOffer(state);
        if (state.Phase == Phase.Move)
        {
            if (Motion.IsMoving)
                return null;
            if (Motion.Tile != plan.Target)
                return Status.Failure;
            if (plan.Duration == 0)
                return Status.Success;
            state.PhaseTime = 0;
            state.Phase = Phase.Work;
            return null;
        }
        if (plan.Kind == Kind.Rest)
            Needs.Rest(0.22 * Math.Min(delta, Math.Max(0, plan.Duration - state.PhaseTime + delta)));
        if (state.PhaseTime < plan.Duration)
            return null;
        return Commit(state) ? Status.Success : Status.Failure;
    }

    private bool Commit(ActionState state)
    {
        var plan = state.Plan;
        if (ResourceFor(plan.Kind) is { } resource)
        {
            bool hasSpace = resource switch
            {
                HumanResource.Food => Inventory.HasFoodSpace,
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
            if (resource == HumanResource.Food)
                Inventory.Store(item);
            else if (resource == HumanResource.Wood)
                Inventory.Wood++;
            else
                Inventory.Stone++;
            if (resource == HumanResource.Wood)
                ClearWorksite(site, resource);
            state.InventoryDelta = 1;
            return true;
        }
        switch (plan.Kind)
        {
            case Kind.Eat:
                if (!Inventory.TakeMeal())
                    return false;
                Needs.Eat();
                state.InventoryDelta = -1;
                return true;
            case Kind.CraftAxe:
                return Inventory.Craft();
            case Kind.Chop:
                if (!Inventory.HasAxe || !Inventory.HasWoodSpace(HumanInventory.ChopYield)
                    || string.IsNullOrEmpty(_world.TakeResource(HumanResource.Tree, plan.Site.Value)))
                    return false;
                Inventory.Wood += HumanInventory.ChopYield;
                ClearWorksite(plan.Site.Value, HumanResource.Tree);
                state.InventoryDelta = HumanInventory.ChopYield;
                return true;
            case Kind.StockpileDeposit or Kind.StockpileWithdraw:
                var group = plan.Group;
                int members = Members(group);
                if (!group.Transfers(this, members, HasHungryDependent()).Any(option => option.Transfer == plan.Transfer))
                    return false;
                state.InventoryDelta = group.Transfer(Inventory, plan.Transfer.Value, members);
                if (state.InventoryDelta < 0)
                    plan.Group.RecordSupplies(this, plan.Transfer.Value, -state.InventoryDelta);
                return state.InventoryDelta != 0;
            case Kind.BuildStructure:
                return plan.Group.BuildStage(plan.Construction);
            case Kind.Till:
                if (!_world.CanTill(plan.Target, plan.Group, this))
                    return false;
                _world.Farms.Till(plan.Target, plan.Group);
                return true;
            case Kind.Plant:
                return _world.Farms.Plant(plan.Target, plan.Group);
            case Kind.Harvest:
                state.InventoryDelta = _world.Farms.Harvest(plan.Target, plan.Group, Inventory);
                return state.InventoryDelta > 0;
            case Kind.ShelterRest:
                if (!plan.Group.Homes.Exists(home => home.Complete && home.Access == plan.Target)
                    || Needs.Hunger >= Urgent)
                    return false;
                Needs.Rest(0.66);
                return true;
            default:
                return true;
        }
    }

    private void ClearWorksite(Vector2I cell, HumanResource resource)
    {
        foreach (var human in _world.Humans)
            if (human.Village?.Clearing is { } requests
                && requests.TryGetValue(cell, out var request) && request.Resource == resource)
                requests.Remove(cell);
    }

    private Status? TickHunt(ActionState state)
    {
        const double clip = 16.0 / 12;
        if (state.InventoryDelta > 0)
            return state.PhaseTime >= clip ? Status.Success : null;
        if (state.Elapsed >= 10 || Needs.Fatigue >= Urgent || !Inventory.HasFoodSpace
            || _world.ResolvePrey(state.Plan.Prey) is not { } prey || Motion.Position.DistanceSquaredTo(prey) > 64)
            return Status.Failure;
        state.Target = HumanMotion.Cell(prey);
        if (state.Phase == Phase.Work)
        {
            if (state.PhaseTime < 8.0 / 12)
                return null;
            if (!Motion.CanContact(Motion.Position, prey, 1.5) || !_world.CapturePrey(state.Plan.Prey))
                return Status.Failure;
            Inventory.Store("item_raw_game");
            state.InventoryDelta = 1;
            return state.PhaseTime >= clip ? Status.Success : null;
        }
        if (!Motion.AtAnchor)
            return null;
        if (Motion.CanContact(Motion.Position, prey, 1.5))
        {
            Motion.Cancel();
            state.AttemptFatigue = Math.Min(1 - Needs.Fatigue, 0.10 / Life.Endurance);
            Needs.Fatigue += state.AttemptFatigue;
            state.Phase = Phase.Work;
            state.PhaseTime = 0;
            return null;
        }
        bool pursuing = state.Elapsed >= 0.65;
        var approach = (state.Target, pursuing);
        if (Motion.IsMoving && state.Approach == approach)
            return null;
        Motion.Cancel();
        var search = Motion.Search();
        if (Approach(prey, search) is not { } destination || !Motion.Travel(destination, Life.Pace * (pursuing ? 2.3f : 1), search))
            return Status.Failure;
        state.Approach = approach;
        return null;
    }

    private Status? TickOffer(ActionState state)
    {
        var recipient = state.Plan.Recipient;
        if (state.InventoryDelta == 0)
        {
            if (recipient._incomingFood != this || !CanOffer(recipient, starting: false))
                return Status.Failure;
            if (state.Elapsed < 8.0 / 12)
                return null;
            if (!Inventory.GiveFood(recipient.Inventory, HandoffReserve(recipient)))
                return Status.Failure;
            RelationshipWith(recipient).FoodGiven++;
            var bond = recipient.RelationshipWith(this);
            bond.FoodReceived++;
            bond.Affinity = Math.Min(1, bond.Affinity + 0.2);
            recipient.Memory.Record(new(Kind.ReceiveFood, Status.Success, Motion.Tile, recipient.Memory.Now, state.Elapsed, 0, 1, 0));
            state.InventoryDelta = -1;
        }
        return state.Elapsed >= 16.0 / 12 ? Status.Success : null;
    }

    private void Finish(Status status)
    {
        if (_active is not { } state)
            return;
        _active = null;
        var plan = state.Plan;
        if (plan.Kind == Kind.Hunt)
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
        if (state.ClaimedSite)
            _world.ReleaseSite(plan.Site.Value);
        if (state.ClaimedWork)
            plan.Group.Release(plan.Work.Value, this, status == Status.Success);
        if (status == Status.Cancelled && HasThreat && ResourceFor(plan.Kind) is { } resource)
            _resume = (resource, plan.Site.Value, Memory.Now + 24);
        if (status == Status.Failure && state.Phase == Phase.Move && plan.Kind != Kind.Hunt)
            Memory.Block(plan.Target);
        if (status == Status.Success && plan.Kind == Kind.Roam)
            _roamHeading = state.Origin.DirectionTo(Motion.Position);
        if (status != Status.Success)
            Motion.Cancel();
        Memory.Record(new(plan.Kind, status, state.Target, Memory.Now, state.Elapsed,
            state.Distance, state.InventoryDelta, state.AttemptFatigue));
    }
}
