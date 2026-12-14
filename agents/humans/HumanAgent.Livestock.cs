using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Simulation;
using Kinfield.Structures;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    private void AddLivestock(List<Plan> options, HumanReachability search, HumanVillage village, bool volunteerFood, bool work)
    {
        if (Life.Stage != HumanStage.Adult || Needs.Fatigue >= RestAt
            || (!_world.UseVillageJobs && _world.AdoptPrey == null))
            return;

        bool hungry = Inventory.Food == 0 && Needs.Hunger >= GatherAt;
        bool jobs = _world.UseVillageJobs;
        var nearest = jobs ? null : village.Pastures.MinBy(p => (p.Center - Motion.Tile).LengthSquared());
        // Merged villages can have several enclosures. Check every reachable
        // pen, retaining the nearest-only rule for the historical replay.
        foreach (var pen in village.Pastures)
        {
            if ((!jobs && pen != nearest) || !ResourceOpen(pen.Center) || _world.HasTraffic(pen.Center, this)
                || !search.Within(13).Contains(pen.Center)) continue;
            if (volunteerFood || hungry)
            {
                if (jobs && pen.CanCollect(Inventory))
                {
                    var action = pen.Species == AnimalSpecies.Cow ? Kind.MilkCow : Kind.CollectEggs;
                    double distance = Motion.Tile.DistanceTo(pen.Center);
                    options.Add(new(action, pen.Center, Math.Max(Needs.Hunger, 0.74 - distance * 0.01), 2)
                        { Group = village, Site = pen.Center, Pasture = pen });
                }
                else if (pen.CanHarvest(Inventory, _world.Food))
                    options.Add(new(Kind.HarvestLivestock, pen.Center, Math.Max(0.55, Needs.Hunger * 0.98), 1.6)
                        { Group = village, Site = pen.Center, Pasture = pen });
            }
            if (work && Inventory.Food > HumanVillage.FoodReserve && pen.NeedsFeed)
                options.Add(new(Kind.FeedLivestock, pen.Center, 0.65, 1.6)
                    { Group = village, Site = pen.Center, Work = FoodTask(HumanWork.Livestock), Pasture = pen });
        }
        if (!volunteerFood || village.Beds == 0 || Memory.Now < _huntRetryAt || _world.AdoptPrey == null)
            return;
        HumanPrey? candidate = null;
        LivestockPasture pasture = null;
        double best = 64;
        foreach (var prey in _world.Prey(Motion.Position))
        {
            if (prey.Species is not { } species || !LivestockPasture.Supports(species)) continue;
            double distance = Motion.Position.DistanceSquaredTo(prey.Position);
            if (distance >= best || !_world.PreyOpen(prey.Id)) continue;
            LivestockPasture destination = null;
            bool represented = false;
            foreach (var pen in village.Pastures)
            {
                if (!jobs && pen != nearest) continue;
                if (pen.Species == species) represented = true;
                if (!pen.Wants(species, prey.Female) || !search.Within(13).Contains(pen.Center)
                    || HumanMotion.Anchor(pen.Center).DistanceSquaredTo(prey.Position) > 100) continue;
                if (destination == null || pen.Species == species) destination = pen;
            }
            if (represented && destination?.Species != species) continue;
            if (destination == null && (!_world.CanExpandHerd(village)
                || HumanMotion.Anchor(village.Stockpile).DistanceSquaredTo(prey.Position) > 100)) continue;
            if (Approach(prey.Position, search) == null)
                continue;
            best = distance;
            candidate = prey;
            pasture = destination;
        }
        if (candidate is not { } target)
            return;
        if (pasture != null)
        {
            options.Add(new(Kind.TameLivestock, HumanMotion.Cell(target.Position), 0.58 - 0.02 * Math.Sqrt(best))
                { Group = village, Prey = target.Id, Pasture = pasture });
            return;
        }

        Vector2I? site = null;
        double bestCost = double.PositiveInfinity;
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
            var approach = new Vector2I(cell.X, bounds.End.Y);
            bool clear = _world.Walkable(approach) && !_world.IsVillageSite(approach)
                && !_world.IsAgriculturalSite(approach);
            double cost = VillageLayout.AgricultureCost(village, cell, pasture: true) + (clear ? 0 : 4)
                + cell.DistanceTo(Motion.Tile) * 0.15 - Math.Min(forage, 4);
            if (cost >= bestCost)
                continue;
            site = cell;
            bestCost = cost;
        }
        if (site is { } center)
            options.Add(new(Kind.BuildPasture, center, 0.50, 2.5) { Group = village, Site = center });
    }
}
