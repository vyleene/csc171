using System;
using System.Collections.Generic;
using Godot;

namespace Kinfield.People;

internal enum HumanResource { Food, Wood, Stone, Tree }
internal enum HumanActionStatus { Success, Failure, Cancelled }
internal readonly record struct HumanOutcome(HumanActionKind Action, HumanActionStatus Status, Vector2I Target,
    double EndedAt, double Duration, double Distance, int InventoryDelta, double AttemptFatigue);

internal sealed class HumanMemory(double recallSeconds = 120)
{
    private readonly OrderedDictionary<Vector2I, (double At, bool Available)>[] _resources = [new(), new(), new()];
    private readonly OrderedDictionary<int, (double At, Vector2 Position)> _threats = new();
    private readonly OrderedDictionary<Vector2I, double> _blocked = new();
    private readonly Queue<HumanOutcome> _outcomes = new();

    internal double Now { get; set; }
    internal IReadOnlyCollection<HumanOutcome> Outcomes => _outcomes;

    internal void Observe(HumanResource resource, Vector2I cell, bool available)
        => Remember(resource, cell, available, Now);

    private void Remember(HumanResource resource, Vector2I cell, bool available, double at)
    {
        var sites = _resources[(int)resource];
        if (!sites.Remove(cell) && !available)
            return;
        if (sites.Count == 24)
            sites.RemoveAt(0);
        sites.Add(cell, (at, available));
    }

    internal void ForgetResources()
    {
        foreach (var sites in _resources)
            sites.Clear();
    }

    internal void ShareLocations(HumanMemory listener)
    {
        // Personal clocks start at birth. Transfer the sighting's age so a
        // repeated story cannot refresh old news or override newer observations.
        for (int i = 0; i < _resources.Length; i++)
        {
            var sites = _resources[i];
            for (int j = sites.Count - 1; j >= 0; j--)
            {
                var (cell, sighting) = sites.GetAt(j);
                double age = Now - sighting.At;
                if (!sighting.Available || age > recallSeconds || age > listener.RecallWindow)
                    continue;
                double at = listener.Now - age;
                if (!listener._resources[i].TryGetValue(cell, out var known) || known.At < at)
                    listener.Remember((HumanResource)i, cell, true, at);
                break;
            }
        }
    }

    private double RecallWindow => recallSeconds;

    internal bool Remembers(HumanResource resource, Vector2I cell) =>
        _resources[(int)resource].TryGetValue(cell, out var site) && site.Available && Now - site.At <= recallSeconds;

    internal IEnumerable<Vector2I> Remembered(HumanResource resource, Vector2I origin, int limit)
    {
        foreach (var (cell, site) in _resources[(int)resource])
        {
            var offset = (cell - origin).Abs();
            if (site.Available && Now - site.At <= recallSeconds && Math.Max(offset.X, offset.Y) <= limit && !IsBlocked(cell))
                yield return cell;
        }
    }

    internal void ObserveThreat(int id, Vector2 position)
    {
        if (_threats.TryGetValue(id, out var sighting)
            && HumanMotion.Cell(sighting.Position) == HumanMotion.Cell(position) && Now - sighting.At < 1)
        {
            _threats[id] = (sighting.At, position);
            return;
        }
        _threats.Remove(id);
        if (_threats.Count == 8)
            _threats.RemoveAt(0);
        _threats.Add(id, (Now, position));
    }

    internal void UpdateActiveThreats(List<Vector2> positions)
    {
        positions.Clear();
        for (int index = 0; index < _threats.Count;)
        {
            var sighting = _threats.GetAt(index).Value;
            if (Now - sighting.At > 12)
                _threats.RemoveAt(index);
            else
            {
                positions.Add(sighting.Position);
                index++;
            }
        }
    }

    internal bool IsBlocked(Vector2I tile) => _blocked.TryGetValue(tile, out double until) && Now < until;

    internal void Block(Vector2I tile)
    {
        _blocked.Remove(tile);
        if (_blocked.Count == 16)
            _blocked.RemoveAt(0);
        _blocked.Add(tile, Now + 5);
    }

    internal void Record(HumanOutcome outcome)
    {
        if (_outcomes.Count == 16)
            _outcomes.Dequeue();
        _outcomes.Enqueue(outcome);
    }
}
