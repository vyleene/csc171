#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Chunks;
using Kind = Kinfield.People.HumanActionKind;
using T = Kinfield.People.HumanTrait;

namespace Kinfield.People;

// Track the same founder cohort in both arms, including deaths and childless adults.
// Keep experiment telemetry outside the saved simulation and its random streams.
public sealed partial class AdaptationChecks : RefCounted
{
    private sealed class Observation(HumanAgent person)
    {
        internal readonly HumanAgent Person = person;
        internal readonly HashSet<Vector2I> Tiles = [];
        internal double Moving, Distance, TravelCost, Rest, Visits, Threats, HomeDistance, HousedTime, Damage;
        internal int Meals, Work, Defenses, Deliveries, Treatments, Children;
        private Vector2 _position = person.Motion.Position;
        private double _hp = person.Needs.HP.Current;
        private double _last;

        internal void Tick(double dt)
        {
            if (Person.Death != HumanDeath.None)
            {
                Damage += _hp;
                _hp = 0;
                return;
            }
            if (Person.Memory.Now <= _last) return;
            Damage += Math.Max(0, _hp - Person.Needs.HP.Current);
            _hp = Person.Needs.HP.Current;
            Tiles.Add(Person.Motion.Tile);
            double distance = Person.Motion.Position.DistanceTo(_position);
            _position = Person.Motion.Position;
            if (distance > 0)
            {
                Moving += dt;
                Distance += distance;
                TravelCost += HumanNeeds.TravelFatigue(distance, Person.TravelStamina);
            }
            if (Person.TestResting) Rest += dt;
            if (Person.TestVisiting) Visits += dt;
            if (Person.HasThreat) Threats += dt;
            if (Person.Home is { Complete: true } home)
            {
                HousedTime += dt;
                HomeDistance += dt * Person.Motion.Tile.DistanceTo(home.Access);
            }
            foreach (var outcome in Person.Memory.Outcomes)
            {
                if (outcome.EndedAt <= _last) continue;
                if (outcome.Status != HumanActionStatus.Success) continue;
                if (outcome.Action == Kind.Eat) Meals++;
                if (outcome.Action == Kind.Fight) Defenses++;
                if (outcome.Action == Kind.StockPantry) Deliveries++;
                if (outcome.Action == Kind.TreatWounds) Treatments++;
                if (HumanGenetics.NetValue(outcome.Action, outcome.InventoryDelta) > 0) Work++;
            }
            _last = Person.Memory.Now;
        }
    }

    public bool Measure(WorldChunks world, int years, string pressure)
    {
        var env = world.GetHumans().Environment;
        if (!Enum.TryParse<Pressure>(pressure, true, out var selected) || !Enum.IsDefined(selected))
            return false;
        env.Pressures = selected;
        var founders = env.Humans.Select(h => new Observation(h)).ToArray();
        var exposure = new Dictionary<RegionType, int>();
        int largeVillage = 0, foothills = 0;
        const double dt = 1.0 / 30;
        for (int tick = 0; tick < years * HumanLife.SecondsPerYear * 30; tick++)
        {
            world.AdvanceSimulation(dt);
            foreach (var row in founders)
            {
                row.Tick(dt);
                if (row.Person.Death != HumanDeath.None) continue;
                var region = env.RegionAt(row.Person.Motion.Tile);
                exposure[region] = exposure.GetValueOrDefault(region) + 1;
                if (env.MountainTrail(row.Person.Motion.Tile)) foothills++;
                if (row.Person.Village is { UseLocalPantries: true }) largeVillage++;
            }
        }
        foreach (var child in env.Humans)
            foreach (var parent in child.Parents)
                if (parent.Id < founders.Length) founders[parent.Id].Children++;
        GD.Print("Founder person-seconds: " + string.Join(", ", exposure.Select(p => $"{p.Key} {p.Value * dt:F1}"))
            + $"; foothills {foothills * dt:F1}; large village {largeVillage * dt:F1}");
        GD.Print("Founder means: n, alive, health, net, children, meals, work, restSec, tiles, threatSec, homeDist, contacts, visitSec, defenses, HP lost, deliveries, care, movingSec/tile, fatigue/tile");
        Report("All", founders);
        // Group by the pre-treatment chromosome, never by who survived.
        foreach (var gene in HumanAttributes.Genes)
        {
            Report($"{gene} <50", founders.Where(o => o.Person.Attributes[gene] < 50).ToArray());
            Report($"{gene} >=50", founders.Where(o => o.Person.Attributes[gene] >= 50).ToArray());
        }
        foreach (var trait in new[] { T.Strong, T.Swift, T.Sluggish, T.Adventurous, T.Homebody,
                     T.Workaholic, T.Lazy, T.Outgoing, T.Reserved, T.Brave, T.Coward })
            Report(trait.ToString(), founders.Where(o => o.Person.Traits.Has(trait)).ToArray());
        return true;
    }

    private static void Report(string name, Observation[] rows)
    {
        if (rows.Length == 0) { GD.Print($"{name}: n=0"); return; }
        double distance = rows.Sum(r => r.Distance);
        double[] means = [rows.Average(r => r.Person.Needs?.Health ?? 0), rows.Average(r => r.Person.NetValue),
            rows.Average(r => r.Children), rows.Average(r => r.Meals), rows.Average(r => r.Work),
            rows.Average(r => r.Rest), rows.Average(r => r.Tiles.Count), rows.Average(r => r.Threats),
            rows.Sum(r => r.HomeDistance) / rows.Sum(r => r.HousedTime), rows.Average(r => r.Person.TestContacts),
            rows.Average(r => r.Visits), rows.Average(r => r.Defenses), rows.Average(r => r.Damage), rows.Average(r => r.Deliveries),
            rows.Average(r => r.Treatments), rows.Sum(r => r.Moving) / distance, rows.Sum(r => r.TravelCost) / distance];
        GD.Print($"{name}: {rows.Length}, {rows.Count(r => r.Person.Death == HumanDeath.None)}, " +
            string.Join(", ", means.Select(v => double.IsFinite(v) ? v.ToString("0.####") : "n/a")));
    }
}

internal sealed partial class HumanAgent
{
    internal bool TestVisiting => _active?.Plan.Visit != null;
    internal bool TestResting => _active is { Phase: Phase.Work, Plan.Kind: Kind.Rest or Kind.ShelterRest };
    [NonSerialized] private int _finalContacts;
    partial void CaptureFinalObservations() => _finalContacts = TestContacts;
    internal int TestContacts => _relationships?.Values.Count(b => b.Greetings > 0) ?? _finalContacts;
}
#endif
