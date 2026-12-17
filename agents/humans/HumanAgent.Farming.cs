using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Structures;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    private void AddFarming(List<Plan> options, HumanReachability search, HumanVillage village,
        bool volunteerFood, bool maintainOnly)
    {
        if (Life.Stage != HumanStage.Adult || Needs.Fatigue >= RestAt || _world.FarmSiteOpen == null)
            return;
        bool hungry = Needs.Hunger >= GatherAt && Inventory.Food == 0;
        if (!volunteerFood && (!hungry || village.FarmPlotCount == 0))
            return;

        bool scaled = village.Jobs.LargeVillage;
        int target = scaled ? village.Jobs.FarmPlotTarget : HumanFarms.StarterPlots;
        bool loaded = Inventory.Food > HumanVillage.FoodReserve;
        bool canExpand = volunteerFood && !maintainOnly && !loaded && (!scaled || village.FarmPlotCount < target);
        Plan plant = null;
        Plan tend = null;
        Plan expand = null;
        double bestExpansion = double.PositiveInfinity;
        List<Vector2I> seeds = null;
        foreach (var tile in search.Within(loaded ? 1 : Math.Min(16, ResourceRange)))
        {
            if (!_world.Farms.Plots.TryGetValue(tile, out var plot) && !canExpand)
                continue;
            if (!ResourceOpen(tile) || _world.HasTraffic(tile, this))
                continue;
            if (plot != null)
            {
                if (plot.Village != village)
                    continue;
                // Work nearby empty plots before crossing the field. A carrier
                // can replant underfoot and pick up another adjacent harvest.
                if ((scaled || loaded) && volunteerFood && plot.Stage == FarmStage.Tilled
                    && (tile == Motion.Tile || (!loaded && (tile - Motion.Tile).LengthSquared() <= 2)))
                {
                    options.Add(new(Kind.Plant, tile, 0.58, 1.6) { Group = village, Site = tile });
                    return;
                }
                if (!maintainOnly && plot.Stage == FarmStage.Ripe
                    && Inventory.CanStoreFood(plot.Yield(_world.Food, _world.ClimateAt(tile))))
                {
                    if (Inventory.Food > HumanVillage.FoodReserve + _world.Food.WeededCrop)
                        continue;
                    double score = loaded ? 0.56 : 0.90 * Math.Max(Needs.Hunger, volunteerFood ? 0.43 : 0);
                    options.Add(new(Kind.Harvest, tile, score, 1.6) { Group = village, Site = tile });
                    return;
                }
                if (loaded || !volunteerFood)
                    continue;
                if (plot.Stage == FarmStage.Tilled && plant == null)
                    plant = new(Kind.Plant, tile, 0.33, 1.6) { Group = village, Site = tile };
                if (tend == null && plot.Stage == FarmStage.Growing && (!plot.Watered || !plot.Weeded))
                {
                    const double duration = 1.6;
                    // Secure the extra meal before watering shortens the care window.
                    var action = plot.Watered || (scaled && !plot.Weeded) ? Kind.Weed : Kind.Water;
                    var anchor = HumanMotion.Anchor(tile);
                    double travel = Motion.Position.DistanceTo(anchor) / (HumanMotion.BaseSpeed * Pace);
                    if (plot.ReadyAt - _world.Time <= travel + duration / WorkRate(action))
                        continue;
                    tend = new(action, tile, 0.32, duration) { Group = village, Site = tile };
                    if (scaled && action == Kind.Weed && tile == Motion.Tile)
                    {
                        options.Add(tend);
                        return;
                    }
                }
            }
            else if (_world.FarmGroundOpen(tile, village)
                && _world.Farms.TryField(tile, village, _world.FarmElevation(tile), out var field, out int shapeCost))
            {
                if (field == null)
                    (seeds ??= []).Add(tile);
                else
                {
                    double cost = shapeCost + Motion.Tile.DistanceTo(tile) * 0.25;
                    if (cost >= bestExpansion)
                        continue;
                    bestExpansion = cost;
                    expand = new(Kind.Till, tile, 0.29, 1.6) { Group = village, Site = tile };
                }
            }
        }
        // Start another patch if the current field cannot grow to meet demand.
        if (plant == null && expand == null && (scaled || tend == null)
            && seeds != null && FindFieldSeed(seeds, village) is { } seed)
            expand = new(Kind.Till, seed, 0.29, 1.6) { Group = village, Site = seed };
        var next = village.FarmPlotCount < target ? expand ?? tend : tend ?? expand;
        if ((plant ?? next) is { } plan)
            options.Add(plan);
    }

    private Vector2I? FindFieldSeed(List<Vector2I> candidates, HumanVillage village)
    {
        var routes = village.TownHall is { Complete: true } ? _world.Layout.FindRoutes(_world, village) : null;
        Vector2I? best = null;
        double bestCost = double.PositiveInfinity;
        foreach (var tile in candidates)
        {
            if (routes != null && !routes.Reaches(tile))
                continue;
            // Prefer an open 2x2 patch beyond the village center, not a narrow
            // strip near the farmer. Fall back when the terrain leaves no square.
            double cost = VillageLayout.AgricultureCost(village, tile, pasture: false)
                + Motion.Tile.DistanceTo(tile) * 0.35 - SeedRoom(tile) * 1.4;
            if (cost >= bestCost)
                continue;
            bestCost = cost;
            best = tile;
        }
        return best;

        int SeedRoom(Vector2I tile)
        {
            int elevation = _world.FarmElevation(tile);
            int room = 0;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                {
                    bool wide = Open(tile + new Vector2I(x, 0));
                    bool deep = Open(tile + new Vector2I(0, y));
                    int neighbors = (wide ? 1 : 0) + (deep ? 1 : 0);
                    if (wide && deep && Open(tile + new Vector2I(x, y)))
                        return 3;
                    room = Math.Max(room, neighbors);
                }
            return room;

            bool Open(Vector2I cell) => _world.FarmGroundOpen(cell, village)
                && _world.FarmElevation(cell) == elevation;
        }
    }
}
