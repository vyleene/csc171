using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Structures;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    private void AddFarming(List<Plan> options, HumanReachability search, HumanVillage village, bool volunteerFood)
    {
        if (Life.Stage != HumanStage.Adult || Needs.Fatigue >= RestAt || _world.FarmSiteOpen == null)
            return;
        bool seekHarvest = volunteerFood || (Needs.Hunger >= GatherAt && Inventory.Food == 0);
        if (!seekHarvest || (!volunteerFood && village.FarmPlotCount == 0))
            return;

        Plan plant = null;
        Plan tend = null;
        Plan expand = null;
        double bestExpansion = double.PositiveInfinity;
        List<Vector2I> seeds = [];
        foreach (var tile in search.Within(16))
        {
            if (!ResourceOpen(tile) || _world.HasTraffic(tile, this))
                continue;
            if (_world.Farms.Plots.TryGetValue(tile, out var plot))
            {
                if (plot.Village != village)
                    continue;
                if (plot.Stage == FarmStage.Ripe && Inventory.CanStoreFood(plot.Yield))
                {
                    double score = 0.90 * Math.Max(Needs.Hunger, volunteerFood ? 0.43 : 0);
                    options.Add(new(Kind.Harvest, tile, score, 1.6) { Group = village, Site = tile });
                    return;
                }
                if (volunteerFood && tend == null && plot.Stage == FarmStage.Growing
                    && (!plot.Watered || !plot.Weeded))
                {
                    const double duration = 1.6;
                    var action = plot.Watered ? Kind.Weed : Kind.Water;
                    double travel = Motion.Position.DistanceTo(HumanMotion.Anchor(tile)) / (HumanMotion.BaseSpeed * Pace);
                    if (plot.ReadyAt - _world.Time > travel + duration / WorkRate(action, HumanMotion.Anchor(tile)))
                        tend = new(action, tile, 0.32, duration) { Group = village, Site = tile };
                }
                if (volunteerFood && plot.Stage == FarmStage.Tilled && plant == null)
                    plant = new(Kind.Plant, tile, 0.33, 1.6) { Group = village, Site = tile };
            }
            else if (volunteerFood && _world.CanTill(tile, village, this)
                && _world.Farms.TryField(tile, village, _world.FarmElevation(tile), out var field, out int shapeCost))
            {
                if (field == null)
                    seeds.Add(tile);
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
        // Establish a compact patch before spending the remaining growth window on care.
        var next = village.FarmPlotCount < 4 ? expand ?? tend : tend ?? expand;
        if ((plant ?? next) is { } plan)
            options.Add(plan);
        else if (seeds.Count > 0 && FindFieldSeed(seeds, village) is { } seed)
            options.Add(new(Kind.Till, seed, 0.29, 1.6) { Group = village, Site = seed });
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
