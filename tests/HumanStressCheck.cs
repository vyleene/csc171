using System;
using System.Diagnostics;
using System.Linq;
using Godot;
using Kinfield.Chunks;
using Kinfield.People;

namespace Kinfield.Tests;

public partial class HumanStressCheck : Node
{
    private const int WarmupTicks = 180;
    private const int MeasuredTicks = 1200;
    private const double Delta = 1.0 / 60;

    public override async void _Ready()
    {
        try
        {
            var main = GD.Load<PackedScene>("res://world/world.tscn").Instantiate();
            AddChild(main);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var chunks = main.Get("_world").As<WorldChunks>();
            var layer = main.GetNode<Node2D>("WorldRender/WorldObjects/Humans");
            float tileSize = main.GetNode<Node2D>("WorldRender").GetScript().As<Script>()
                .GetScriptConstantMap()["TILE_SIZE"].AsSingle();
            bool render = OS.GetCmdlineUserArgs().Contains("--render");
            main.SetPhysicsProcess(false);
            main.SetProcess(false);

            foreach (int requested in new[] { 300, 600, 0 })
            {
                bool settled = requested == 0;
                var bounds = settled ? chunks.Generate("harvest", new(256, 256)) : chunks.Generate("kinfield", new(128, 128));
                var world = chunks.GetHumans();
                var animals = chunks.GetAnimals();
                var humans = world.Environment.Humans;
                if (settled)
                {
                    for (int tick = 0; tick < 1800 * 60; tick++) chunks.AdvanceSimulation(Delta);
                    if (!world.Environment.Villages.Any(v => v.Beds > 0))
                        throw new InvalidOperationException("Expected a settled village.");
                }
                int population = settled ? humans.Count : requested;
                var occupied = humans.Select(human => human.Motion.Tile)
                    .Concat(animals.Ground.Members.Select(member => member.Agent.Tile)).ToHashSet();
                var center = humans[0].Motion.Tile;
                var spawnTiles = Enumerable.Range(bounds.Position.Y, bounds.Size.Y)
                    .SelectMany(y => Enumerable.Range(bounds.Position.X, bounds.Size.X).Select(x => new Vector2I(x, y)))
                    .Where(tile => !occupied.Contains(tile) && world.Environment.Walkable(tile))
                    .OrderBy(tile => (tile - center).LengthSquared())
                    .Take(population - humans.Count)
                    .ToArray();
                foreach (var tile in spawnTiles)
                {
                    int index = humans.Count;
                    var human = new HumanAgent(world.Environment, tile, 12345 + index,
                        age: index % 5 == 0 ? HumanLife.AdultAge - 10 : HumanLife.AdultAge,
                        female: index % 2 == 0);
                    human.Needs.Hunger = 0.2 + 0.13 * (index % 5);
                    human.Needs.Fatigue = 0.12 * (index % 6);
                }
                if (humans.Count != population)
                    throw new InvalidOperationException($"Expected {population} humans, spawned {humans.Count}.");

                layer.Call("clear");
                for (int tick = 0; tick < WarmupTicks; tick++)
                {
                    world.Advance(Delta);
                    animals.Advance(Delta);
                    if (render)
                        layer.Call("sync", world.GetRenderState(), tileSize);
                }

                var timings = new double[MeasuredTicks];
                var snapshotTimings = new double[MeasuredTicks];
                var syncTimings = new double[MeasuredTicks];
                var renderTimings = new double[MeasuredTicks];
                long allocated = 0;
                long renderAllocated = 0;
                for (int tick = 0; tick < timings.Length; tick++)
                {
                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    world.Advance(Delta);
                    timings[tick] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
                    animals.Advance(Delta);
                    if (render)
                    {
                        bytes = GC.GetAllocatedBytesForCurrentThread();
                        start = Stopwatch.GetTimestamp();
                        using var snapshot = world.GetRenderState();
                        long packed = Stopwatch.GetTimestamp();
                        layer.Call("sync", snapshot, tileSize);
                        long synced = Stopwatch.GetTimestamp();
                        renderAllocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
                        snapshotTimings[tick] = Stopwatch.GetElapsedTime(start, packed).TotalMilliseconds;
                        syncTimings[tick] = Stopwatch.GetElapsedTime(packed, synced).TotalMilliseconds;
                        renderTimings[tick] = Stopwatch.GetElapsedTime(start, synced).TotalMilliseconds;
                    }
                }
                Array.Sort(timings);

                int alive = 0;
                int moved = 0;
                ulong state = 14695981039346656037UL;
                foreach (var human in humans)
                {
                    if (human.Death == HumanDeath.None)
                        alive++;
                    if (human.Memory.Outcomes.Any(outcome => outcome.Distance > 0))
                        moved++;
                    AddState(BitConverter.SingleToInt32Bits(human.Motion.Position.X));
                    AddState(BitConverter.SingleToInt32Bits(human.Motion.Position.Y));
                    AddState((int)(human.Action ?? HumanActionKind.Idle));
                    AddState((int)human.Death);
                    AddState(BitConverter.DoubleToInt64Bits(human.Needs.Hunger));
                    AddState(BitConverter.DoubleToInt64Bits(human.Needs.Fatigue));
                    AddState(human.Inventory.Food);
                    foreach (var other in humans)
                    {
                        AddState(human.GreetingsWith(other));
                        AddState(BitConverter.DoubleToInt64Bits(human.AffinityWith(other)));
                        AddState(human.ChildhoodFriend(other) ? 1 : 0);
                    }
                }
                if (alive == 0 || (!settled && moved < population / 2))
                    throw new InvalidOperationException("The stress run did not exercise the human population.");
                if (render)
                {
                    var sprites = layer.GetChildren().OfType<AnimatedSprite2D>()
                        .ToDictionary(sprite => sprite.GetMeta("human_id").AsInt32());
                    if (!layer.YSortEnabled || sprites.Count != alive || humans.Any(human => human.Death == HumanDeath.None
                        && (!sprites.TryGetValue(human.Id, out var sprite)
                            || !sprite.Position.IsEqualApprox(human.Motion.Position * tileSize)
                            || sprite.FlipH != human.Motion.FacesLeft
                            || sprite.SpriteFrames.GetFrameCount(sprite.Animation) != 16)))
                        throw new InvalidOperationException("The human sprite layer did not match the simulation.");

                    Array.Sort(renderTimings);
                    GD.Print(FormattableString.Invariant(
                        $"Render humans={population}; ticks={MeasuredTicks}; snapshot={snapshotTimings.Average():F3} ms; sync={syncTimings.Average():F3} ms; mean={renderTimings.Average():F3} ms; p95={renderTimings[(MeasuredTicks * 95 / 100) - 1]:F3} ms; allocated={renderAllocated / 1048576.0:F2} MiB"));
                }
                GD.Print(FormattableString.Invariant(
                    $"Humans={population}; ticks={MeasuredTicks}; mean={timings.Average():F3} ms; p95={timings[(MeasuredTicks * 95 / 100) - 1]:F3} ms; allocated={allocated / 1048576.0:F2} MiB; alive={alive}; moved={moved}; state={state:x16}; settled={settled}"));

                void AddState(long value) => state = unchecked((state ^ (ulong)value) * 1099511628211UL);
            }
            GD.Print("Stress checks passed.");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }
}
