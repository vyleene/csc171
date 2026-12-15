using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Kinfield.People;

// A snapshot exists only while collecting study data. Never draw, rerun a search
// or retain mutable world references beyond the synchronous observer callback.
internal sealed class FamilyObservation
{
    internal readonly HumanVillage Village;
    internal readonly HumanAgent[] Members;
    internal readonly int Cooldown;
    internal readonly double Remaining;
    internal readonly Dictionary<string, int> Failed = [];
    internal readonly List<object> Pairs;
    private readonly List<string> _siteResults = [];
    internal readonly List<CandidateRow> Candidates = [];
    internal record CandidateRow(int mother, int father, int[] home, int[][] sites, double fitness, double weight);
    internal double Total;
    internal double? Draw, Probability;
    internal int? Mother, Father;
    internal int ReadyWomen, ReadyMen;
    private int _siteTests;

    internal static int[] Cell(Vector2I p) => [p.X, p.Y];

    internal FamilyObservation(HumanVillage village, HumanAgent[] people, double now, int cooldown, bool detailed)
    {
        Village = village;
        Members = people;
        Cooldown = cooldown;
        if (detailed) Pairs = [];
        if (village == null) { Fail("noVillage"); return; }
        Remaining = Math.Max(0, cooldown - (now - village.LastBirth));
        if (village.Beds <= people.Length) Fail("housing");
        if (Remaining > 0) Fail("villageCooldown");
        foreach (var person in people)
        {
            if (person.Life.Stage != HumanStage.Adult) Fail("age");
            if (person.HasThreat) Fail("threat");
            if (person.Needs.Health < 0.75) Fail("health");
            if (person.Needs.Hunger >= (people.Length <= 4 ? 0.68 : 0.60)) Fail("hunger");
            if (person.Needs.Fatigue >= 0.60) Fail("fatigue");
            if (now - person.LastBirth < (people.Length <= 4 ? 45 : 85)) Fail("parentCooldown");
            if (!HumanFamilies.Ready(person, people.Length, now)) continue;
            if (person.Female) ReadyWomen++; else ReadyMen++;
        }
        if (ReadyWomen == 0) Fail("noReadyMother");
        if (ReadyMen == 0) Fail("noReadyFather");
    }

    private void Fail(string reason) => Failed[reason] = Failed.GetValueOrDefault(reason) + 1;

    internal void Pair(HumanAgent a, HumanAgent b, bool related, bool capacity, bool open)
    {
        int ab = a.GreetingsWith(b), ba = b.GreetingsWith(a);
        double distance2 = a.Motion.Position.DistanceSquaredTo(b.Motion.Position);
        bool siteTest = open && !related && Math.Max(ab, ba) >= 2 && distance2 <= 16 && capacity;
        if (related) Fail("ancestry");
        if (Math.Max(ab, ba) < 2) Fail("bond");
        if (distance2 > 16) Fail("distance");
        if (!capacity) Fail("dependents");
        if (siteTest) _siteTests++;
        Pairs?.Add(new { mother = a.Id, father = b.Id, related, ab, ba, distance2, capacity, siteTest });
    }

    internal void RejectSite(HumanFamilies.PairStage stage, bool blocked)
    {
        string reason = blocked ? "route" : stage == HumanFamilies.PairStage.Home ? "birthTiles" : "noNearbyHome";
        Fail(reason);
        if (Pairs != null) _siteResults.Add(reason);
    }

    internal void Candidate(HumanAgent a, HumanAgent b, HumanVillage.Shelter home, List<Vector2I> tiles,
        double fitness, double weight)
    {
        if (Pairs != null) _siteResults.Add("eligible");
        Candidates.Add(new(a.Id, b.Id, Cell(home.Access), tiles.Select(Cell).ToArray(), fitness, weight));
    }

    internal void Finish(double total, double? draw, HumanAgent mother, HumanAgent father, double? probability)
    {
        Total = total;
        Draw = draw;
        Mother = mother?.Id;
        Father = father?.Id;
        Probability = probability;
    }

    internal object Detail() => new
    {
        residents = Members.Select(h => new
        {
            id = h.Id, h.Female, age = h.Life.Age, h.HasThreat, h.Needs.Health, h.Needs.Hunger, h.Needs.Fatigue,
            lastBirth = double.IsFinite(h.LastBirth) ? h.LastBirth : (double?)null,
            position = new[] { h.Motion.Position.X, h.Motion.Position.Y }, tile = Cell(h.Motion.Tile),
            parents = h.Parents.Select(p => p.Id), home = h.Home == null ? null : Cell(h.Home.Access),
        }),
        homes = Village?.Homes.Select(h => new { access = Cell(h.Access), h.Tier, h.Beds }),
        pairs = Pairs, siteTests = _siteTests, siteResults = _siteResults,
        candidates = Candidates.Select(c => new { c.mother, c.father, c.home, c.sites, c.fitness, c.weight,
            probability = c.weight / Total }),
    };
}
