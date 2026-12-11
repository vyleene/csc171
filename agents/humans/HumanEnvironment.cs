using System;
using System.Collections.Generic;
using Godot;

namespace Kinfield.People;

internal readonly record struct HumanSighting(int Id, Vector2 Position);

// A simulation fixture or future world adapter supplies terrain and live sites.
// Claims are shared by all humans in the environment; read queries don't mutate sites.
internal sealed class HumanEnvironment(Func<Vector2I, bool> walkable, int seed = 0)
{
    private readonly Dictionary<Vector2I, HumanAgent> _sites = [];
    private readonly Dictionary<int, HumanAgent> _hunters = [];
    private readonly List<HumanAgent> _humans = [];
    private readonly HumanFamilies _families = new(seed);
    private readonly HumanGroups _groups = new();
    private double _time;

    internal IReadOnlyList<HumanAgent> Humans => _humans;
    internal Func<Vector2I, bool> Walkable { get; } = walkable;
    internal Func<HumanResource, Vector2I, bool> HasResource { get; init; } = (_, _) => false;
    // A successful take returns the food kind or a nonempty material marker.
    internal Func<HumanResource, Vector2I, string> TakeResource { get; init; } = (_, _) => null;
    internal Func<Vector2, IEnumerable<HumanSighting>> Threats { get; init; } = _ => [];
    internal Func<Vector2, IEnumerable<HumanSighting>> Prey { get; init; } = _ => [];
    internal Func<int, Vector2?> ResolvePrey { get; init; } = _ => null;
    internal Func<int, bool> CapturePrey { get; init; } = _ => false;
    internal Func<Vector2I, bool> BirthSiteOpen { get; init; } = _ => true;
    internal Func<Vector2I, bool> StockpileSiteOpen { get; init; }

    internal int Register(HumanAgent human)
    {
        int id = _humans.Count;
        _humans.Add(human);
        return id;
    }

    internal void Advance(double delta)
    {
        if (delta <= 0)
            return;
        _time += delta;
        foreach (var human in Humans)
            human.Advance(delta);
        if (StockpileSiteOpen != null)
            _groups.Advance(this, _families, _time);
        _families.Advance(this, _time);
    }

    internal bool SiteOpen(Vector2I cell, HumanAgent actor) =>
        !_sites.TryGetValue(cell, out var owner) || owner == actor;

    internal bool ClaimSite(Vector2I cell, HumanAgent actor) => _sites.TryAdd(cell, actor);
    internal void ReleaseSite(Vector2I cell) => _sites.Remove(cell);
    internal bool PreyOpen(int id) => !_hunters.ContainsKey(id);
    internal bool ClaimPrey(int id, HumanAgent actor) => _hunters.TryAdd(id, actor);
    internal void ReleasePrey(int id) => _hunters.Remove(id);

    internal HashSet<Vector2I> Traffic(HumanAgent actor)
    {
        HashSet<Vector2I> traffic = [];
        foreach (var other in Humans)
        {
            if (other == actor || other.Death != HumanDeath.None)
                continue;
            traffic.Add(other.Motion.Tile);
            traffic.Add(other.Motion.StepTarget);
        }
        return traffic;
    }
}
