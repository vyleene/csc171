using System;
using System.Diagnostics;
using System.Linq;
using Godot;
using Kinfield.Chunks;
using Kinfield.People;

namespace Kinfield.Tests;

public partial class SimulationStressProbe : RefCounted
{
    private long _decisionTicks;
    private int _decisions;
    private readonly long[] _humanPhaseTicks = new long[Enum.GetValues<HumanTickPhase>().Length];

    public void BeginAgentProfiling(WorldChunks chunks)
    {
        var environment = chunks.GetHumans().Environment;
        environment.RecordDecisionTime = elapsed =>
        {
            _decisionTicks += elapsed;
            _decisions++;
        };
        environment.RecordTickTime = (phase, elapsed) => _humanPhaseTicks[(int)phase] += elapsed;
    }

    public Vector2I TakeDecisionTiming()
    {
        var timing = new Vector2I(_decisions, (int)Stopwatch.GetElapsedTime(0, _decisionTicks).TotalMicroseconds);
        _decisionTicks = 0;
        _decisions = 0;
        return timing;
    }

    public double[] TakeHumanPhaseTiming()
    {
        var microseconds = new double[_humanPhaseTicks.Length];
        for (int index = 0; index < microseconds.Length; index++)
            microseconds[index] = Stopwatch.GetElapsedTime(0, _humanPhaseTicks[index]).TotalMicroseconds;
        Array.Clear(_humanPhaseTicks);
        return microseconds;
    }

    public bool Populate(WorldChunks chunks, Rect2I bounds, int humansTarget, int wildlifeRounds, int birdRounds)
    {
        var animals = chunks.GetAnimals();
        if (wildlifeRounds > 0)
            animals.SeedGround(wildlifeRounds);
        if (birdRounds > 0)
            animals.SeedFlying(birdRounds);

        var world = chunks.GetHumans();
        var humans = world.Environment.Humans;
        if (humansTarget == 0)
            return true;

        var occupied = humans.Select(human => human.Motion.Tile)
            .Concat(animals.Ground.Members.Select(member => member.Agent.Tile)).ToHashSet();
        var center = humans[0].Motion.Tile;
        var tiles = Enumerable.Range(bounds.Position.Y, bounds.Size.Y)
            .SelectMany(y => Enumerable.Range(bounds.Position.X, bounds.Size.X).Select(x => new Vector2I(x, y)))
            .Where(tile => !occupied.Contains(tile) && world.Environment.Walkable(tile))
            .OrderBy(tile => (tile - center).LengthSquared())
            .Take(humansTarget - humans.Count);
        foreach (var tile in tiles)
        {
            int index = humans.Count;
            var human = new HumanAgent(world.Environment, tile, 12345 + index,
                age: index % 5 == 0 ? HumanLife.AdultAge - 10 : HumanLife.AdultAge,
                female: index % 2 == 0);
            human.Needs.Hunger = 0.2 + 0.13 * (index % 5);
            human.Needs.Fatigue = 0.12 * (index % 6);
        }
        return humans.Count == humansTarget;
    }

    public Vector2I HumanCenter(WorldChunks chunks) => chunks.GetHumans().Environment.Humans[0].Motion.Tile;

    public Godot.Collections.Dictionary Population(WorldChunks chunks)
    {
        var animals = chunks.GetAnimals();
        return new()
        {
            ["humans"] = chunks.GetHumans().Environment.Humans.Count(human => human.Death == HumanDeath.None),
            ["ground"] = animals.Ground.Members.Count,
            ["birds"] = animals.Flying.Members.Count,
            ["ground_species"] = animals.Ground.Members.Select(member => member.Agent.Species).Distinct().Count(),
        };
    }

    public double CpuMilliseconds()
    {
        using var process = Process.GetCurrentProcess();
        return process.TotalProcessorTime.TotalMilliseconds;
    }
}
