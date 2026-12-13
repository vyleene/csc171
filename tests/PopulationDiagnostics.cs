using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Godot;
using Kinfield.Entities;
using Kinfield.People;
using Stage = Kinfield.People.HumanFamilies.PairStage;

namespace Kinfield.Tests;

// All exhaustive scans and retained observations live in the headless test harness.
internal sealed class PopulationDiagnostics(HumanEnvironment world)
{
    internal sealed record Skills(int Gathering, int Woodcraft, int Farming, int Construction, int Husbandry);
    internal sealed record Profile(long Id, string Origin, double Time, string Sex, long? Mother, long? Father,
        int Depth, HumanAttributes Attributes, string Mask, Skills InitialSkills, double? End = null, string Death = null);

    internal sealed class FamilyCheck
    {
        public double Time { get; init; }
        public int? VillageX { get; init; }
        public int? VillageY { get; init; }
        public int Living { get; init; }
        public int Members { get; init; }
        public int Beds { get; init; }
        public int ReadyFemales { get; init; }
        public int ReadyMales { get; init; }
        public int AdultPairs { get; init; }
        public int Housing { get; init; }
        public int VillageCooldown { get; init; }
        public int Needs { get; init; }
        public int ParentCooldown { get; init; }
        public int Ancestry { get; set; }
        public int Bond { get; set; }
        public int Proximity { get; set; }
        public int Dependents { get; set; }
        public int Home { get; set; }
        public int FeasiblePairs { get; set; }
        public long? Mother { get; set; }
        public long? Father { get; set; }
        public int LitterSize { get; set; }
    }

    internal readonly List<FamilyCheck> Checks = [];
    private readonly List<Profile> _entries = [];
    private readonly Dictionary<long, int> _depths = [];
    private int _eventIndex;
    private int _livingSamples, _hungrySamples;
    private readonly List<object> _familyEvents = [];
    private readonly Dictionary<long, int> _adulthood = [], _firstBond = [];
    private readonly HashSet<(long, long)> _feasible = [], _separated = [];
    private readonly Dictionary<(long, long), bool> _compatibility = [];

    private static object Location(Vector2I tile) => new { tile.X, tile.Y };

    private static int? Steps(HumanAgent person, Vector2I site)
    {
        var route = person.Motion.Search().RouteTo(site, HumanExchange.Range);
        return route.Count == 0 && person.Motion.Tile != site ? null : route.Count;
    }

    private static object Traveller(HumanAgent person, Vector2I site) => new
    {
        Tile = Location(person.Motion.Tile), Steps = Steps(person, site),
        person.Needs.Hunger, person.Needs.Fatigue, Task = person.Action?.ToString() ?? "None",
        person.HasThreat,
    };

    private sealed class VisitTrace(double start, HumanAgent visitor, HumanAgent host)
    {
        public double Start => start;
        public long Visitor => visitor.PopulationId;
        public long Host => host.PopulationId;
        public int InitialGreetings { get; } = visitor.GreetingsWith(host);
        public int Greetings { get; set; } = visitor.GreetingsWith(host);
        public double? Arrival { get; set; }
        public double? Meeting { get; set; }
        public double? End { get; set; }
        internal HumanExchange.Barrier Furthest;
        public string Barrier => Furthest.ToString();
        public string Outcome { get; set; } = "Open";
        public object Source { get; } = Location(visitor.GuestVisit.Source.Stockpile);
        public object Destination { get; } = Location(visitor.GuestVisit.Destination.Stockpile);
        public object Site { get; } = Location(visitor.GuestVisit.MeetingSite);
        public int? GuestStockpileSteps { get; } = Steps(visitor, visitor.GuestVisit.Destination.Stockpile);
        public int? HostStockpileSteps { get; } = Steps(host, visitor.GuestVisit.Destination.Stockpile);
        public List<object> Travel { get; } = [];
        private double _nextSample;

