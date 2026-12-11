using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Kinfield.People;

internal sealed class HumanGroups
{
    private readonly Dictionary<HumanAgent, double> _lastNearStockpile = [];
    private readonly Dictionary<Vector2I, HumanSettlement> _sites = [];
    private double _nextScan;

    internal void Advance(HumanEnvironment world, HumanFamilies families, double now)
    {
        if (now < _nextScan)
            return;
        _nextScan = now + 0.5;
        var humans = world.Humans.Where(human => human.Death == HumanDeath.None).ToArray();
        foreach (var human in humans)
        {
            if (human.Life.Stage == HumanStage.Child)
                continue;
            if (human.Settlement is { } own)
            {
                if (DistanceToStockpile(human, own) <= 24 || !_lastNearStockpile.ContainsKey(human))
                    _lastNearStockpile[human] = now;
                if (now - _lastNearStockpile[human] >= 45)
                {
                    human.Settlement = null;
                    _lastNearStockpile.Remove(human);
                    continue;
                }
            }
            if (!CanAssociate(human))
                continue;
            if (human.Life.SeekingFamily && human.Life.Stage == HumanStage.Adult)
            {
                var partner = humans.Where(other => other.Life.Stage == HumanStage.Adult && CanAssociate(other)
                    && families.CanStartFamily(human, other) && Distance(human, other) <= 12)
                    .MinBy(other => Distance(human, other));
                if (partner != null && TryFound(world, humans, human, partner, independent: true))
                {
                    human.Life.SeekingFamily = partner.Life.SeekingFamily = false;
                    continue;
                }
            }
            Associate(world, humans, human, now);
        }
    }

    private void Associate(HumanEnvironment world, HumanAgent[] humans, HumanAgent human, double now)
    {
        var current = human.Settlement;
        int members = current == null ? 0 : humans.Count(other => other.Settlement == current);
        if (current != null && (current.IndependentFamily || members > 2
            || human.Life.Stage != HumanStage.Adult || !double.IsNegativeInfinity(human.LastBirth)
            || current.Homes.Count > 0))
            return;
        HumanAgent founder = null;
        foreach (var other in humans)
        {
            if (other == human || other.Life.Stage == HumanStage.Child || !CanAssociate(other)
                || Distance(human, other) > 4 || human.GreetingsWith(other) < 2)
                continue;
            if (other.Settlement is not { } group)
            {
                founder ??= other;
                continue;
            }
            if (group == current || (current != null
                && (group.Beds == 0 || humans.Count(member => member.Settlement == group) < members))
                || !CanJoin(human, group))
                continue;
            human.Settlement = group;
            _lastNearStockpile[human] = now;
            return;
        }
        if (current == null && founder != null)
            TryFound(world, humans, human, founder, independent: false);
    }

    private bool TryFound(HumanEnvironment world, HumanAgent[] members, HumanAgent first, HumanAgent second, bool independent)
    {
        var companion = second.Motion.Search().Within(12).ToArray().ToHashSet();
        var middle = first.Motion.Position.Lerp(second.Motion.Position, 0.5f);
        var occupied = world.Traffic(first);
        occupied.Add(first.Motion.Tile);
        var usedSites = members.Where(member => member.Settlement != null)
            .Select(member => member.Settlement.Stockpile).ToHashSet();
        Vector2I? best = null;
        double bestCost = double.PositiveInfinity;
        foreach (var cell in first.Motion.Search().Within(4)[1..])
        {
            if (!companion.Contains(cell) || occupied.Contains(cell) || usedSites.Contains(cell) || !world.StockpileSiteOpen(cell))
                continue;
            double cost = _sites.ContainsKey(cell) ? -1
                : HumanMotion.Anchor(cell).DistanceTo(middle) + SupplyCost(world, first, cell);
            if (cost >= bestCost)
                continue;
            best = cell;
            bestCost = cost;
        }
        if (best is not { } site)
            return false;
        var group = new HumanSettlement(site) { IndependentFamily = independent };
        if (_sites.TryGetValue(site, out var abandoned))
        {
            while (abandoned.Shared.GiveFood(group.Shared, 0)) { }
            abandoned.Shared.GiveWood(group.Shared, abandoned.Shared.Wood);
            while (abandoned.Shared.GiveStone(group.Shared)) { }
        }
        _sites[site] = first.Settlement = second.Settlement = group;
        _lastNearStockpile.Remove(first);
        _lastNearStockpile.Remove(second);
        return true;
    }

    private static double SupplyCost(HumanEnvironment world, HumanAgent human, Vector2I site)
    {
        var search = human.Motion.SearchFrom(site);
        int first = 1;
        for (int steps = 1; steps <= 18; steps++)
        {
            var cells = search.Within(steps);
            if (cells.Length == first)
                break;
            foreach (var cell in cells[first..])
                if (world.HasResource(HumanResource.Food, cell))
                    return 0.55 * steps;
            first = cells.Length;
        }
        return 0.55 * (18 + 4);
    }

    private static bool CanAssociate(HumanAgent human) => !human.HasThreat && human.Needs.Fatigue < 0.8;
    private static bool CanJoin(HumanAgent human, HumanSettlement group) => DistanceToStockpile(human, group) <= 12
        && human.Motion.Search().Within(12).Contains(group.Stockpile);
    private static double DistanceToStockpile(HumanAgent human, HumanSettlement group) =>
        human.Motion.Position.DistanceTo(HumanMotion.Anchor(group.Stockpile));
    private static double Distance(HumanAgent first, HumanAgent second) =>
        first.Motion.Position.DistanceTo(second.Motion.Position);
}
