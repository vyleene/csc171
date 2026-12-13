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
    internal readonly record struct Skills(int Gathering, int Woodcraft, int Farming, int Construction, int Husbandry,
        int Diplomacy, int Hunting, int Provisioning, int Medicine);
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
        public int CompatibleAnywhere { get; set; }
        public int CompatibleLocal { get; set; }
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
    private readonly Random _selection = new(world.Families.SelectionSeed);
    private readonly List<object> _selections = [];
    private readonly List<Profile> _entries = [];
    private readonly Dictionary<long, int> _depths = [];
    private int _eventIndex;
    private int _livingSamples, _hungrySamples;
    private readonly List<object> _familyEvents = [];
    private readonly Dictionary<long, int> _adulthood = [], _firstBond = [];
    private readonly Dictionary<long, int> _firstEncounter = [], _firstHome = [];
    private readonly Dictionary<long, double> _firstChild = [];
    private readonly Dictionary<long, HashSet<long>> _lines = [];
    private readonly HashSet<long> _movers = [];
    private readonly Dictionary<string, HashSet<(long, long)>> _pairsByBarrier = [];
    private readonly List<object> _intervals = [];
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
        if (kind == "Move") _movers.Add(first.PopulationId);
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
        if (second is 1404 or 3600 or 7200 or 14400)
        {
            var living = world.Humans.Where(h => h.Death == HumanDeath.None).ToArray();
            var pairs = (from f in adults where f.Female
                         from m in adults where world.Families.Compatible(f, m)
                         select (f, m)).ToArray();
            _locations.Add(new
            {
                Second = second,
                Children = living.Count(h => h.Life.Stage == HumanStage.Child),
                Elders = living.Count(h => h.Life.Stage == HumanStage.Elder),
                FounderLines = living.Where(h => h.Parents.Count > 0)
                    .SelectMany(h => _lines[h.PopulationId]).Distinct().Order().ToArray(),
                Anywhere = pairs.Length,
                Local = pairs.Count(p => p.f.Village != null && p.f.Village == p.m.Village),
                Ready = ReadyPairs(),
                Adults = adults.Select(h => new
                {
                    Id = h.PopulationId, Tile = Location(h.Motion.Tile),
                    Village = h.Village == null ? null : Location(h.Village.Stockpile),
                    Partners = adults.Where(other => world.Families.Compatible(h, other))
                        .Select(other => other.PopulationId).ToArray(),
                }).ToArray(),
            });
        }
        foreach (var adult in adults)
        {
            _adulthood.TryAdd(adult.PopulationId, adult.Parents.Count == 0 ? 0 : second);
            if (adult.Home != null) _firstHome.TryAdd(adult.PopulationId, second);
        }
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
                int greetings = female.GreetingsWith(male);
                if (greetings == 0) continue;
                _firstEncounter.TryAdd(female.PopulationId, second);
                _firstEncounter.TryAdd(male.PopulationId, second);
                if (greetings < 2) continue;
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

    // A point-in-time probe, independent of the three-second decision clock.
    private int ReadyPairs()
    {
        int count = 0;
        foreach (var group in world.Humans.Where(h => h.Death == HumanDeath.None && h.Village != null)
            .GroupBy(h => h.Village))
        {
            var members = group.ToArray();
            if (!HumanFamilies.HasRoom(group.Key, members.Length)
                || !HumanFamilies.VillageCooldownPassed(group.Key, world.Time)) continue;
            var ready = members.Where(h => HumanFamilies.Ready(h, members.Length, world.Time)).ToArray();
            foreach (var f in ready.Where(h => h.Female))
            foreach (var m in ready.Where(h => !h.Female))
                if (world.Families.EvaluatePair(world, f, m, members, group.Key, out _, out _) == Stage.Tiles)
                    count++;
        }
        return count;
    }
    private readonly List<object> _construction = [];
    private readonly Dictionary<(HumanWork Job, HumanWork? Task), int> _jobSamples = [];
    private readonly Dictionary<string, int> _serviceSeconds = [];
    private readonly Dictionary<(HumanStage Stage, HumanActionKind? Action, bool Stocked), int> _severeHunger = [];
    private readonly Dictionary<long, double> _lastFoodSample = [];
    private int _pantryMeals;
    private readonly Dictionary<HumanVillage, (int Hall, int Beds, HumanVillage.Construction Project, int Stage)> _last = [];

    // Sample once per simulated second, including agents outside villages.
    internal void SampleSettlement(int second)
    {
        SampleAdults(second);
        foreach (var person in world.Humans)
        {
            bool employed = world.UseVillageJobs && person.Village != null && person.Death == HumanDeath.None
                && person.Life.Stage == HumanStage.Adult;
            if (person.Job.HasValue != employed)
                throw new InvalidOperationException($"Unexpected job status for #{person.PopulationId}.");
            if (person.Job is { } job)
            {
                var key = (job, person.Village.Jobs.ClaimedBy(person));
                _jobSamples[key] = _jobSamples.GetValueOrDefault(key) + 1;
                if (person.Action is HumanActionKind.MilkCow or HumanActionKind.CollectEggs or HumanActionKind.TreatWounds
                    or HumanActionKind.FetchProvisions or HumanActionKind.StockPantry)
                {
                    string action = person.Action.Value.ToString();
                    _serviceSeconds[action] = _serviceSeconds.GetValueOrDefault(action) + 1;
                }
            }
            // Each memory clock starts at birth and stops at death. Include a
            // delivery just before death once, even at a fractional tick rate.
            double since = _lastFoodSample.GetValueOrDefault(person.PopulationId);
            if (person.Memory.Now > since)
            {
                foreach (var outcome in person.Memory.Outcomes)
                    if (outcome.EndedAt > since && outcome.Action == HumanActionKind.StockPantry
                        && outcome.Status == HumanActionStatus.Success)
                        _pantryMeals -= outcome.InventoryDelta;
                _lastFoodSample[person.PopulationId] = person.Memory.Now;
            }
            if (person.Death != HumanDeath.None) continue;
            if (!person.Motion.Position.IsFinite() || !Bounded(person.Needs.Hunger)
                || !Bounded(person.Needs.Fatigue) || !Bounded(person.Needs.Health))
                throw new InvalidOperationException($"Invalid position or vitals for #{person.PopulationId}.");
            _livingSamples++;
            if (person.Needs.Hunger >= 0.95)
            {
                _hungrySamples++;
                var key = (person.Life.Stage, person.Action, person.Village?.Shared.Food > 0);
                _severeHunger[key] = _severeHunger.GetValueOrDefault(key) + 1;
            }
        }
        static bool Bounded(double value) => value is >= 0 and <= 1;
        if (second % 1800 == 0)
            _intervals.Add(new { Second = second, Alive = world.Humans.Count(h => h.Death == HumanDeath.None),
                RetainedDead = world.Humans.Count(h => h.Death != HumanDeath.None),
                Births = _entries.Count(p => p.Origin == "Birth"), _livingSamples, _hungrySamples });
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
                Residents = world.Humans.Count(h => h.Village == village && h.Death == HumanDeath.None),
                PantryFood = village.Homes.Sum(home => home.Stored.Food),
                village.FarmPlotCount,
                Growing = world.Farms.Plots.Values.Count(p => p.Village == village && p.Stage == FarmStage.Growing),
                Ripe = world.Farms.Plots.Values.Count(p => p.Village == village && p.Stage == FarmStage.Ripe),
                Farmers = village.Jobs.Assigned(HumanWork.Farming),
                Keepers = village.Jobs.Assigned(HumanWork.Livestock),
                Foragers = village.Jobs.Assigned(HumanWork.Foraging),
                Gatherers = village.Jobs.Assigned(HumanWork.Materials),
                Builders = village.Jobs.Assigned(HumanWork.Construction),
                Provisioners = village.Jobs.Assigned(HumanWork.Provisioning),
                Medics = village.Jobs.Assigned(HumanWork.Medicine),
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
            var profile = Snapshot(human, entry, depth);
            if (profile.InitialSkills != default
                || HumanTraits.Catalog.Any(t => human.Traits.Has(t.Trait) && human.Traits.Has(t.Opposite))
                || typeof(HumanAttributes).GetProperties().Any(p => p.GetValue(human.Attributes) is byte b && b > 100))
                throw new InvalidOperationException($"Invalid starting profile #{entry.Id}.");
            if (depth == 0) _lines[entry.Id] = [entry.Id];
            else
            {
                if (human.Parents.Count != 2 || human.Parents.Any(p => p.Death != HumanDeath.None
                        || p.Life.Stage != HumanStage.Adult)
                    || !world.Families.Compatible(human.Parents[0], human.Parents[1]))
                    throw new InvalidOperationException($"Invalid parents for #{entry.Id}.");
                _lines[entry.Id] = [.. _lines[entry.Mother], .. _lines[entry.Father]];
                _firstChild.TryAdd(entry.Mother, entry.Time);
                _firstChild.TryAdd(entry.Father, entry.Time);
            }
            _entries.Add(profile);
        }
    }

    internal static Profile Snapshot(HumanAgent human, PopulationLedger.Event entry, int depth)
    {
        var skills = human.Skills;
        return new(entry.Id, entry.Detail, entry.Time, entry.Female ? "female" : "male",
            entry.Mother == 0 ? null : entry.Mother, entry.Father == 0 ? null : entry.Father,
            depth, human.Attributes, $"0x{(ulong)human.Traits:X16}",
            new(skills[HumanSkill.Gathering], skills[HumanSkill.Woodcraft], skills[HumanSkill.Farming],
                skills[HumanSkill.Construction], skills[HumanSkill.Husbandry], skills[HumanSkill.Diplomacy],
                skills[HumanSkill.Hunting], skills[HumanSkill.Provisioning], skills[HumanSkill.Medicine]));
    }

    internal void Observe(HumanFamilies families, HumanVillage village, HumanAgent[] members, double now)
    {
        int living = world.Humans.Count(h => h.Death == HumanDeath.None);
        var allAdults = world.Humans.Where(h => h.Death == HumanDeath.None && h.Life.Stage == HumanStage.Adult).ToArray();
        int anywhere = allAdults.Where(f => f.Female).Sum(f => allAdults.Count(m => families.Compatible(f, m)));
        if (village == null)
        {
            Checks.Add(new() { Time = now, Living = living, CompatibleAnywhere = anywhere });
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
            CompatibleAnywhere = anywhere,
            CompatibleLocal = adults.Where(f => f.Female).Sum(f => adults.Count(m => families.Compatible(f, m))),
            Needs = cooldown == 0 ? 0 : PairCount(healthy),
            ParentCooldown = cooldown == 0 ? 0 : PairCount(ready),
        };
        Checks.Add(check);
        List<(long Mother, long Father, double Fitness)> candidates = [];
        foreach (var mother in adults.Where(h => h.Female))
        foreach (var partner in adults.Where(h => !h.Female))
        {
            var key = (mother.PopulationId, partner.PopulationId);
            string barrier = housing == 0 ? "Housing" : cooldown == 0 ? "VillageCooldown"
                : !healthy.Contains(mother) || !healthy.Contains(partner) ? "Needs"
                : !ready.Contains(mother) || !ready.Contains(partner) ? "ParentCooldown" : null;
            if (barrier != null)
            {
                Track(barrier, key);
                continue;
            }
            var stage = families.EvaluatePair(world, mother, partner, members, village, out _, out _);
            Track(stage == Stage.Tiles ? "Passed" : ((Stage)((int)stage + 1)).ToString(), key);
            if (stage >= Stage.Ancestry) check.Ancestry++;
            if (stage >= Stage.Bond) check.Bond++;
            if (stage >= Stage.Proximity) check.Proximity++;
            if (stage >= Stage.Dependents) check.Dependents++;
            if (stage >= Stage.Home) check.Home++;
            if (stage != Stage.Tiles) continue;
            check.FeasiblePairs++;
            candidates.Add((mother.PopulationId, partner.PopulationId, HumanGenetics.PairFitness(mother, partner)));
            if (_feasible.Add((mother.PopulationId, partner.PopulationId)))
            {
                RecordEvent("Feasible", mother, partner);
                if (_movers.Contains(key.Item1) || _movers.Contains(key.Item2))
                    RecordEvent("FirstFeasibleAfterMove", mother, partner);
            }
        }
        if (candidates.Count > 0)
            PredictSelection(check, candidates);
        void Track(string barrier, (long, long) pair)
        {
            if (!_pairsByBarrier.TryGetValue(barrier, out var pairs)) _pairsByBarrier[barrier] = pairs = [];
            pairs.Add(pair);
        }
    }

    // Replay the selection stream independently, before any newborn changes the village.
    // Subtract probabilities in enumeration order instead of using gameplay's cumulative bounds.
    private void PredictSelection(FamilyCheck check, List<(long Mother, long Father, double Fitness)> pairs)
    {
        var mode = world.Families.Mode;
        double total = pairs.Sum(p => p.Fitness);
        // Calculate the specified curve independently of the gameplay implementation.
        double Weight(double score) => 2.5 + 1.5 * Math.Tanh(10 * (score - 1.8));
        double weightSum = mode == GeneticMode.GA ? pairs.Sum(p => Weight(p.Fitness)) : 0;
        double Probability(int i) => mode switch
        {
            GeneticMode.NonGA => i == 0 ? 1 : 0,
            GeneticMode.GA => Weight(pairs[i].Fitness) / weightSum,
            GeneticMode.LinearGA => pairs[i].Fitness / total,
            _ => 1.0 / pairs.Count,
        };
        double? draw = mode != GeneticMode.NonGA && pairs.Count > 1 ? _selection.NextDouble() : null;
        double remainder = draw ?? 0;
        int index = 0;
        while (index < pairs.Count - 1 && remainder >= Probability(index))
            remainder -= Probability(index++);
        var chosen = pairs[index];
        check.Mother = chosen.Mother;
        check.Father = chosen.Father;
        _selections.Add(new
        {
            check.Time, check.Mother, check.Father, check.FeasiblePairs, Draw = draw,
            Probability = Probability(index), chosen.Fitness, MeanFitness = total / pairs.Count,
            SelectedIndex = index, PairFitness = pairs.Select(p => p.Fitness).ToArray(),
        });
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
                throw new InvalidOperationException($"Expected parents {check.Mother}/{check.Father} at {check.Time} in {world.Families.Mode}.");
            if (!world.LegacyHousing && check.Members + count > check.Beds)
                throw new InvalidOperationException($"Litter exceeded completed beds at {check.Time}.");
            check.LitterSize = count;
        }
        if (litters.Count > 0)
            throw new InvalidOperationException("A birth occurred without a feasible pair.");
    }

    internal void Write(string path, string seed, Vector2I dimensions, int seconds, int hz,
        int founders, List<Profile> placements, bool verified, bool grouped, double? replaySeconds)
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
            FamilyPolicy = world.Families.Policy.ToString(), Genetics = world.Families.Mode.ToString(),
            Selections = _selections,
            TraitMasks = HumanTraits.Catalog.Where(t => !world.LegacyTraits || t.Icon < HumanTraits.LegacyCount)
                .ToDictionary(t => t.Trait.ToString(), t => $"0x{(ulong)t.Trait:X16}"),
            Grouped = grouped, world.LegacyHousing,
            HousingReserve = world.HousingReserve.ToString(),
            world.UseVillageJobs,
            FirstEncounter = _firstEncounter, FirstHome = _firstHome, FirstChild = _firstChild,
            DistinctPairs = _pairsByBarrier.ToDictionary(p => p.Key, p => p.Value.Count),
            Intervals = _intervals, ReadyAtEnd = ReadyPairs(),
            CharacteristicVersion = HumanCharacteristicSeeds.Version, Seed = seed, Width = dimensions.X, Height = dimensions.Y,
            Seconds = seconds, Hz = hz, Founders = founders, VerifiedReplay = verified, ReplaySeconds = replaySeconds,
            LivingSamples = _livingSamples, HungrySamples = _hungrySamples, CompatiblePairsAtEnd = CompatiblePairs(),
            Adulthood = _adulthood, FirstBond = _firstBond, FamilyEvents = _familyEvents,
            SeparatedPairs = _separated.Count, Visits = _visits, AdultLocations = _locations,
            Construction = _construction,
            ServiceSeconds = _serviceSeconds,
            PantryMealsDelivered = _pantryMeals,
            SevereHunger = _severeHunger.Select(p => new
            {
                Stage = p.Key.Stage.ToString(), Action = p.Key.Action?.ToString(), p.Key.Stocked, Seconds = p.Value,
            }),
            JobSamples = _jobSamples.Select(p => new
            {
                Job = p.Key.Job.ToString(), Task = p.Key.Task?.ToString(), Seconds = p.Value,
            }),
            LifecycleSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(csv.ToString()))),
            PlacementProbe = placements, Humans = Profiles(), FamilyChecks = Checks,
        };
        using var output = File.Create(path);
        JsonSerializer.Serialize(output, run);
    }
}
