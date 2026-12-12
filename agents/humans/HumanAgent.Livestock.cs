using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Simulation;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    private void AddLivestock(List<Plan> options, HumanReachability search, HumanVillage village, bool volunteerFood, bool work)
    {
        if (_world.AdoptPrey == null || Life.Stage != HumanStage.Adult || Needs.Fatigue >= RestAt)
            return;

        var pasture = village.Pasture;
        if (pasture != null && ResourceOpen(pasture.Center) && !_world.HasTraffic(pasture.Center, this)
            && search.Within(13).Contains(pasture.Center))
        {
            if ((volunteerFood || (Inventory.Food == 0 && Needs.Hunger >= GatherAt)) && pasture.CanHarvest(Inventory))
                options.Add(new(Kind.HarvestLivestock, pasture.Center, Math.Max(0.55, Needs.Hunger * 0.98), 1.6)
                    { Group = village, Site = pasture.Center });
            if (work && village.WorkOpen(HumanWork.Food) && Inventory.Food > HumanVillage.FoodReserve && pasture.NeedsFeed)
                options.Add(new(Kind.FeedLivestock, pasture.Center, 0.65, 1.6)
                    { Group = village, Site = pasture.Center, Work = HumanWork.Food });
        }

        if (!volunteerFood || village.Beds == 0 || Memory.Now < _huntRetryAt
            || (pasture != null && !search.Within(13).Contains(pasture.Center)))
            return;
        HumanPrey? candidate = null;
        double best = 64;
        var home = HumanMotion.Anchor(pasture?.Center ?? village.Stockpile);
        foreach (var prey in _world.Prey(Motion.Position))
        {
            if (prey.Species is not { } species || !LivestockPasture.Supports(species)
                || (pasture != null && !pasture.Wants(species, prey.Female)))
                continue;
            double distance = Motion.Position.DistanceSquaredTo(prey.Position);
            if (distance >= best || home.DistanceSquaredTo(prey.Position) > 100
                || !_world.PreyOpen(prey.Id) || Approach(prey.Position, search) == null)
                continue;
            best = distance;
            candidate = prey;
        }
        if (candidate is not { } target)
            return;
        if (pasture != null)
        {
            options.Add(new(Kind.TameLivestock, HumanMotion.Cell(target.Position), 0.58 - 0.02 * Math.Sqrt(best))
                { Group = village, Prey = target.Id });
            return;
        }

        Vector2I? site = null;
        int bestForage = -1;
        foreach (var cell in search.Within(10))
        {
            if (!ResourceOpen(cell) || !_world.CanBuildPasture(cell, village, this))
                continue;
            // Established forage reduces how often villagers have to supplement the herd.
            var bounds = LivestockPasture.AreaAt(cell);
            int forage = 0;
            for (int y = bounds.Position.Y; y < bounds.End.Y; y++)
                for (int x = bounds.Position.X; x < bounds.End.X; x++)
                    if (_world.HasResource(HumanResource.Food, new(x, y)))
                        forage++;
            if (forage <= bestForage)
                continue;
            site = cell;
            bestForage = forage;
            if (forage >= 4)
                break;
        }
        if (site is { } center)
            options.Add(new(Kind.BuildPasture, center, 0.50, 2.5) { Group = village, Site = center });
    }
}
