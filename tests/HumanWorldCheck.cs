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
            var main = GD.Load<PackedScene>("res://world/world.tscn").Instantiate();
            AddChild(main);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var chunks = main.Get("_world").As<WorldChunks>();
            var layer = main.GetNode<Node2D>("WorldRender/WorldObjects/Humans");
            var tileSize = main.GetNode<Node2D>("WorldRender").GetScript().As<Script>().GetScriptConstantMap()["TILE_SIZE"].AsSingle();
            var size = new Vector2I(128, 128);
            main.Call("generate_world", "kinfield", size);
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
            main.Call("generate_world", "kinfield", size);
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
            CheckVillageConstruction(main, chunks, size);
            CheckFarming(main, chunks, size, tileSize);

            GD.Print("Human world rendering checks passed.");
            GetTree().Quit();

            AnimatedSprite2D Find(HumanAgent human) => layer.GetChildren().OfType<AnimatedSprite2D>()
                .Single(candidate => candidate.GetMeta("human_id").AsInt32() == human.Id);
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private static void CheckVillageConstruction(Node main, WorldChunks chunks, Vector2I size)
    {
        const string seed = "";
        main.Call("generate_world", seed, size);
        main.SetPhysicsProcess(false);
        var world = chunks.GetHumans();
        var animals = chunks.GetAnimals();
        var layer = main.GetNode<Node2D>("WorldRender/WorldObjects/Villages");
        var stages = new HashSet<int>();
        const double delta = 1.0 / 60;
        for (int tick = 0; tick < 780 * 60 && !stages.Contains(8); tick++)
        {
            world.Advance(delta);
            animals.Advance(delta);
            if (tick % 60 != 0)
                continue;
            var sites = world.GetVillageRenderState();
            stages.UnionWith(sites.Values);
            foreach (var village in world.Environment.Villages)
            {
                Check(village.Homes.All(home => village.TownHall is { Complete: true } && home.Tier <= village.TownHall.Tier),
                    "Housing appeared before its required town hall tier.");
                if (village.Pending is { Building: HumanVillage.Shelter } houseUpgrade)
                    Check(houseUpgrade.Tier <= village.TownHall.Tier, "A house project exceeded the finished town hall tier.");
            }
            main.Call("_physics_process", 0.0);
            Check(layer.GetChildCount() == sites.Count, "The village renderer did not match the planned sites.");
        }
        Check(stages.IsSupersetOf([-1, 9, 10, 11, 0, 1, 2, 13, 14, 4, 5, 16, 17, 7, 8]),
            "The generated world did not build both structures and gather enough resources to upgrade them to tier 3.");
        var art = layer.GetChildren().OfType<Sprite2D>().Select(sprite => sprite.Texture.ResourcePath).ToArray();
        Check(art.Any(path => path.EndsWith("town_hall_tier_3_complete.svg"))
            && art.Any(path => path.EndsWith("house_tier_3_complete.svg")),
            "The finished village buildings did not use their tier 3 art.");

        main.Call("generate_world", seed, size);
        var regeneratedSites = chunks.GetHumans().GetVillageRenderState();
        Check(regeneratedSites.Count == 0 && layer.GetChildCount() == 0, "Regeneration retained the previous village.");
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

    private static void CheckFarming(Node main, WorldChunks chunks, Vector2I size, float tileSize)
    {
        main.Call("generate_world", "", size);
        main.SetPhysicsProcess(false);
        var world = chunks.GetHumans();
        var farms = world.Environment.Farms;
        var layer = main.GetNode<Node2D>("WorldRender/WorldObjects/Farms");
        var stages = new HashSet<FarmStage>();
        bool harvested = false;
        const double delta = 1.0 / 60;
        for (int tick = 0; tick < 360 * 60 && !harvested; tick++)
        {
            world.Advance(delta);
            chunks.GetAnimals().Advance(delta);
            if (tick % 30 != 0)
                continue;
            main.Call("_physics_process", 0.0);
            Check(layer.GetChildCount() == farms.Plots.Count, "The farm renderer did not match the world's plots.");
            foreach (var plot in layer.GetChildren().Cast<Node2D>())
            {
                var tile = HumanMotion.Cell(plot.Position / tileSize);
                var stage = farms.Plots[tile].Stage;
                stages.Add(stage);
                var soil = plot.GetChild<Sprite2D>(0);
                var crop = plot.GetChild<Sprite2D>(1);
                Check(soil.Texture != null && soil.ZIndex < crop.ZIndex, "Tilled soil was not drawn beneath the wheat.");
                Check((crop.Texture != null) == (stage != FarmStage.Tilled), "Crop visibility did not match its stage.");
                if (stage != FarmStage.Tilled)
                    Check((crop.Scale.X < soil.Scale.X) == (stage == FarmStage.Growing), "Wheat did not grow to full size.");
            }
            var outcomes = world.Environment.Humans.SelectMany(human => human.Memory.Outcomes);
            harvested |= outcomes.Any(outcome => outcome.Action == HumanActionKind.Harvest && outcome.InventoryDelta > 0);
        }
        Check(harvested && stages.IsSupersetOf([FarmStage.Tilled, FarmStage.Growing, FarmStage.Ripe]),
            $"Humans did not complete the farming cycle: {string.Join(", ", stages)}.");
        main.Call("generate_world", "", size);
        Check(chunks.GetHumans().Environment.Farms.Plots.Count == 0 && layer.GetChildCount() == 0,
            "Regeneration retained farms from the previous world.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
