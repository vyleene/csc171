using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            var scene = GD.Load<PackedScene>("res://world/world.tscn").Instantiate();
            AddChild(scene);
            var world = scene.Get("_world").As<WorldChunks>();
            var dimensions = new Vector2I(size, size);
            world.Generate(seed, dimensions);
            VerifyLifecycle(world, seed, dimensions);
            PrintCensus(0);
            for (int second = 1; second <= seconds; second++)
            {
                for (int tick = 0; tick < hz; tick++)
                    world.AdvanceSimulation(1.0 / hz);
                if (second % 300 == 0 || second == seconds)
                    PrintCensus(second);
            }
            VerifyCensus(world);
            string csv = Option("csv", "");
            if (csv.Length != 0)
            {
                using var writer = new StreamWriter(csv);
                world.Population.WriteCsv(writer);
            }
            GD.Print("Ecosystem lifecycle and census checks passed.");
            GetTree().Quit();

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

    private static void VerifyLifecycle(WorldChunks world, string seed, Vector2I size)
    {
        var original = world.Population.Events.ToArray();
        VerifyCensus(world);
        var ledger = world.Population;
        var humans = world.GetHumans().Environment;
        var founders = humans.Humans.ToArray();
        int initialEvents = ledger.Events.Count;
        var humanOption = world.GetPlacementOptions().First(option => option["name"].AsString() == HumanEntityProfile.Name);
        int humanPlacementId = humanOption["id"].AsInt32();
        var openTiles = founders[0].Motion.Search().Within(7).ToArray();
        Require(openTiles.Any(tile => world.TryPlaceEntity(humanPlacementId, tile))
            && ledger.Events.Count == initialEvents + 1 && ledger.Events[^1] is { Kind: "arrival", Detail: "Placement" },
            "A successful placement was not registered, or a rejected placement generated an event.");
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
        world.Generate(seed, size);
        Require(!ReferenceEquals(ledger, world.Population) && original.SequenceEqual(world.Population.Events),
            "Regeneration carried over events or changed deterministic founders.");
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
