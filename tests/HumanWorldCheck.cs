using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Chunks;
using Kinfield.Entities;
using Kinfield.People;

namespace Kinfield.Tests;

public partial class HumanWorldCheck : Node
{
    public override async void _Ready()
    {
        try
        {
            var main = GD.Load<PackedScene>("res://Main.tscn").Instantiate();
            AddChild(main);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            main.SetPhysicsProcess(false);
            var chunks = main.Get("_world").As<WorldChunks>();
            var layer = main.GetNode<Node2D>("WorldRender/WorldObjects/Humans");
            var toolbar = main.GetNode<Control>("Interface/Toolbar/Row");
            var tileSize = main.GetNode<Node2D>("WorldRender").GetScript().As<Script>().GetScriptConstantMap()["TILE_SIZE"].AsSingle();
            toolbar.GetNode<SpinBox>("Width").Value = 64;
            toolbar.GetNode<SpinBox>("Height").Value = 48;
            Generate();
            main.SetPhysicsProcess(false);

            var world = chunks.GetHumans();
            var humans = world.Environment.Humans;
            var spawns = humans.Select(human => human.Motion.Tile).ToArray();
            Check(humans.Count == HumanEntityProfile.Founders && spawns.Distinct().Count() == humans.Count,
                "The world did not seed distinct human founders.");
            Check(spawns.All(world.Environment.Walkable), "A founder spawned outside walkable terrain.");
            Check(layer.YSortEnabled && layer.GetChildCount() == humans.Count, "Humans were not added to the world object layer.");
            var founder = humans[0];
            var sprite = Find(founder);
            var initialPosition = sprite.Position;
            Check(sprite.SpriteFrames.GetFrameCount("idle") == 16, "Human idle art was not sliced into a 4×4 atlas.");
            Check(Find(humans[1]).SpriteFrames != sprite.SpriteFrames, "Both founder variants received the same art.");
            main.SetProcess(false);
            main.SetPhysicsProcess(true);
            for (int frame = 0; frame < 30; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            main.SetPhysicsProcess(false);
            Check(sprite.Position != initialPosition && sprite.Position.IsEqualApprox(founder.Motion.Position * tileSize),
                "Human sprites did not follow simulation motion while chunk streaming was idle.");
            Check(sprite.Animation == "move" && sprite.SpriteFrames.GetFrameCount("move") == 16,
                "The moving human did not play the walk animation.");
            sprite.SetFrameAndProgress(7, 0.5f);
            float walkScale = sprite.Scale.X;
            using (var walking = world.GetRenderState())
            {
                layer.Call("sync", walking, tileSize * 2);
                Check(sprite.Frame == 7 && Mathf.IsEqualApprox(sprite.FrameProgress, 0.5f)
                    && Mathf.IsEqualApprox(sprite.Scale.X, walkScale * 2),
                    "Refreshing the same pose at a new tile size restarted the animation or kept the old scale.");
                layer.Call("sync", walking, tileSize);
            }

            var child = new HumanAgent(world.Environment, spawns[0], 19, HumanLife.AdultAge - 0.01, female: true);
            layer.Call("sync", world.GetRenderState(), tileSize);
            var childSprite = Find(child);
            var childFrames = childSprite.SpriteFrames;
            var childScale = childSprite.Scale;
            world.Advance(0.02);
            layer.Call("sync", world.GetRenderState(), tileSize);
            Check(Find(child) == childSprite && childSprite.SpriteFrames != childFrames && childSprite.Scale.X > childScale.X,
                "Maturing did not update the existing sprite to adult art.");

            var elder = new HumanAgent(world.Environment, spawns[0], 20, HumanLife.MaximumAge - 0.01);
            using var beforeDeath = world.GetRenderState();
            layer.Call("sync", beforeDeath, tileSize);
            var elderSprite = Find(elder);
            var elderFrame = (AtlasTexture)elderSprite.SpriteFrames.GetFrameTexture("idle", 0);
            Check(elderFrame.Atlas.ResourcePath.Contains("/elders/"), "Elder art was not used.");
            world.Advance(0.02);
            var newcomer = new HumanAgent(world.Environment, spawns[0], 21);
            using var afterDeath = world.GetRenderState();
            layer.Call("sync", afterDeath, tileSize);
            Check(elderSprite.GetParent() == null && Find(newcomer).GetParent() == layer
                && layer.GetChildCount() == afterDeath["count"].AsInt32(),
                "The renderer did not replace a dead human with a new arrival at the same population size.");
            int last = beforeDeath["count"].AsInt32() - 1;
            Check(beforeDeath["ids"].AsInt32Array()[last] == elder.Id && afterDeath["ids"].AsInt32Array()[last] == newcomer.Id,
                "Reusing packing buffers changed an earlier snapshot.");

            double previousAge = founder.Life.Age;
            Generate();
            var replacement = chunks.GetHumans();
            Check(replacement != world && replacement.Environment.Humans.Select(human => human.Motion.Tile).SequenceEqual(spawns),
                "Regeneration did not rebuild the same seeded human population.");
            Check(sprite.GetParent() == null && layer.GetChildCount() == replacement.Environment.Humans.Count,
                "Regeneration retained human sprites from the previous world.");
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Check(founder.Life.Age == previousAge && replacement.Environment.Humans[0].Life.Age > HumanLife.AdultAge,
                "Physics ticks did not switch to the new human generation.");
            CheckThreatLookup(replacement, chunks.GetAnimals());

            GD.Print("Human world rendering checks passed.");
            GetTree().Quit();

            void Generate()
            {
                toolbar.GetNode<LineEdit>("Seed").Text = "kinfield";
                toolbar.GetNode<Button>("Generate").EmitSignal(BaseButton.SignalName.Pressed);
            }

            AnimatedSprite2D Find(HumanAgent human) => layer.GetChildren().OfType<AnimatedSprite2D>()
                .Single(candidate => candidate.GetMeta("human_id").AsInt32() == human.Id);
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private static void CheckThreatLookup(WorldHumans world, WorldAnimals animals)
    {
        animals.SeedGround(10);
        var environment = world.Environment;
        var results = new List<HumanSighting>();
        const float radius = HumanEnvironment.ThreatSightRadius;
        for (int tick = 0; tick < 3; tick++)
        {
            world.Advance(1.0 / 60);
            var all = environment.Threats(Vector2.Zero).ToArray();
            Check(all.Length > 1, "The sighting check needs multiple predators.");
            foreach (var threat in all)
            {
                Compare(threat.Position);
                Compare(threat.Position + new Vector2(radius, 0));
                Compare(threat.Position - new Vector2(0, radius));
            }
            Compare(new Vector2(-2048, -2048));
            animals.Advance(1.0 / 60);

            void Compare(Vector2 position)
            {
                environment.FindThreats(position, results);
                Check(results.SequenceEqual(all.Where(threat => position.DistanceSquaredTo(threat.Position) <= radius * radius)),
                    "Indexed sightings differed from exhaustive sightings or changed their order.");
            }
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
