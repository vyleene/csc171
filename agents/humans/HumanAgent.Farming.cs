using System;
using System.Collections.Generic;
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
        Plan till = null;
        foreach (var tile in search.Within(12))
        {
            if ((tile - village.Stockpile).LengthSquared() > HumanFarms.PlotRadius * HumanFarms.PlotRadius
                || !ResourceOpen(tile) || _world.HasTraffic(tile, this))
                continue;
            if (_world.Farms.Plots.TryGetValue(tile, out var plot))
            {
                if (plot.Village != village)
                    continue;
                if (plot.Stage == FarmStage.Ripe)
                {
                    double score = 0.90 * Math.Max(Needs.Hunger, volunteerFood ? 0.43 : 0);
                    options.Add(new(Kind.Harvest, tile, score, 1.6) { Group = village, Site = tile });
                    return;
                }
                if (volunteerFood && plot.Stage == FarmStage.Tilled && plant == null)
                    plant = new(Kind.Plant, tile, 0.33, 1.6) { Group = village, Site = tile };
            }
            else if (volunteerFood && till == null && _world.CanTill(tile, village, this))
                till = new(Kind.Till, tile, 0.29, 1.6) { Group = village, Site = tile };
        }
        if ((plant ?? till) is { } plan)
            options.Add(plan);
    }
}
