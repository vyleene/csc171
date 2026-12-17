using System;
using System.Collections.Generic;
using Godot;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    private const int SurveyRange = 112;
    private const int ReturnRange = 144;

    private void AddExpedition(List<Plan> options, HumanReachability search, HumanVillage group)
    {
        if (group.TownHall is not { Complete: true } || group.NextSurvey > _world.Time
            || group.Priority == HumanPriority.Safety || Memory.Shaken || Needs.HP.SeriouslyInjured
            || group.Shared.Food < 8 || Needs.Fatigue >= 0.45) return;

        // Throttle surveys per village, starting from a staffed supply point.
        if (!group.IsStorage(Motion.Tile))
        {
            var depot = group.NearestStorage(this);
            if (ResourceOpen(depot) && search.Within(18).Contains(depot))
                options.Add(new(Kind.ProvisionTrip, depot, 0.62) { Site = depot, Group = group });
            return;
        }

        group.NextSurvey = _world.Time + 12;
        Plan trip = null;
        foreach (var abandoned in _world.Villages)
        {
            var cache = abandoned.Stockpile;
            if (abandoned == group || abandoned.Residents.Length != 0 || abandoned.Shared.Forge is not { Raw: > 0 }
                || !ResourceOpen(cache) || (cache - Motion.Tile).LengthSquared() > 2 * SurveyRange * SurveyRange
                || search.RouteTo(cache, SurveyRange).Count == 0) continue;
            trip = new(Kind.Salvage, cache, 0.90, 1.5)
                { Site = cache, Group = group, Cache = abandoned, Expedition = true };
            break;
        }

        // Prefer the nearer search band, then the best usable ore in that band.
        if (trip == null)
        {
            int scanned = 0;
            int range = 34 + (int)(Effective(Gene.Perception) / 5);
            foreach (var limit in new[] { 24, range })
            {
                var cells = search.Within(limit);
                int best = 0;
                foreach (var stand in cells[scanned..])
                {
                    if (Memory.IsBlocked(stand)) continue;
                    foreach (var offset in Cardinal)
                    {
                        var site = stand + offset;
                        var ore = _world.OreAt(site);
                        if (!CanMine(Inventory.Pick, ore) || !_world.SiteOpen(site, this)) continue;
                        int value = ore switch { "Diamond" => 4, "Iron" => 3, "Copper" => 2, _ => 1 };
                        if (value <= best) continue;
                        best = value;
                        trip = new(Kind.Mine, stand, 0.79, 4.0 / (1 + 0.35 * ((int)Inventory.Pick - 1)))
                            { Site = site, Group = group, Expedition = true };
                    }
                }
                if (trip != null) break;
                scanned = cells.Length;
            }
        }
        if (trip != null) options.Add(trip);
        else group.NextSurvey = _world.Time + 35;
    }

    private bool PrepareJourney(Plan plan, HumanReachability search)
    {
        if (!plan.Group.IsStorage(Motion.Tile)) return false;
        var route = search.RouteTo(plan.Target, SurveyRange);
        if (route.Count == 0) return false;
        double length = 0;
        var from = Motion.Tile;
        foreach (var cell in route)
        {
            length += from.DistanceTo(cell);
            from = cell;
        }
        // Include the return leg, rest stops and a margin for detours.
        int meals = (int)Math.Ceiling((2 * length / (HumanMotion.BaseSpeed * Pace) * 1.18
            * _world.Food.HungerPerSecond * HungerFactor + Needs.Hunger) / _world.Food.MealRelief);
        int needed = meals - Inventory.Food;
        if (needed <= 0) return true;
        if (!Inventory.CanStoreFood(needed) || plan.Group.Shared.Food < needed + 4) return false;
        return plan.Group.Shared.GiveFood(Inventory, 4, needed) == needed;
    }

    private bool RestOnJourney(double delta)
    {
        if (_active is not { Plan.Expedition: true, Phase: Phase.Move } journey || !Motion.AtAnchor || HasThreat)
            return false;
        if (Needs.Hunger >= 0.62 && Inventory.TakeMeal())
        {
            Needs.Eat(_world.Food, 1);
            NetValue -= 1;
        }
        if (Needs.Fatigue >= 0.65) journey.Camping = true;
        if (!journey.Camping) return false;
        Needs.Rest(0.22 * delta);
        if (Needs.Fatigue <= 0.12) journey.Camping = false;
        return true;
    }

    private bool TryReturnFromJourney(List<Plan> options, HumanReachability search)
    {
        var depot = Village.NearestStorage(this);
        if (Village.IsStorage(Motion.Tile))
        {
            Memory.Away = false;
            return false;
        }
        if (Needs.Hunger >= Urgent && Inventory.Food == 0) return false;
        if (Memory.IsBlocked(depot) || search.RouteTo(depot, ReturnRange).Count == 0)
        {
            if (!Motion.HasAvoidance) Memory.Away = false;
            return false;
        }
        options.Add(new(Inventory.Cargo == null ? Kind.ReturnHome : Kind.DeliverOre, depot, 1,
            Inventory.Cargo == null ? 0 : 0.6) { Group = Village, Expedition = true });
        return true;
    }
}
