using System;
using System.Collections.Generic;
using Godot;

namespace Kinfield.People;

internal enum FarmStage { Tilled, Growing, Ripe }

internal sealed class HumanFarms
{
    internal const int PlotLimit = 3;
    internal const int PlotRadius = 6;
    internal const double GrowSeconds = 18;
    private const int HarvestYield = 2;
    private readonly Dictionary<Vector2I, Plot> _plots = [];
    private readonly PriorityQueue<Plot, double> _growing = new();
    private double _now;

    internal sealed class Plot(HumanVillage village)
    {
        internal HumanVillage Village { get; } = village;
        internal FarmStage Stage { get; set; }
    }

    internal IReadOnlyDictionary<Vector2I, Plot> Plots => _plots;
    internal int Revision { get; private set; }

    internal void Advance(double now)
    {
        _now = now;
        while (_growing.TryPeek(out var plot, out double readyAt) && readyAt <= now)
        {
            _growing.Dequeue();
            plot.Stage = FarmStage.Ripe;
            Revision++;
        }
    }

    internal void Till(Vector2I tile, HumanVillage village)
    {
        _plots.Add(tile, new(village));
        village.FarmPlotCount++;
        Revision++;
    }

    internal bool Plant(Vector2I tile, HumanVillage village)
    {
        if (!_plots.TryGetValue(tile, out var plot) || plot.Village != village || plot.Stage != FarmStage.Tilled)
            return false;
        plot.Stage = FarmStage.Growing;
        _growing.Enqueue(plot, _now + GrowSeconds);
        Revision++;
        return true;
    }

    internal int Harvest(Vector2I tile, HumanVillage village, HumanInventory inventory)
    {
        if (!_plots.TryGetValue(tile, out var plot) || plot.Village != village || plot.Stage != FarmStage.Ripe
            || !inventory.HasFoodSpace)
            return 0;
        int yield = Math.Min(HarvestYield, inventory.FoodCapacity - inventory.Food);
        for (int portion = 0; portion < yield; portion++)
            inventory.Store("food_crop_wheat");
        plot.Stage = FarmStage.Tilled;
        Revision++;
        return yield;
    }
}
