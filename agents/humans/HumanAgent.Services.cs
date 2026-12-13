using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    internal const double TreatBelow = 0.85;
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
            if (other == this || other.Village != group || other.Needs.Health >= TreatBelow
                || other.Needs.Health >= (patient?.Needs.Health ?? 1) || other.Memory.Now < other._nextTreatment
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
        options.Add(new(Kind.TreatWounds, stand, (specialist ? 0.85 : 0.51) + 0.55 * urgency, 2)
        {
            Group = group, Recipient = patient, Work = HumanWork.Medicine,
        });
    }

    private bool Treat(HumanAgent patient)
    {
        if (!patient.CanReceiveCare(this) || !Motion.CanContact(Motion.Position, patient.Motion.Position, 1.5))
            return false;
        patient.Needs.HP.Heal(10 + Attributes.Empathy / 10.0 + (Traits.Has(HumanTrait.Herbalist) ? 5 : 0));
        patient._nextTreatment = patient.Memory.Now + 30;
        return true;
    }

    // Supplies travel in the worker's inventory. An interrupted delivery
    // leaves them available for eating, dependent care or return to storage.
    private void AddProvisions(List<Plan> options, HumanReachability search, HumanVillage group, int members)
    {
        if (group.Homes.Count == 0 || !group.WorkOpen(HumanWork.Provisioning)
            || group.Shared.Food < members + HumanVillage.FoodReserve) return;
        bool fetch = Inventory.Food <= HumanVillage.FoodReserve;
        bool specialist = Job == HumanWork.Provisioning;
        if (fetch && (!specialist || group.SpareProvisions(members) + Inventory.Food <= HumanVillage.FoodReserve)) return;
        if (HasHungryDependent()) return;
        HumanVillage.Shelter pantry = null;
        int best = int.MaxValue;
        foreach (var resident in _world.Humans)
        {
            if (resident.Village != group || resident.Death != HumanDeath.None
                || resident.Home is not { Complete: true, Stored.Food: 0 } home) continue;
            int distance = (home.Access - Motion.Tile).LengthSquared();
            if (distance >= best || !ResourceOpen(home.Access) || !search.Within(14).Contains(home.Access)) continue;
            pantry = home;
            best = distance;
        }
        if (pantry == null) return;
        var site = fetch ? group.NearestStorage(this) : pantry.Access;
        if (fetch && (!ResourceOpen(site) || !search.Within(14).Contains(site))) return;
        options.Add(new(fetch ? Kind.FetchProvisions : Kind.StockPantry, site,
            specialist ? (fetch ? 0.68 : 0.90) : 0.48, 1.6)
        {
            Group = group, Pantry = pantry, Site = site, Work = HumanWork.Provisioning,
        });
    }

    private int MoveProvisions(Plan plan)
    {
        var group = plan.Group;
        int members = Members(group);
        if (!group.Homes.Contains(plan.Pantry) || !plan.Pantry.Complete || plan.Pantry.Stored.Food != 0
            || !_world.Humans.Any(h => h.Village == group && h.Death == HumanDeath.None && h.Home == plan.Pantry)
            || HasHungryDependent() || Needs.Hunger >= GatherAt) return 0;
        if (plan.Kind == Kind.FetchProvisions)
        {
            int amount = Math.Min(group.SpareProvisions(members), 3 - Inventory.Food);
            return amount + Inventory.Food > HumanVillage.FoodReserve && group.IsStorage(plan.Target)
                ? group.Shared.GiveFood(Inventory, 0, amount) : 0;
        }
        return group.Shared.Food >= members + HumanVillage.FoodReserve
            ? -Inventory.GiveFood(plan.Pantry.Stored, HumanVillage.FoodReserve, 2) : 0;
    }
}
