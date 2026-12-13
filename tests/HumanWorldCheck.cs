using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Chunks;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Simulation;
using Kinfield.Structures;
using Kinfield.Terrain;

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
            using (var info = world.InspectTraits(founder.Motion.Position))
            {
                Check(info["id"].AsInt64() == founder.PopulationId, "Trait inspection returned the wrong human.");
                using var scores = info["scores"].AsGodotDictionary();
                Check(scores.Count == 12 && scores["Curiosity"].AsInt32() == founder.Attributes.Curiosity,
                    "Trait inspection lost scores.");
                var hud = GD.Load<PackedScene>("res://ui/world_hud.tscn").Instantiate();
                AddChild(hud);
                hud.Call("bind_population", chunks);
                hud.Call("show_traits", info);
                var profile = hud.GetNode<Control>("Traits");
                Check(profile.GetNode<TextureRect>("Contents/Header/Portrait").Texture != null
                    && profile.GetNode<Label>("Contents/Header/Info/Action").Text.Length > 0
                    && !profile.GetNode<Control>("Contents/Rows").Visible
                    && !profile.GetNode<Control>("Contents/Skills").Visible,
                    "Profile did not open in its compact view.");
                Check(profile.GetNode<Label>("Contents/Vitals/HP/Value").Text
                    == $"{Math.Ceiling(founder.Needs.HP.Current)}/{founder.Needs.HP.Maximum}",
                    "Profile health does not match the selected human.");
                using var names = info["traits"].AsGodotDictionary();
                Check(info["max_hp"].AsInt32() == founder.Needs.HP.Maximum
                    && names.Count == System.Numerics.BitOperations.PopCount((ulong)founder.Traits)
                    && hud.GetNode("Traits/Contents/TraitScroll/Named").GetChildCount() == Math.Max(1, names.Count),
                    "The named trait panel does not match the selected human.");
                var skillRows = hud.GetNode("Traits/Contents/Skills");
                Check(skillRows.GetChildCount() == 10 && skillRows.GetChild<Label>(1).Text == "0",
                    "A founder did not start with five untrained skills.");
                founder.Skills.Practice(HumanActionKind.Gather, founder.Attributes);
                hud.Call("_refresh_skills");
                Check(skillRows.GetChild<Label>(1).Text == founder.Skills[HumanSkill.Gathering].ToString(),
                    "Skill values did not refresh for the selected human.");
                Check(hud.GetNode("Traits/Contents/Rows").GetChildCount() == 24, "Missing trait labels or values.");
                using var empty = world.InspectTraits(new(-1000, -1000));
                hud.Call("show_traits", empty);
                Check(!hud.GetNode<Control>("Traits").Visible, "Empty terrain did not dismiss attributes.");
                hud.QueueFree();
            }
            var sprite = Find(founder);
            using (var injury = world.GetRenderState())
            {
                var health = injury["health"].AsFloat32Array();
                health[0] = 0.45f;
                injury["health"] = health;
                layer.Call("sync", injury, tileSize);
                var bar = sprite.GetNode<Node2D>("HealthBar");
                Check(bar.Visible && bar.Position.Y < 0, "Injured human has no overhead HP bar.");
                layer.Call("sync", world.GetRenderState(), tileSize);
                Check(!bar.Visible, "Full health did not hide the HP bar.");
            }
            // Exercise adult clips, including those beyond four bits.
            using (var batch = world.GetRenderState())
            {
                var poses = batch["poses"].AsInt32Array();
                foreach (var clip in new[] { HumanClip.Water, HumanClip.Weed, HumanClip.Fight })
                {
                    for (int i = 0; i < humans.Count; i++)
                        poses[i] = HumanEntityProfile.ArtId(HumanStage.Adult, humans[i].Female)
                            | ((int)clip << 3) | (i % 2 == 0 ? 256 : 0);
                    batch["poses"] = poses;
                    layer.Call("sync", batch, tileSize);
                    for (int i = 0; i < humans.Count; i++)
                    {
                        var actor = Find(humans[i]);
                        string name = clip.ToString().ToLowerInvariant();
                        Check(actor.Animation == name && actor.FlipH == (i % 2 == 0)
                            && actor.SpriteFrames.GetFrameCount(name) == 16, $"Invalid {name} animation.");
                        var frame = (AtlasTexture)actor.SpriteFrames.GetFrameTexture(name, 0);
                        Check(frame.Atlas.GetSize() == new Vector2(96, 96) && frame.Region.Size == new Vector2(24, 24),
                            "Adult sprites must have sixteen 24px frames.");
                    }
                }
                layer.Call("sync", world.GetRenderState(), tileSize);
            }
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

            var normal = new HumanAgent(world.Environment, spawns[0], 70, traits: HumanTrait.None);
            var large = new HumanAgent(world.Environment, spawns[0], 71,
                traits: HumanTrait.BigGuy | HumanTrait.LightningFast);
            var small = new HumanAgent(world.Environment, spawns[0], 72,
                traits: HumanTrait.Tiny | HumanTrait.Sluggish);
            var target = large.Motion.Search().Within(1)[1];
            foreach (var actor in new[] { large, small })
                Check(actor.Motion.Travel(target, actor.Pace, actor.Motion.Search()), "Trait movement fixture failed.");
            layer.Call("sync", world.GetRenderState(), tileSize);
            Check(Mathf.IsEqualApprox(Find(large).Scale.X, Find(normal).Scale.X * 1.25f)
                && Mathf.IsEqualApprox(Find(small).Scale.X, Find(normal).Scale.X * 0.8f)
                && Mathf.IsEqualApprox(Find(large).SpeedScale, 1.4f)
                && Mathf.IsEqualApprox(Find(small).SpeedScale, 0.75f),
                "Trait size or movement rate was lost in the sprite layer.");

            var tile = normal.Motion.Search().Within(6).ToArray().First(cell => !world.Environment.HasTraffic(cell));
            var compatible = HumanTraits.Catalog.Where(t => t.Opposite == HumanTrait.None)
                .Aggregate(HumanTrait.LivingMap | HumanTrait.TeamPlayer, (traits, entry) => traits | entry.Trait);
            var guide = new HumanAgent(world.Environment, tile, 73, traits: compatible);
            var inspector = GD.Load<PackedScene>("res://ui/human_profile.tscn").Instantiate();
            AddChild(inspector);
            using var guideInfo = world.InspectTraits(guide.Motion.Position);
            inspector.Call("display", guideInfo);
            var scroll = inspector.GetNode<ScrollContainer>("Contents/TraitScroll");
            var named = scroll.GetNode<GridContainer>("Named");
            var badges = named.GetChildren().Cast<Button>().ToArray();
            Check(scroll.CustomMinimumSize.Y > 0 && scroll.CustomMinimumSize.Y < named.GetCombinedMinimumSize().Y,
                "A long trait list should scroll inside the profile grid.");
            Check(badges.Length == System.Numerics.BitOperations.PopCount((ulong)compatible)
                && badges.Any(b => b.Text == "Living Map")
                && badges.All(b => b.Icon != null && b.TooltipText.Length > 10), "Expansion traits missing from profile.");
            var chance = badges.Single(b => b.Text == "Second Chance");
            guide.TryTakePredatorHit(100);
            inspector.Call("refresh", world);
            Check(chance.Text.Contains("used"), "Second Chance did not refresh after use.");
            inspector.QueueFree();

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
            CheckLivestockHunting(replacement, chunks.GetAnimals());
            CheckVillageConstruction(main, chunks, size);
            CheckFarming(main, chunks, size, tileSize);
            CheckPlacementStreams(chunks, size);
            CheckFounderCounts(chunks);
            CheckGroupedFounders(chunks);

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

    private static void CheckFounderCounts(WorldChunks chunks)
    {
        var size = new Vector2I(256, 256);
        chunks.Generate("kinfield", size);
        var original = chunks.GetHumans().Environment.Humans.Select(h =>
            (h.Motion.Tile, h.Attributes, h.Traits, h.Female)).ToArray();
        foreach (int count in new[] { 8, 12 })
        {
            chunks.HumanFounderCount = count;
            chunks.Generate("kinfield", size);
            var environment = chunks.GetHumans().Environment;
            var people = environment.Humans;
            Check(people.Count == count && original.SequenceEqual(people.Take(original.Length)
                .Select(h => (h.Motion.Tile, h.Attributes, h.Traits, h.Female))),
                "Increasing founder count changed the starting group.");
            foreach (var human in people.Skip(original.Length))
            {
                var position = human.Motion.Position;
                Check(environment.Threats(position).All(t => t.Position.DistanceTo(position) > HumanEntityProfile.ThreatClearance)
                    && human.Motion.Search().Within(6).ToArray().Count(t => environment.HasResource(HumanResource.Food, t)) >= 10,
                    "Additional founder spawned near danger or without reachable forage.");
            }
        }
        chunks.HumanFounderCount = HumanEntityProfile.Founders;
    }

    private static void CheckGroupedFounders(WorldChunks chunks)
    {
        var size = new Vector2I(256, 256);
        var policy = chunks.FamilyRules;
        chunks.HumanFounderCount = 12;
        chunks.FamilyRules = FamilyPolicy.Meetings;
        foreach (var seed in new[] { "kinfield", "animals-small", "animals-mainland", "0", "42",
            "171", "delta", "harvest", "winter", "orchard" })
        {
            chunks.GroupFounders = false;
            chunks.Generate(seed, size);
            var reference = chunks.GetHumans().Environment.Humans
                .Select(h => (h.PopulationId, h.Attributes, h.Traits, h.Female, h.Needs.Hunger)).ToArray();
            chunks.GroupFounders = true;
            chunks.Generate(seed, size);
            var environment = chunks.GetHumans().Environment;
            var people = environment.Humans;
            Check(people.Count == 12 && reference.SequenceEqual(people
                .Select(h => (h.PopulationId, h.Attributes, h.Traits, h.Female, h.Needs.Hunger))),
                $"{seed} changed a founder profile or random stream.");
            for (int i = 0; i < people.Count; i++)
            {
                var h = people[i];
                var tile = h.Motion.Tile;
                Check(h.Village == null && h.Home == null && environment.Walkable(tile)
                    && !chunks.GetAnimals().Ground.IsOccupied(tile)
                    && environment.Threats(h.Motion.Position).All(t =>
                        t.Position.DistanceTo(h.Motion.Position) > HumanEntityProfile.ThreatClearance)
                    && h.Motion.Search().Within(6).ToArray().Count(t => environment.HasResource(HumanResource.Food, t)) >= 10,
                    $"{seed} gave founder {i} a settlement or an unsuitable starting tile.");
                Check(people[i / 4 * 4].Motion.Search().Within(3).Contains(tile),
                    $"{seed} placed founder {i} outside the group.");
                for (int j = 0; j < i; j++)
                {
                    var other = people[j].Motion.Tile;
                    int distance = (tile - other).LengthSquared();
                    Check(i / 4 == j / 4 ? distance >= 4 : distance > 16,
                        $"{seed} violated spacing between founders {i} and {j}.");
                    if (i % 4 == 0 && j % 4 == 0)
                        Check(h.Motion.Search().Within(HumanExchange.Range).Contains(other),
                            $"{seed} placed groups outside walking range.");
                }
            }
        }
        chunks.GroupFounders = false;
        chunks.HumanFounderCount = HumanEntityProfile.Founders;
        chunks.FamilyRules = policy;
        GD.Print("Verified three connected groups with unchanged founder profiles on ten seeds.");
    }

    private static void CheckPlacementStreams(WorldChunks chunks, Vector2I size)
    {
        const string seed = "kinfield";
        int humanSeed = unchecked((int)TerrainMath.TextSeed("humans:" + seed));
        foreach (bool reject in new[] { false, true })
        {
            chunks.Generate(seed, size);
            var humans = chunks.GetHumans();
            var people = humans.Environment.Humans;
            var founders = new Random(humanSeed);
            var behavior = new Random(humanSeed);
            var profiles = new HumanCharacteristicSeeds(humanSeed);
            for (int i = 0; i < people.Count; i++)
            {
                int original = founders.Next();
                HumanCharacteristicChecks.CheckEntry(people[i], original, original, i % 2 == 0);
            }
            var openTiles = people[0].Motion.Search().Within(7).ToArray();
            for (int i = 0; i < 4; i++)
            {
                if (reject)
                    Check(!humans.TryPlace(people[^1].Motion.Tile), "Placement on an occupied tile succeeded.");
                Check(humans.TryPlace(openTiles.First(humans.CanPlace)), "Expected an open placement site.");
                HumanCharacteristicChecks.CheckEntry(people[^1], profiles.NextPlacement(), behavior.Next(),
                    behavior.Next(2) == 0);
            }
            Check(humans.Environment.CharacteristicSeeds.NextBirth() == profiles.NextBirth(),
                "Placements consumed the next birth profile or regeneration retained it.");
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
        var pathLayer = main.GetNode<Node2D>("WorldRender/WorldObjects/Paths");
        var humanLayer = main.GetNode<Node2D>("WorldRender/WorldObjects/Humans");
        var stages = new HashSet<int>();
        bool sawIndoorVisit = false;
        bool sawWater = false, sawWeed = false;
        HumanVillage funded = null;
        bool suppliedBuilder = false;
        const double delta = 1.0 / 60;
        // Allow 30 simulated minutes for the seeded villagers to finish all tiers.
        // This is a rendering check, including the time spent fleeing and raising families.
        for (int tick = 0; tick < 1800 * 60 && !stages.Contains(8); tick++)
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
                if (village.TownHall is not { Complete: true })
                    Check(!world.Environment.Layout.Roads.Values.Contains(village),
                        "Paths were laid toward a temporary stockpile.");
                else
                    Check(!sites.TryGetValue(village.FoundingSite, out int stage) || stage != -1,
                        "The outdoor stockpile remained after the town hall opened.");
            }
            // Let the first hall and its first four houses develop unaided. Supply the
            // later projects so rendering is covered independently of long-term resource availability.
            funded ??= world.Environment.Villages.FirstOrDefault(village => village.Homes.Count(home => home.Complete) >= 4);
            if (funded != null)
            {
                // A lone founder can age out mid-project. Supply one additional
                // builder for the funded tiers, still requiring every stage.
                if (!suppliedBuilder && world.Environment.Humans.Count(h => h.Village == funded
                    && h.Death == HumanDeath.None && h.Life.Stage == HumanStage.Adult) < 2
                    && !world.Environment.HasTraffic(funded.Stockpile))
                {
                    _ = new HumanAgent(world.Environment, funded.Stockpile, 171, origin: EntryOrigin.Placement,
                        attributes: HumanAttributes.Neutral, traits: HumanTrait.None) { Village = funded };
                    suppliedBuilder = true;
                }
                funded.Shared.StoreFood(funded.Shared.FoodCapacity - funded.Shared.Food);
                var shortage = funded.Shortfall;
                funded.Shared.Wood += shortage.X;
                funded.Shared.Stone += shortage.Y;
            }
            main.Call("_physics_process", 0.0);
            if (!sawWater || !sawWeed)
                foreach (var actor in humanLayer.GetChildren().OfType<AnimatedSprite2D>())
                {
                    sawWater |= actor.Animation == "water";
                    sawWeed |= actor.Animation == "weed";
                }
            var indoors = world.Environment.Humans.Where(human => human.IsIndoors).Select(human => human.Id).ToHashSet();
            if (indoors.Count > 0)
            {
                sawIndoorVisit = true;
                Check(humanLayer.GetChildren().All(sprite => !indoors.Contains(sprite.GetMeta("human_id").AsInt32())),
                    "Visitors were still drawn outdoors after entering a building.");
            }
            Check(layer.GetChildCount() == sites.Count, "The village renderer did not match the planned sites.");
            Check(pathLayer.GetChildCount() == world.Environment.Layout.Roads.Count,
                "The path renderer did not match the planned road network.");
            Check(sites.All(site => site.Value is -1 or 9 or 10 || world.Environment.Layout.IsRoad(site.Key)),
                "A building was placed without a connection to the village paths.");
        }
        var villages = world.Environment.Villages.Select(village =>
            $"hall={village.TownHall?.Tier}, houses={string.Join(",", village.Homes.Select(home => home.Tier))}, "
            + $"food={village.Shared.Food}, wood={village.Shared.Wood}, stone={village.Shared.Stone}, "
            + $"residents={world.Environment.Humans.Count(human => human.Village == village && human.Death == HumanDeath.None)}");
        Check(stages.IsSupersetOf([-1, 9, 10, 11, 0, 1, 2, 13, 14, 4, 5, 16, 17, 7, 8]),
            $"The generated world did not reach tier 3. Stages: {string.Join(", ", stages)}. Villages: {string.Join("; ", villages)}.");
        Check(sawWater && sawWeed, "Farmers did not animate both watering and weeding in the village.");
        Check(sawIndoorVisit, "No villager entered a completed building.");
        var art = layer.GetChildren().OfType<Sprite2D>().Select(sprite => sprite.Texture.ResourcePath).ToArray();
        Check(art.Any(path => path.EndsWith("town_hall_tier_3_complete.svg"))
            && art.Any(path => path.EndsWith("house_tier_3_complete.svg")),
            "The finished village buildings did not use their tier 3 art.");
        using (var trailAtlas = pathLayer.GetChild<Sprite2D>(0).Texture.GetImage())
            CheckTrailWidth(trailAtlas);

        main.Call("generate_world", seed, size);
        var regeneratedSites = chunks.GetHumans().GetVillageRenderState();
        Check(regeneratedSites.Count == 0 && layer.GetChildCount() == 0 && pathLayer.GetChildCount() == 0,
            "Regeneration retained the previous village or its paths.");
    }

    private static void CheckTrailWidth(Image atlas)
    {
        for (int mask = 0; mask < 16; mask++)
        {
            const int frame = 16;
            int x = (mask % 4) * frame;
            int y = (mask / 4) * frame;
            int[] edgeWidths = new int[4];
            for (int pixel = 0; pixel < frame; pixel++)
            {
                if (atlas.GetPixel(x + pixel, y).A > 0)
                    edgeWidths[0]++;
                if (atlas.GetPixel(x + frame - 1, y + pixel).A > 0)
                    edgeWidths[1]++;
                if (atlas.GetPixel(x + pixel, y + frame - 1).A > 0)
                    edgeWidths[2]++;
                if (atlas.GetPixel(x, y + pixel).A > 0)
                    edgeWidths[3]++;
            }
            for (int edge = 0; edge < edgeWidths.Length; edge++)
                Check(edgeWidths[edge] == ((mask & (1 << edge)) != 0 ? frame / 2 : 0),
                    "A trail was not half a tile wide at its connection, or leaked into an unconnected tile.");
        }
    }

    private static void CheckLivestockHunting(WorldHumans world, WorldAnimals animals)
    {
        foreach (var (species, expectedFood) in new[]
        {
            (AnimalSpecies.Chicken, 4), (AnimalSpecies.Cow, 8), (AnimalSpecies.Sheep, 8), (AnimalSpecies.Pig, 8),
        })
        {
            var animal = animals.Ground.Members.Select(member => member.Agent)
                .First(agent => agent.Species == species && agent.Life.DeathCause == null);
            var position = animal.Position + HumanMotion.Anchor(Vector2I.Zero);
            world.Advance(0);
            var prey = world.Environment.Prey(position).Single(target => target.Position.IsEqualApprox(position));
            Check(prey.FoodUnits == expectedFood && world.Environment.ResolvePrey(prey.Id) == prey,
                $"A live {species} did not offer {expectedFood} food units.");
            Check(world.Environment.StrikePrey(prey.Id, position, 10) == HuntResult.Wounded
                && animal.Life.HP.Current == animal.Life.HP.Maximum - 10, "First hit failed to wound prey.");
            Check(world.Environment.StrikePrey(prey.Id, position, 120) == HuntResult.Captured
                && world.Environment.StrikePrey(prey.Id, position, 120) == HuntResult.Miss
                && world.Environment.ResolvePrey(prey.Id) == null, $"A {species} could not be captured exactly once.");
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
                var fieldTile = farms.Plots[tile];
                Check(fieldTile.Field.Elevation == world.Environment.FarmElevation(tile)
                    && !VillageLayout.HasNeighbor(tile, world.Environment.IsVillageSite),
                    "A plot crossed a terrace or lost its buffer from village buildings.");
                int edges = farms.SharedEdges(tile, fieldTile.Field) | fieldTile.Gate;
                Check(soil.RegionRect.Position == new Vector2((edges % 4) * 16, (edges / 4) * 16),
                    "Adjacent farm tiles did not use a shared soil edge.");
                Check((crop.Texture != null) == (stage != FarmStage.Tilled), "Crop visibility did not match its stage.");
                if (stage != FarmStage.Tilled)
                {
                    float expectedWidth = tileSize * (stage == FarmStage.Growing ? 0.50f * 0.64f : 0.50f);
                    Check(Mathf.IsEqualApprox(crop.RegionRect.Size.X * crop.Scale.X, expectedWidth),
                        "Wheat did not render at the expected size for its growth stage.");
                }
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