        internal void Sample(double now, HumanExchange.Visit visit, string stage, bool terminal = false)
        {
            if (!terminal && now < _nextSample) return;
            var site = visit.MeetingSite;
            Travel.Add(new { Time = now, Stage = stage, Guest = Traveller(visitor, site), Host = Traveller(host, site) });
            _nextSample = now + 5;
        }
    }
    private readonly List<VisitTrace> _visits = [];
    private readonly Dictionary<HumanAgent, VisitTrace> _pending = [];

    internal void RecordEvent(string kind, HumanAgent first, HumanAgent second)
    {
        _familyEvents.Add(new { Time = world.Time, Kind = kind, First = first.PopulationId, Second = second.PopulationId });
        if (kind == "Visit")
        {
            var trace = new VisitTrace(world.Time, first, second);
            trace.Sample(world.Time, first.GuestVisit, "Invitation");
            _visits.Add(trace);
            _pending.Add(first, trace);
        }
    }

    internal void ObserveVisit(HumanAgent visitor, HumanExchange.Visit visit, HumanExchange.Barrier? barrier)
    {
        var trace = _pending[visitor];
        trace.Sample(world.Time, visit, barrier?.ToString() ?? "Closed",
            barrier is null or HumanExchange.Barrier.Moved);
        trace.Greetings = visitor.GreetingsWith(visit.Host);
        if (barrier is { } stage)
        {
            if (stage > trace.Furthest) trace.Furthest = stage;
            if (stage > HumanExchange.Barrier.Travel) trace.Arrival ??= world.Time;
            if (stage > HumanExchange.Barrier.HostAway) trace.Meeting ??= world.Time;
            if (stage != HumanExchange.Barrier.Moved) return;
        }
        trace.Outcome = barrier != null ? "Moved" : world.Time >= visit.Until ? "Expired" : "Invalidated";
        trace.End = world.Time;
        _pending.Remove(visitor);
    }

    private readonly List<object> _locations = [];

    private void SampleAdults(int second)
    {
        var adults = world.Humans.Where(h => h.Death == HumanDeath.None && h.Life.Stage == HumanStage.Adult).ToArray();
        if (second is 1400 or 3600 or 7200)
            _locations.Add(new
            {
                Second = second,
                Adults = adults.Select(h => new
                {
                    Id = h.PopulationId, Tile = Location(h.Motion.Tile),
                    Village = h.Village == null ? null : Location(h.Village.Stockpile),
                    Partners = adults.Where(other => world.Families.Compatible(h, other))
                        .Select(other => other.PopulationId).ToArray(),
                }).ToArray(),
            });
        foreach (var adult in adults)
            _adulthood.TryAdd(adult.PopulationId, adult.Parents.Count == 0 ? 0 : second);
        foreach (var female in adults)
        {
            if (!female.Female) continue;
            bool local = false;
            foreach (var male in adults)
            {
                if (male.Female) continue;
                var key = (female.PopulationId, male.PopulationId);
                if (!_compatibility.TryGetValue(key, out var compatible))
                    _compatibility[key] = compatible = world.Families.Compatible(female, male);
                if (!compatible) continue;
                if (female.Village != null && female.Village == male.Village) local = true;
                if (female.GreetingsWith(male) < 2) continue;
                _firstBond.TryAdd(female.PopulationId, second);
                _firstBond.TryAdd(male.PopulationId, second);
            }
            if (local || female.Village == null) continue;
            foreach (var male in adults)
                if (!male.Female && male.Village != null && male.Village != female.Village
                    && _compatibility[(female.PopulationId, male.PopulationId)])
                    _separated.Add((female.PopulationId, male.PopulationId));
        }
    }
    private readonly List<object> _construction = [];
    private readonly Dictionary<HumanVillage, (int Hall, int Beds, HumanVillage.Construction Project, int Stage)> _last = [];

