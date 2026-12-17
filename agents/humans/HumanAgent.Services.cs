using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    private bool BusyVillage => (_world.Pressures & Pressure.Village) != 0 && Village is { UseLocalPantries: true };
    internal double TreatBelow => BusyVillage ? 0.92 : 0.85;
    internal bool NeedsCare => Needs.Health < TreatBelow || Needs.Illness.NeedsRest;
    internal int DeliveryLimit => BusyVillage ? 2 : 4;
    private HumanAgent _medic;
    private double _nextTreatment;

    private bool CanReceiveCare(HumanAgent medic) =>
        _medic == medic && medic.Death == HumanDeath.None && Village != null && Village == medic.Village
        && !medic.HasThreat && CanPause && Needs.Hunger < GatherAt && Motion.AtAnchor;

    // Only ask a patient to wait for a short, reachable approach. Leave
    // committed actions alone and allow the patient to break away for food.
    private void AddTreatment(List<Plan> options, HumanReachability search, HumanVillage group)
    {
        if (!group.WorkOpen(HumanWork.Medicine) || Needs.Health < 0.5) return;
        bool specialist = Job == HumanWork.Medicine;
        _world.FindNearby(Motion.Position, specialist ? 6 : 2, _neighbors);
        HumanAgent patient = null;
        Vector2I stand = default;
        foreach (var other in _neighbors)
        {
            if (other == this || other.Village != group || !other.NeedsCare
                || (patient != null && other.Needs.Health >= patient.Needs.Health) || other.Memory.Now < other._nextTreatment
                || !other.CanPause || !other.Motion.AtAnchor || other.Needs.Hunger >= GatherAt
                || other.Action is not (null or Kind.Idle or Kind.Roam or Kind.Rest or Kind.FollowGuardian))
                continue;
            foreach (var tile in search.Within(specialist ? 5 : 1))
            {
                if (tile == other.Motion.Tile || !Motion.CanContact(HumanMotion.Anchor(tile), other.Motion.Position, 1.5)
                    || (tile != Motion.Tile && _world.HasTraffic(tile, this))) continue;
                patient = other;
                stand = tile;
                break;
            }
        }
        if (patient == null) return;
        double urgency = 1 - patient.Needs.Health;
        double priority = (specialist ? 0.85 : 0.51) + 0.55 * urgency;
        priority *= 1 + 0.25 * Traits.Bias(HumanTrait.Compassionate, HumanTrait.Indifferent);
        options.Add(new(Kind.TreatWounds, stand, priority, 2)
        {
            Group = group, Recipient = patient, Work = HumanWork.Medicine,
        });
    }

    private bool Treat(HumanAgent patient)
    {
        if (!patient.CanReceiveCare(this) || !Motion.CanContact(Motion.Position, patient.Motion.Position, 1.5))
            return false;
        patient.Needs.HP.Heal(10 + Attributes.Aptitude(HumanWork.Medicine) / 10.0);
        patient.Needs.Illness.Treat();
        patient._nextTreatment = patient.Memory.Now + 30;
        return true;
    }

    // Leave scarce stores for dependents when an adult can feed themselves
    // nearby. Keep the withdrawal available if no food is within easy reach.
    private void PreferNearbyFood(List<Plan> options, HumanVillage group, int members)
    {
        if (!group.UseLocalPantries || Life.Stage != HumanStage.Adult || Inventory.Food != 0
            || Needs.Hunger < GatherAt || Needs.Hunger >= 0.65 || group.Shared.Food >= group.CentralReserve(members))
            return;
        var pickup = options.Find(p => p.Kind == Kind.StockpileWithdraw && p.Transfer == HumanTransfer.WithdrawFood);
        if (pickup == null) return;
        foreach (var plan in options)
        {
            if (plan.Kind is not (Kind.Gather or Kind.Harvest or Kind.CollectEggs or Kind.MilkCow)
                || (plan.Target - Motion.Tile).LengthSquared() > 36) continue;
            pickup.Score *= 0.6;
            return;
        }
    }

    // Supplies travel in the worker's inventory. An interrupted delivery
    // leaves them available for eating, dependent care or return to storage.
    private void AddProvisions(List<Plan> options, HumanReachability search, HumanVillage group, int members)
    {
        bool local = group.UseLocalPantries;
        if (group.Homes.Count == 0 || !group.WorkOpen(HumanWork.Provisioning)) return;
        bool surplus = group.Shared.Food >= members + HumanVillage.FoodReserve;
        if (!local && !surplus) return;
        bool fetch = Inventory.Food <= HumanVillage.FoodReserve;
        bool specialist = Job == HumanWork.Provisioning;
        // Keep incoming harvests flowing into a depleted store. Provisioners
        // already carrying a load can still finish the trip.
        if (!specialist && group.Shared.Food < group.CentralReserve(members)) return;
        if (fetch && !specialist && !local) return;
        if (fetch && group.SpareProvisions(members) + Inventory.Food <= HumanVillage.FoodReserve) return;
        var storage = group.NearestStorage(this);
        if (fetch && (!CanCollectFood(group, storage) || !search.Within(14).Contains(storage))) return;
        var origin = fetch && local ? storage : Motion.Tile;
        bool urgentOnly = !specialist && (fetch || !surplus);
        var pantry = FindPantry(group, search, origin, urgentOnly);
        if (pantry == null) return;
        var site = fetch ? storage : pantry.Access;
        double score = specialist ? (fetch ? 0.68 : 0.90) : 0.48;
        if (local && pantry.NeedsMeal)
            score = fetch ? 0.76 : 0.96;
        // Don't immediately return a provisioner's load to the same stockpile.
        if (local && specialist && !fetch)
            foreach (var option in options)
                if (option.Transfer == HumanTransfer.DepositFood && option.Kind == Kind.StockpileDeposit)
                    option.Score = Math.Min(option.Score, 0.6);
        options.Add(new(fetch ? Kind.FetchProvisions : Kind.StockPantry, site, score, 1.6)
        {
            // Reserve the destination during pickup without locking the shared store.
            Group = group, Pantry = pantry, Site = local ? pantry.Access : site, Work = HumanWork.Provisioning,
        });
    }

    // A nearby surplus can cover an urgent meal. Leave the last portion to the
    // household and let its residents withdraw even while a visitor is en route.
    private void AddEmergencyPantry(List<Plan> options, HumanReachability search, HumanVillage group)
    {
        bool vulnerable = (Life.Stage != HumanStage.Adult || Needs.Fatigue >= RestAt);
        if ((!group.UseLocalPantries && !vulnerable) || Needs.Hunger < (vulnerable ? 0.45 : 0.65)
            || Inventory.Food != 0) return;
        HumanVillage.Shelter nearest = null;
        const int range = HumanVillage.NearbyFoodRange;
        int best = range * range + 1;
        foreach (var home in group.Homes)
        {
            if (home == Home || !home.Complete || home.Stored.Food <= HumanVillage.FoodReserve) continue;
            int distance = (home.Access - Motion.Tile).LengthSquared();
            if (distance >= best || !ResourceOpen(home.Access) || !search.Within(range).Contains(home.Access)) continue;
            nearest = home;
            best = distance;
        }
        if (nearest == null) return;
        options.Add(new(Kind.HomeWithdraw, nearest.Access, Needs.Hunger + 0.04 - 0.018 * Math.Sqrt(best), 1)
        {
            Group = group, Pantry = nearest, Site = nearest.Access, Transfer = HumanTransfer.WithdrawFood,
        });
    }

    private HumanVillage.Shelter FindPantry(HumanVillage group, HumanReachability search,
        Vector2I origin, bool urgentOnly)
    {
        HumanVillage.Shelter pantry = null;
        double best = double.PositiveInfinity;
        foreach (var home in group.Homes)
        {
            if (!home.Occupied || home.Stored.Food > (group.UseLocalPantries ? 1 : 0)) continue;
            bool urgent = group.UseLocalPantries && home.NeedsMeal;
            if (urgentOnly && !urgent) continue;
            // Prefer an empty, hungry household over a nearby routine top-up.
            double cost = origin.DistanceTo(home.Access) + home.Stored.Food * 4 - (urgent ? 10 : 0);
            if (cost >= best || !ResourceOpen(home.Access) || !search.Within(14).Contains(home.Access)) continue;
            pantry = home;
            best = cost;
        }
        return pantry;
    }

    private int MoveProvisions(Plan plan)
    {
        var group = plan.Group;
        int members = Members(group);
        bool local = group.UseLocalPantries;
        bool fetch = plan.Kind == Kind.FetchProvisions;
        var pantry = plan.Pantry;
        if (!group.Homes.Contains(pantry) || !pantry.Complete || pantry.Stored.Food > (local ? 1 : 0)
            || HasHungryDependent() || Needs.Hunger >= (local && !fetch ? 0.65 : GatherAt)) return 0;
        int occupants = 0;
        foreach (var resident in group.Residents)
            if (resident.Home == pantry) occupants++;
        if (occupants == 0) return 0;
        int missing = local ? Math.Min(DeliveryLimit, occupants + 1) - pantry.Stored.Food : 2;
        if (fetch)
        {
            int amount = Math.Min(group.SpareProvisions(members), missing + HumanVillage.FoodReserve - Inventory.Food);
            return amount + Inventory.Food > HumanVillage.FoodReserve && group.IsStorage(plan.Target)
                ? group.Shared.GiveFood(Inventory, 0, amount) : 0;
        }
        return local || group.Shared.Food >= members + HumanVillage.FoodReserve
            ? -Inventory.GiveFood(pantry.Stored, HumanVillage.FoodReserve, missing) : 0;
    }
}
