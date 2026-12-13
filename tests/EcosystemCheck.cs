using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using Kinfield.Chunks;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Simulation;

namespace Kinfield.Tests;

public partial class EcosystemCheck : Node
{
    public override void _Ready()
    {
        try
        {
            var args = OS.GetCmdlineUserArgs();
            string seed = Option("seed", "kinfield");
            int size = int.Parse(Option("size", "256"));
            int seconds = int.Parse(Option("seconds", "1800"));
            int hz = int.Parse(Option("hz", "60"));
            string csv = Option("csv", "");
            string diagnostics = Option("diagnostics", "");
            bool verify = bool.Parse(Option("verify", "false"));
            var reserve = Enum.Parse<ExpansionReserve>(Option("reserve", "Standard"), ignoreCase: true);
            bool villageJobs = bool.Parse(Option("villageJobs", "false"));
            bool legacyTraits = bool.Parse(Option("legacyTraits", "false"));
            var genetics = Enum.Parse<GeneticMode>(Option("genetics", "NonGA"), ignoreCase: true);
            Require(Enum.IsDefined(genetics), "Unknown genetics mode.");
            Require(hz > 0 && seconds >= 0, "Use hz > 0 and seconds >= 0.");
            Require(!verify || diagnostics.Length > 0, "verify=true requires diagnostics=<file.json>.");
            Require(csv.Length == 0 || diagnostics.Length == 0 ||
                !string.Equals(Path.GetFullPath(csv), Path.GetFullPath(diagnostics), StringComparison.OrdinalIgnoreCase),
                "The lifecycle CSV and diagnostic JSON need separate paths.");
            var scene = GD.Load<PackedScene>("res://world/world.tscn").Instantiate();
            AddChild(scene);
            var world = scene.Get("_world").As<WorldChunks>();
            world.HumanFounderCount = int.Parse(Option("founders", HumanEntityProfile.Founders.ToString()));
            Require(world.HumanFounderCount is 4 or 8 or 12, "Use founders=4, 8 or 12.");
            world.LegacyHousing = Option("housing", "capacity") switch
            {
                "legacy" => true,
                "capacity" => false,
                _ => throw new ArgumentException("Use housing=legacy or capacity."),
            };
            world.FamilyRules = Option("families", world.LegacyHousing ? "control" : "exchange") switch
            {
                "control" => FamilyPolicy.Control,
                "visits" => FamilyPolicy.Visits,
                "kinship" => FamilyPolicy.Kinship,
                "exchange" => FamilyPolicy.Exchange,
                "meetings" => FamilyPolicy.Meetings,
                "routes" => FamilyPolicy.Routes,
                _ => throw new ArgumentException("Use families=control, visits, kinship, exchange, meetings or routes."),
            };
            Require(!world.LegacyHousing || world.FamilyRules == FamilyPolicy.Control,
                "Legacy housing is only available with the historical control.");
            world.GroupFounders = Option("layout", "compact") switch
            {
                "compact" => false,
                "groups" => true,
                _ => throw new ArgumentException("Use layout=compact or groups."),
            };
            Require(!world.GroupFounders || (world.HumanFounderCount == 12
                && world.FamilyRules is FamilyPolicy.Meetings or FamilyPolicy.Routes),
                "Use founders=12 with families=meetings or families=routes for layout=groups.");
            var dimensions = new Vector2I(size, size);
            world.GenerateForMode(seed, dimensions, genetics, legacyTraits);
            List<PopulationDiagnostics.Profile> placements = diagnostics.Length == 0 ? null : [];
            VerifyLifecycle(world, seed, dimensions, placements);
            var environment = world.GetHumans().Environment;
            environment.HousingReserve = reserve;
            environment.UseVillageJobs = villageJobs;
            PopulationDiagnostics trace = null;
            if (placements != null)
            {
                trace = new(environment);
                environment.RecordFamilyCheck = trace.Observe;
                environment.RecordFamilyEvent = trace.RecordEvent;
                environment.RecordVisit = trace.ObserveVisit;
            }
            long familyTicks = 0;
            Simulate(trace, true);
            trace?.VerifyLitters();
            var ledger = world.Population;
            double? replaySeconds = null;
            if (verify)
            {
                world.GenerateForMode(seed, dimensions, genetics, environment.LegacyTraits);
                var replay = world.GetHumans().Environment;
                replay.HousingReserve = reserve;
                replay.UseVillageJobs = villageJobs;
                Require(replay != environment && replay.RecordFamilyCheck == null && replay.RecordFamilyEvent == null
                    && replay.RecordVisit == null,
                    "Family observer survived regeneration.");
                var control = new PopulationDiagnostics(replay);
                // Measure the unobserved simulation on endurance runs. Exhaustive
                // diagnostic scans would otherwise inflate the family timing.
                if (seconds >= 14400)
                    replay.RecordTickTime = (phase, elapsed) =>
                    {
                        if (phase == HumanTickPhase.Families) familyTicks += elapsed;
                    };
                long started = Stopwatch.GetTimestamp();
                Simulate(control, false);
                replaySeconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
                Require(ledger.Events.SequenceEqual(world.Population.Events), "Family diagnostics changed the event trace.");
                Require(trace.Profiles().SequenceEqual(control.Profiles()), "Family diagnostics changed human profiles.");
                GD.Print("Family diagnostics on/off replay matched.");
            }
            trace?.Write(diagnostics, seed, dimensions, seconds, hz, world.HumanFounderCount, placements, verify,
                world.GroupFounders, replaySeconds);
            if (csv.Length != 0)
            {
                using var writer = new StreamWriter(csv, false, new UTF8Encoding(false)) { NewLine = "\r\n" };
                ledger.WriteCsv(writer);
            }
            GD.Print("Ecosystem lifecycle and census checks passed.");
            GetTree().Quit();

            void Simulate(PopulationDiagnostics capture, bool print)
            {
                capture?.CaptureEntries();
                if (print) PrintCensus(0);
                for (int second = 1; second <= seconds; second++)
                {
                    for (int tick = 0; tick < hz; tick++)
                    {
                        world.AdvanceSimulation(1.0 / hz);
                        capture?.CaptureEntries();
                    }
                    if (print && (second % 300 == 0 || second == seconds))
                        PrintCensus(second);
                    if (print)
                        capture?.SampleSettlement(second);
                    else if (seconds >= 14400 && second % 1800 == 0)
                    {
                        GD.Print(FormattableString.Invariant(
                            $"Replay second={second} familyAndGroupMs={1000.0 * familyTicks / Stopwatch.Frequency:F3} managedBytes={GC.GetTotalMemory(false)}"));
                        familyTicks = 0;
                    }
                }
                VerifyCensus(world);
            }

            string Option(string key, string fallback)
            {
                string prefix = key + "=";
                return args.FirstOrDefault(arg => arg.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..]
                    ?? fallback;
            }

            void PrintCensus(int second)
            {
                string census = string.Join(" | ", world.GetPopulationCensus().Select(row =>
                    $"{row["species"]}:{row["alive"]}/+{row["born"]}/-{row["died"]}"));
                GD.Print($"{seed} {size} {second}s: {census}");
            }
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private static void VerifyLifecycle(WorldChunks world, string seed, Vector2I size,
        List<PopulationDiagnostics.Profile> placements)
    {
        var original = world.Population.Events.ToArray();
        VerifyCensus(world);
        var ledger = world.Population;
        var humans = world.GetHumans().Environment;
        var founders = humans.Humans.ToArray();
        Require(founders.Length == world.HumanFounderCount && founders.Select(h => h.Motion.Tile).Distinct().Count() == founders.Length
            && founders.Select((h, i) => h.Female == (i % 2 == 0) && h.Life.Stage == HumanStage.Adult
                && h.Parents.Count == 0 && humans.Walkable(h.Motion.Tile)).All(ok => ok),
            "Invalid founder group.");
        int initialEvents = ledger.Events.Count;
        var humanOption = world.GetPlacementOptions().First(option => option["name"].AsString() == HumanEntityProfile.Name);
        int humanPlacementId = humanOption["id"].AsInt32();
        var openTiles = founders[0].Motion.Search().Within(7).ToArray();
        Require(openTiles.Any(tile => world.TryPlaceEntity(humanPlacementId, tile))
            && ledger.Events.Count == initialEvents + 1 && ledger.Events[^1] is { Kind: "arrival", Detail: "Placement" },
            "A successful placement was not registered, or a rejected placement generated an event.");
        if (placements != null)
        {
            do
            {
                placements.Add(PopulationDiagnostics.Snapshot(humans.Humans[^1], ledger.Events[^1], 0));
            } while (placements.Count < 4 && openTiles.Any(tile => world.TryPlaceEntity(humanPlacementId, tile)));
        }
        var child = new HumanAgent(humans, founders[0].Motion.Tile, 35, age: 0, parents: [founders[0], founders[1]]);
        Require(ledger.Events[^1] is { Kind: "birth", Mother: > 0, Father: > 0 }
            && ledger.Events[^1].Id == child.PopulationId, "A human birth failed to record both parents.");
        var elder = new HumanAgent(humans, founders[0].Motion.Tile, 36, age: HumanLife.MaximumAge - 0.01,
            origin: EntryOrigin.Placement);
        var wildlife = world.GetAnimals();
        var prey = wildlife.Ground.Members[0];
        prey.Agent.Life.TakeHit(prey.Agent.Life.HP.Maximum, AnimalDeathCause.HumanHunt);
        world.AdvanceSimulation(0.02);
        world.AdvanceSimulation(0.02);
        Require(ledger.Events.Count(e => e.Id == elder.PopulationId && e is { Kind: "death", Detail: "OldAge" }) == 1,
            "The elder did not record exactly one old-age death.");
        Require(ledger.Events.Count(e => e.Id == prey.Id && e is { Kind: "death", Detail: "HumanHunt" }) == 1,
            "The prey did not record exactly one human hunting death.");
        VerifyCensus(world);
        world.GenerateForMode(seed, size, humans.Families.Mode, humans.LegacyTraits);
        Require(!ReferenceEquals(ledger, world.Population) && original.SequenceEqual(world.Population.Events),
            "Regeneration carried over events or changed deterministic founders.");
        Require(founders.Select(h => (h.Attributes, h.Traits)).SequenceEqual(
            world.GetHumans().Environment.Humans.Select(h => (h.Attributes, h.Traits))),
            "Regeneration changed founder characteristics.");
    }

    private static void VerifyCensus(WorldChunks world)
    {
        HashSet<long> active = [];
        HashSet<long> entered = [];
        double lastTime = 0;
        foreach (var e in world.Population.Events)
        {
            Require(e.Time >= lastTime, "The ledger is not chronological.");
            lastTime = e.Time;
            if (e.Kind == "death")
                Require(active.Remove(e.Id), $"Duplicate death or missing arrival for #{e.Id}.");
            else
            {
                Require(entered.Add(e.Id) && active.Add(e.Id), $"Duplicate arrival for #{e.Id}.");
                if (e.Kind == "birth")
                    Require(e.Age == 0 && entered.Contains(e.Mother) && entered.Contains(e.Father),
                        $"Birth #{e.Id} has nonzero age or unknown parents.");
            }
        }
        var wildlife = world.GetAnimals();
        var live = wildlife.Ground.Members.Select(member => member.Id)
            .Concat(wildlife.Flying.Members.Select(member => member.Id))
            .Concat(world.GetHumans().Environment.Humans.Where(h => h.Death == HumanDeath.None).Select(h => h.PopulationId));
        Require(active.SetEquals(live), "Ledger survivors disagree with live simulation agents.");
        var activeBySpecies = world.Population.Events.Where(e => e.Kind != "death" && active.Contains(e.Id))
            .ToLookup(e => e.Species);
        foreach (var row in world.GetPopulationCensus())
        {
            Require(row["alive"].AsInt32() == activeBySpecies[row["species"].AsString()].Count(),
                $"Incorrect survivor count for {row["species"]}.");
            Require(row["alive"].AsInt32() == row["introduced"].AsInt32() + row["born"].AsInt32() - row["died"].AsInt32(),
                $"Unbalanced census for {row["species"]}.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