    // Sample once per simulated second, including agents outside villages.
    internal void SampleSettlement(int second)
    {
        SampleAdults(second);
        foreach (var person in world.Humans)
        {
            if (person.Death != HumanDeath.None) continue;
            _livingSamples++;
            if (person.Needs.Hunger >= 0.95) _hungrySamples++;
        }
        foreach (var village in world.Villages)
        {
            var project = village.Pending;
            var state = (Hall: village.TownHall?.Tier ?? 0, village.Beds, Project: project, Stage: project?.Stages ?? 0);
            if (_last.TryGetValue(village, out var previous) && previous == state && second % 60 != 0)
                continue;
            _last[village] = state;
            _construction.Add(new
            {
                Second = second, village.FoundingSite.X, village.FoundingSite.Y, state.Hall, state.Beds,
                Pending = project == null ? null : project.Building is HumanVillage.Shelter ? "house" : "hall",
                state.Stage, village.Shared.Food, village.Shared.Wood, village.Shared.Stone,
                Adults = world.Humans.Count(h => h.Village == village && h.Life.Stage == HumanStage.Adult && h.Death == HumanDeath.None),
            });
        }
    }

    private int CompatiblePairs()
    {
        var adults = world.Humans.Where(h => h.Death == HumanDeath.None && h.Village != null
            && h.Life.Stage == HumanStage.Adult).ToArray();
        return adults.Where(h => h.Female).Sum(mother => adults.Count(father => !father.Female
            && mother.Village == father.Village && world.Families.Compatible(mother, father)));
    }

    // Humans are appended in ledger order. Capture newborns before their first action.
    internal void CaptureEntries()
    {
        while (_entries.Count < world.Humans.Count)
        {
            var human = world.Humans[_entries.Count];
            var events = world.Ledger.Events;
            while (_eventIndex < events.Count && events[_eventIndex].Id != human.PopulationId)
                _eventIndex++;
            if (_eventIndex == events.Count)
                throw new InvalidOperationException($"Missing entry for human #{human.PopulationId}.");
            var entry = events[_eventIndex++];
            int depth = entry.Kind == "birth" ? 1 + Math.Max(_depths[entry.Mother], _depths[entry.Father]) : 0;
            _depths.Add(entry.Id, depth);
            _entries.Add(Snapshot(human, entry, depth));
        }
    }

    internal static Profile Snapshot(HumanAgent human, PopulationLedger.Event entry, int depth)
    {
        var skills = human.Skills;
        return new(entry.Id, entry.Detail, entry.Time, entry.Female ? "female" : "male",
            entry.Mother == 0 ? null : entry.Mother, entry.Father == 0 ? null : entry.Father,
            depth, human.Attributes, $"0x{(ulong)human.Traits:X16}",
            new(skills[HumanSkill.Gathering], skills[HumanSkill.Woodcraft], skills[HumanSkill.Farming],
                skills[HumanSkill.Construction], skills[HumanSkill.Husbandry]));
    }

    internal void Observe(HumanFamilies families, HumanVillage village, HumanAgent[] members, double now)
    {
        int living = world.Humans.Count(h => h.Death == HumanDeath.None);
        if (village == null)
        {
            Checks.Add(new() { Time = now, Living = living });
            return;
        }

        int PairCount(HumanAgent[] people)
        {
            int females = people.Count(h => h.Female);
            return females * (people.Length - females);
        }

        var adults = members.Where(h => h.Life.Stage == HumanStage.Adult).ToArray();
        var healthy = adults.Where(h => HumanFamilies.MeetsNeeds(h, members.Length)).ToArray();
        var ready = healthy.Where(h => HumanFamilies.Ready(h, members.Length, now)).ToArray();
        int housing = HumanFamilies.HasRoom(village, members.Length) ? PairCount(adults) : 0;
        int cooldown = HumanFamilies.VillageCooldownPassed(village, now) ? housing : 0;
        var check = new FamilyCheck
        {
            Time = now, VillageX = village.FoundingSite.X, VillageY = village.FoundingSite.Y,
            Living = living, Members = members.Length, Beds = village.Beds,
            ReadyFemales = ready.Count(h => h.Female), ReadyMales = ready.Count(h => !h.Female),
            AdultPairs = PairCount(adults), Housing = housing, VillageCooldown = cooldown,
            Needs = cooldown == 0 ? 0 : PairCount(healthy),
            ParentCooldown = cooldown == 0 ? 0 : PairCount(ready),
        };
        Checks.Add(check);
        if (check.ParentCooldown == 0)
            return;

        foreach (var mother in ready.Where(h => h.Female))
        foreach (var partner in ready.Where(h => !h.Female))
        {
            var stage = families.EvaluatePair(world, mother, partner, members, village, out _, out _);
            if (stage >= Stage.Ancestry) check.Ancestry++;
            if (stage >= Stage.Bond) check.Bond++;
            if (stage >= Stage.Proximity) check.Proximity++;
            if (stage >= Stage.Dependents) check.Dependents++;
            if (stage >= Stage.Home) check.Home++;
            if (stage != Stage.Tiles) continue;
            check.FeasiblePairs++;
            if (_feasible.Add((mother.PopulationId, partner.PopulationId)))
                RecordEvent("Feasible", mother, partner);
            check.Mother ??= mother.PopulationId;
            check.Father ??= partner.PopulationId;
        }
    }

