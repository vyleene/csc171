using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Structures;

namespace Kinfield.People;

internal enum FarmStage { Tilled, Growing, Ripe }

internal sealed class HumanFarms
{
    internal const double GrowSeconds = 18;
    internal const int HarvestYield = 2;
    private const int MaxFieldSide = 4;
    private readonly Dictionary<Vector2I, Plot> _plots = [];
    private readonly List<Field> _fields = [];
    private readonly PriorityQueue<Plot, double> _growing = new();
    private double _now;

    internal sealed class Field(HumanVillage village, Vector2I first, int elevation)
    {
        internal HumanVillage Village { get; } = village;
        internal int Elevation { get; } = elevation;
        internal Rect2I Bounds { get; set; } = new(first, Vector2I.One);
    }

    internal sealed class Plot(Field field)
    {
        internal Field Field { get; } = field;
        internal HumanVillage Village => Field.Village;
        internal FarmStage Stage { get; set; }
        internal int Gate { get; set; }
    }

    internal IReadOnlyDictionary<Vector2I, Plot> Plots => _plots;
    internal IReadOnlyList<Field> Fields => _fields;
    internal int Revision { get; private set; }

    internal int SharedEdges(Vector2I tile, Field field)
    {
        int mask = 0;
        for (int index = 0; index < VillageLayout.Sides.Length; index++)
            if (_plots.TryGetValue(tile + VillageLayout.Sides[index], out var neighbor) && neighbor.Field == field)
                mask |= 1 << index;
        return mask;
    }

    internal bool TryField(Vector2I tile, HumanVillage village, int elevation, out Field field, out int shapeCost)
    {
        field = null;
        shapeCost = 0;
        int sharedSides = 0;
        foreach (var side in VillageLayout.Sides)
        {
            if (!_plots.TryGetValue(tile + side, out var neighbor))
                continue;
            if (neighbor.Village != village || neighbor.Field.Elevation != elevation
                || (field != null && field != neighbor.Field))
                return false;
            field = neighbor.Field;
            sharedSides++;
        }
        if (field == null)
            return true;
        var size = field.Bounds.Merge(new Rect2I(tile, Vector2I.One)).Size;
        shapeCost = size.X * size.Y - field.Bounds.Size.X * field.Bounds.Size.Y
            + Math.Abs(size.X - size.Y) - 2 * sharedSides;
        return size.X <= MaxFieldSide && size.Y <= MaxFieldSide;
    }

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

    internal void Till(Vector2I tile, HumanVillage village, int elevation, Field field)
    {
        if (field == null)
        {
            field = new(village, tile, elevation);
            _fields.Add(field);
        }
        else
            field.Bounds = field.Bounds.Merge(new Rect2I(tile, Vector2I.One));
        _plots.Add(tile, new(field));
        village.FarmPlotCount++;
        Revision++;
    }

    internal void SetGate(Vector2I tile, int edge)
    {
        _plots[tile].Gate = edge;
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
            || !inventory.StoreFood(HarvestYield))
            return 0;
        plot.Stage = FarmStage.Tilled;
        Revision++;
        return HarvestYield;
    }
}