    internal Profile[] Profiles()
    {
        var deaths = world.Ledger.Events.Where(e => e.Kind == "death").ToDictionary(e => e.Id);
        return _entries.Select(p => deaths.TryGetValue(p.Id, out var e)
            ? p with { End = e.Time, Death = e.Detail } : p).ToArray();
    }

    // Match observations to the actual commits, including simultaneous births in different villages.
    internal void VerifyLitters()
    {
        var litters = _entries.Where(p => p.Origin == "Birth").GroupBy(p => (p.Time, p.Mother, p.Father))
            .ToDictionary(g => g.Key, g => g.Count());
        foreach (var check in Checks.Where(c => c.FeasiblePairs > 0))
        {
            if (!litters.Remove((check.Time, check.Mother, check.Father), out int count) || count is < 1 or > 3)
                throw new InvalidOperationException($"First feasible pair did not match a litter at {check.Time}.");
            if (!world.LegacyHousing && check.Members + count > check.Beds)
                throw new InvalidOperationException($"Litter exceeded completed beds at {check.Time}.");
            check.LitterSize = count;
        }
        if (litters.Count > 0)
            throw new InvalidOperationException("A birth occurred without a feasible pair.");
    }

    internal void Write(string path, string seed, Vector2I dimensions, int seconds, int hz,
        int founders, List<Profile> placements, bool verified, bool grouped)
    {
        var assembly = typeof(PopulationDiagnostics).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        // The original Windows fixtures used CRLF and UTF-8 without a BOM.
        using var csv = new StringWriter { NewLine = "\r\n" };
        world.Ledger.WriteCsv(csv);
        var run = new
        {
            RunId = Guid.NewGuid(), Commit = version?.Split('+').ElementAtOrDefault(1),
            Build = assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration,
            AssemblyId = assembly.ManifestModule.ModuleVersionId,
            Godot = Engine.GetVersionInfo()["string"].AsString(), DotNet = System.Environment.Version.ToString(),
            SimulationVersion = world.LegacyHousing ? "non-ga-v2" : world.Families.Policy switch
            {
                FamilyPolicy.Control => "non-ga-v3",
                FamilyPolicy.Visits => "non-ga-v4-visits",
                FamilyPolicy.Kinship => "non-ga-v4-kinship",
                FamilyPolicy.Meetings => grouped ? "non-ga-v4-groups" : "non-ga-v4-meetings",
                FamilyPolicy.Routes => grouped ? "non-ga-v4-routes-groups" : "non-ga-v4-routes",
                _ => "non-ga-v4",
            },
            CharacteristicVersion = HumanCharacteristicSeeds.Version, Seed = seed, Width = dimensions.X, Height = dimensions.Y,
            Seconds = seconds, Hz = hz, Founders = founders, VerifiedReplay = verified,
            LivingSamples = _livingSamples, HungrySamples = _hungrySamples, CompatiblePairsAtEnd = CompatiblePairs(),
            Adulthood = _adulthood, FirstBond = _firstBond, FamilyEvents = _familyEvents,
            SeparatedPairs = _separated.Count, Visits = _visits, AdultLocations = _locations,
            Construction = _construction,
            LifecycleSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(csv.ToString()))),
            PlacementProbe = placements, Humans = Profiles(), FamilyChecks = Checks,
        };
        using var output = File.Create(path);
        JsonSerializer.Serialize(output, run);
    }
}
