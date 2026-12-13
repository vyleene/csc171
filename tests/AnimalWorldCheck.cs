using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Chunks;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Simulation;

namespace Kinfield.Tests;

// Run with: godot --headless res://tests/AnimalWorldCheck.tscn
public partial class AnimalWorldCheck : Node
{
    private const float TileSize = 64;
    private readonly AnimalRenderState _renderState = new();

    public override async void _Ready()
    {
        try
        {
            bool simulationOnly = OS.GetCmdlineUserArgs().Contains("--simulation-only");
            var main = GD.Load<PackedScene>("res://world/world.tscn").Instantiate();
            AddChild(main);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var size = new Vector2I(256, 256);
            main.Call("generate_world", "kinfield", size);
            var world = main.Get("_world").As<WorldChunks>();
            var wildlife = world.GetAnimals();
            const string views = "WorldRender/WorldObjects/Wildlife";
            var renderer = simulationOnly ? null : main.GetNode<Node2D>($"{views}/GroundAnimals");
            var flyingRenderer = simulationOnly ? null : main.GetNode<Node2D>($"{views}/FlyingAnimals");
            var eggRenderer = simulationOnly ? null : main.GetNode<Node2D>($"{views}/Eggs");
            if (flyingRenderer != null)
                Check(flyingRenderer.GetChildCount() == wildlife.Flying.Members.Count, "The scene did not render its bird population.");
            var initialSprites = renderer == null ? [] : CheckSprites(wildlife.Ground, renderer);
            var founder = wildlife.Ground.Members[0].Agent;
            double initialAge = founder.Life.AgeSeconds;
            main.SetProcess(false);
            for (int frame = 0; frame < 90; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Check(founder.Life.AgeSeconds > initialAge, "Main scene did not advance animals on physics ticks.");
            if (renderer != null)
                Check(CheckSprites(wildlife.Ground, renderer).Values.Any(sprite => sprite.Animation == "move"),
                    "No movement animation played while the camera streamer was idle.");

            main.Call("generate_world", "kinfield", size);
            var regenerated = world.GetAnimals();
            Check(regenerated != wildlife, "The scene reused its previous animal simulation after generation.");
            Check(initialSprites.Values.All(sprite => !GodotObject.IsInstanceValid(sprite) || sprite.GetParent() == null),
                "Sprites from the previous world remained after regeneration.");
            var newFounder = regenerated.Ground.Members[0].Agent;
            double regeneratedAge = newFounder.Life.AgeSeconds;
            double oldAge = founder.Life.AgeSeconds;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Check(newFounder.Life.AgeSeconds > regeneratedAge && founder.Life.AgeSeconds == oldAge,
                "The scene did not switch its physics ticks to the regenerated animal simulation.");
            main.SetPhysicsProcess(false);

            CheckEscapeAndBlockedDiagonal();
            CheckWeightedRoutes();
            CheckStarvation();
            CheckDoeAndStag();
            CheckProfileOverrides();
            CheckBears();
            CheckLionAndGazelle();
            CheckHitPoints();
            CheckHumanPredation();
            var matured = CheckBunniesAndFoxes(renderer);
            CheckFlyingAnimals(flyingRenderer, eggRenderer, regenerated.Ground);
            matured.UnionWith(CheckGeneratedWorld(world, "kinfield", new(160, 112), renderer, eggRenderer));
            matured.UnionWith(CheckGeneratedWorld(world, "animals-small", new(32, 32), renderer, eggRenderer));
            matured.UnionWith(CheckGeneratedWorld(world, "animals-mainland", new(256, 256), renderer, eggRenderer));
            if (renderer != null)
                Check(matured.Count == 15, $"Not all fifteen entities were rendered growing up: {string.Join(", ", matured)}.");
            GD.Print("Animal headless checks passed.");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private HashSet<AnimalSpecies> CheckGeneratedWorld(WorldChunks world, string seed, Vector2I size,
        Node2D renderer, Node2D eggRenderer)
    {
        world.Generate(seed, size);
        var wildlife = world.GetAnimals();
        if (seed == "kinfield")
        {
            var birds = wildlife.Flying.Members;
            Check(birds.Select(member => member.Agent.Profile.Species).Distinct().Count() == 2
                && birds.GroupBy(member => member.Agent.Perches)
                    .All(group => group.Count(member => member.IsFemale) == 1 && group.Count() == 2),
                "Expected paired robin and songbird founders in each seeded grove.");
            Check(birds.All(member => member.Agent.Perches.All(tile => wildlife.IsPreferredHabitat(member.Agent.Profile.Species, tile))),
                "Bird perches included a tile outside the species' habitat.");
            for (int tick = 0; tick < 30; tick++)
                wildlife.Flying.Advance(0.1);
            Check(birds.Any(member => !member.Agent.IsPerched), "The generated bird population did not take flight.");
        }
        var original = wildlife.Ground.Members.Select(member => (member.Agent.Species, member.Agent.Tile)).ToArray();
        var common = new[] { AnimalSpecies.Chicken, AnimalSpecies.Cow, AnimalSpecies.Sheep, AnimalSpecies.Pig,
            AnimalSpecies.Doe, AnimalSpecies.Stag, AnimalSpecies.BlackBear, AnimalSpecies.BrownBear,
            AnimalSpecies.RedFox, AnimalSpecies.MeadowBunny };
        Check(common.All(species => original.Any(member => member.Species == species)),
            $"{seed}: missing a common founder species.");
        Check(original.Count(member => member.Species == AnimalSpecies.Doe) ==
            original.Count(member => member.Species == AnimalSpecies.Stag), $"{seed}: unmatched deer founders.");
        foreach (var group in wildlife.Ground.Members.Where(member => !IsDoeOrStag(member.Agent.Species))
            .GroupBy(member => member.Agent.Species))
            Check(group.Count(member => member.IsFemale) * 2 == group.Count()
                && group.Count() <= 2 * EntityProfiles.Get(group.Key).Ecology.FounderPairs,
                $"{seed}: {group.Key} founders were not placed in balanced pairs.");
        Check(original.Select(member => member.Tile).Distinct().Count() == original.Length,
            $"{seed}: founders overlapped.");
        if (seed == "kinfield")
            Check(original.Count(member => member.Species == AnimalSpecies.Lion) == 2
                && original.Count(member => member.Species == AnimalSpecies.Gazelle) >= 4,
                $"{seed}: did not seed more gazelles than lions in the savanna.");
        if (seed == "animals-mainland")
            Check(new[] { AnimalSpecies.PolarBear, AnimalSpecies.SnowFox, AnimalSpecies.SnowBunny }
                .All(species => original.Count(member => member.Species == species) >= 2),
                $"{seed}: did not spawn the expected tundra pairs.");
        Check(original.All(member => wildlife.IsPreferredHabitat(member.Species, member.Tile)),
            $"{seed}: founders spawned outside eligible habitat.");
        world.Generate(seed, size);
        wildlife = world.GetAnimals();
        var population = wildlife.Ground;
        Check(original.SequenceEqual(population.Members.Select(member => (member.Agent.Species, member.Agent.Tile))),
            $"{seed}: regeneration changed founder positions.");

        var founders = population.Members.Select(member => member.Agent).ToArray();
        var lastTiles = founders.ToDictionary(animal => animal, animal => animal.Tile);
        HashSet<GroundAnimalAction> actions = [];
        HashSet<AnimalSpecies> moved = [];
        HashSet<AnimalSpecies> fed = [];
        HashSet<AnimalSpecies> newborns = [];
        HashSet<GroundAnimalBehavior> seen = [.. founders];
        Dictionary<Vector2I, double> eggs = [];
        Dictionary<GroundAnimalBehavior, AnimatedSprite2D> juvenileSprites = [];
        HashSet<AnimalSpecies> grewUp = [];
        int hatched = 0;
        double elapsed = 0;
        const double step = 0.1;
        for (int tick = 0; tick < 12_020; tick++)
        {
            population.Advance(step);
            if (eggRenderer != null)
                CheckEggSprites(eggRenderer, population, wildlife.Flying);
            elapsed += step;
            if (renderer != null && (tick % 10 == 0 || tick == 12_019))
            {
                renderer.Call("sync", _renderState.Ground(population), TileSize);
                foreach (var (animal, sprite) in CheckSprites(population, renderer))
                {
                    if (animal.Life.IsMature && juvenileSprites.TryGetValue(animal, out var juvenileSprite))
                    {
                        Check(juvenileSprite == sprite, "Maturation replaced the sprite instead of changing its frames.");
                        grewUp.Add(animal.Species);
                    }
                    else if (!animal.Life.IsMature && !founders.Contains(animal))
                        juvenileSprites.TryAdd(animal, sprite);
                }
            }
            foreach (var egg in population.Eggs)
                eggs.TryAdd(egg.Tile, elapsed);
            foreach (var member in population.Members)
            {
                var animal = member.Agent;
                Check(wildlife.IsWalkable(animal.Tile) && wildlife.IsWalkable(animal.StepTarget),
                    $"{seed}: animal entered blocked terrain at {animal.Tile} -> {animal.StepTarget}.");
                if (lastTiles.TryGetValue(animal, out var last) && last != animal.Tile)
                {
                    moved.Add(animal.Species);
                    var move = animal.Tile - last;
                    Check(Math.Abs(move.X) <= 1 && Math.Abs(move.Y) <= 1, $"{seed}: animal skipped tiles.");
                    if (move.X != 0 && move.Y != 0)
                    {
                        Check(wildlife.IsWalkable(last + new Vector2I(move.X, 0)) &&
                            wildlife.IsWalkable(last + new Vector2I(0, move.Y)), $"{seed}: animal cut a corner.");
                    }
                }
                lastTiles[animal] = animal.Tile;
                if (seen.Add(animal))
                {
                    Check(animal.Life.AgeSeconds == 0 && !animal.Life.IsMature, $"{seed}: offspring was not newborn.");
                    Check(wildlife.IsPreferredHabitat(animal.Species, animal.Tile), $"{seed}: offspring spawned outside eligible habitat.");
                    if (animal.Species == AnimalSpecies.Chicken)
                    {
                        Check(eggs.Remove(animal.Tile, out double laidAt) && elapsed - laidAt >= 20 - step,
                            $"{seed}: chick did not hatch from an incubated egg at its nest.");
                        hatched++;
                    }
                    newborns.Add(animal.Species);
                }
                actions.Add(animal.Action);
                // Below the starting hunger is only possible after claiming live forage.
                if (animal.Hunger < 0.12)
                    fed.Add(animal.Species);
            }
        }

        var deaths = founders.GroupBy(animal => animal.Life.DeathCause)
            .Select(group => $"{group.Key?.ToString() ?? "alive"}={group.Count()}");
        GD.Print($"{seed} {size}: actions [{string.Join(", ", actions)}]; fed [{string.Join(", ", fed)}]; "
            + $"offspring [{string.Join(", ", newborns)}]; chicks hatched={hatched}; founder deaths [{string.Join(", ", deaths)}].");
        Check(actions.IsSupersetOf([GroundAnimalAction.Roam, GroundAnimalAction.Graze, GroundAnimalAction.Rest]),
            $"{seed}: did not observe roaming, grazing, and resting.");
        Check(moved.IsSupersetOf(original.Select(member => member.Species)), $"{seed}: not all entities moved.");
        Check(fed.Contains(AnimalSpecies.BlackBear) && fed.Contains(AnimalSpecies.BrownBear),
            $"{seed}: woodland bears did not feed.");
        Check(founders.All(animal => animal.Life.DeathCause != null && !population.Members.Any(member => member.Agent == animal)),
            $"{seed}: dead founders remained in the population.");
        Check(founders.Any(animal => animal.Life.DeathCause == AnimalDeathCause.OldAge), $"{seed}: old age not observed.");
        return grewUp;
    }

    private void CheckFlyingAnimals(Node2D renderer, Node2D eggRenderer, GroundAnimalPopulation ground)
    {
        Vector2I[] perches = [new(0, 0), new(3, 0), new(6, 0), new(3, 3), new(6, 3)];
        foreach (var species in new[] { AnimalSpecies.Robin, AnimalSpecies.Songbird })
        {
            var profile = EntityProfiles.Get(species);
            var birds = new FlyingAnimalPopulation(species.ToString());
            birds.Seed(profile, [perches]);
            var founders = birds.Members.Select(member => member.Agent).ToArray();
            Check(founders.Length == 2, $"{species}: expected a breeding pair.");
            HashSet<FlyingAnimalPose> poses = [];
            bool positiveAltitude = false;
            bool hatched = false;
            bool matured = false;
            FlyingAnimalBehavior fledgling = null;
            AnimatedSprite2D fledglingSprite = null;
            bool adultArtwork = false;
            HashSet<FlyingAnimalPose> renderedFlight = [];
            double firstEggAt = double.PositiveInfinity;
            for (int tick = 1; tick <= 12020; tick++)
            {
                birds.Advance(0.1);
                if (eggRenderer != null)
                    CheckEggSprites(eggRenderer, ground, birds);
                double elapsed = tick * 0.1;
                if (birds.Eggs.Count > 0 && double.IsPositiveInfinity(firstEggAt))
                    firstEggAt = elapsed;
                if (renderer != null && (tick < 130 || tick % 5 == 0))
                {
                    renderer.Call("sync", _renderState.Flying(birds), TileSize);
                    Check(renderer.GetChildCount() == birds.Members.Count, $"{species}: renderer kept a stale sprite.");
                    var sprites = renderer.GetChildren().OfType<AnimatedSprite2D>().ToList();
                    foreach (var member in birds.Members)
                    {
                        var bird = member.Agent;
                        string clip = bird.Pose.ToString().ToLowerInvariant();
                        var position = (bird.Position + new Vector2(0.55f, 0.72f)) * TileSize;
                        int index = sprites.FindIndex(view => MatchesBirdSprite(view, bird, clip, position));
                        Check(index >= 0, $"{species}: missing sprite with the right position, layer, and timing for {clip}.");
                        var sprite = sprites[index];
                        sprites.RemoveAt(index);
                        if (!bird.IsPerched)
                            renderedFlight.Add(bird.Pose);
                        if (member.BornInWorld && !bird.Life.IsMature && fledgling == null)
                        {
                            var frame = (AtlasTexture)sprite.SpriteFrames.GetFrameTexture("idle", 0);
                            Check(frame.Atlas.ResourcePath.Contains("/fledgeling/"), $"{species}: expected fledgling artwork.");
                            fledgling = bird;
                            fledglingSprite = sprite;
                        }
                        if (bird == fledgling && bird.Life.IsMature)
                        {
                            var frame = (AtlasTexture)fledglingSprite.SpriteFrames.GetFrameTexture("idle", 0);
                            adultArtwork = !frame.Atlas.ResourcePath.Contains("/fledgeling/");
                        }
                    }
                }
                foreach (var member in birds.Members)
                {
                    var bird = member.Agent;
                    poses.Add(bird.Pose);
                    positiveAltitude |= bird.Altitude > 0.5f;
                    Check(perches.Contains(bird.Destination)
                        && (!bird.IsPerched || (Vector2)bird.Destination == bird.Position && bird.Altitude == 0),
                        $"{species}: a bird landed away from a valid perch.");
                    if (member.BornInWorld && !hatched)
                    {
                        Check(elapsed - firstEggAt >= 19.99 && !bird.Life.IsMature, $"{species}: invalid incubation or hatchling age.");
                        hatched = true;
                    }
                    matured |= member.BornInWorld && bird.Life.IsMature;
                }
            }
            Check(positiveAltitude && poses.IsSupersetOf([FlyingAnimalPose.Takeoff, FlyingAnimalPose.Fly, FlyingAnimalPose.Land, FlyingAnimalPose.Feed, FlyingAnimalPose.Rest]),
                $"{species}: flight or perch behavior was not observed.");
            Check(hatched && matured && founders.All(bird => bird.Life.DeathCause == AnimalDeathCause.OldAge),
                $"{species}: hatching, maturation, or retirement was not observed.");
            if (renderer != null)
                Check(adultArtwork && renderedFlight.IsSupersetOf([FlyingAnimalPose.Takeoff, FlyingAnimalPose.Fly, FlyingAnimalPose.Land]),
                    $"{species}: did not render all flight stages and the fledgling-to-adult transition.");
        }
    }

    private static bool MatchesBirdSprite(AnimatedSprite2D sprite, FlyingAnimalBehavior bird, string clip, Vector2 position)
    {
        if (sprite.Position != position || sprite.Animation != clip || sprite.SpriteFrames.GetFrameCount(clip) != 16)
            return false;
        if (bird.IsPerched)
            return sprite.ZIndex == 0 && sprite.IsPlaying();
        int frames = sprite.SpriteFrames.GetFrameCount(clip);
        int expectedFrame = bird.Pose == FlyingAnimalPose.Fly
            ? (int)(bird.FlightPoseTime * sprite.SpriteFrames.GetAnimationSpeed(clip)) % frames
            : Math.Clamp((int)(bird.FlightPoseTime * frames), 0, frames - 1);
        return sprite.ZIndex == 1 && !sprite.IsPlaying() && sprite.Frame == expectedFrame;
    }

    private void CheckEggSprites(Node2D renderer, GroundAnimalPopulation ground, FlyingAnimalPopulation birds)
    {
        renderer.Call("sync", _renderState.Eggs(ground, birds), TileSize);
        Check(renderer.GetChildCount() == ground.Eggs.Count + birds.Eggs.Count,
            "Egg sprites did not match the active eggs.");
        foreach (var node in renderer.GetChildren())
        {
            var sprite = (Sprite2D)node;
            var atlas = (AtlasTexture)sprite.Texture;
            int cell = sprite.GetMeta("species_name").AsString() switch { "Robin" => 0, "Songbird" => 1, _ => 2 };
            Check(atlas.Atlas.ResourcePath.EndsWith("/animal_eggs_4x4.svg")
                && atlas.Region.Position.X == cell * atlas.Region.Size.X,
                "Egg did not use its species' configured atlas frame.");
        }
    }

    private static bool IsDoeOrStag(AnimalSpecies species) => species is AnimalSpecies.Doe or AnimalSpecies.Stag;

    private static bool IsFox(AnimalSpecies species) => species is AnimalSpecies.RedFox or AnimalSpecies.SnowFox;

    private static bool IsBear(AnimalSpecies species) =>
        species is AnimalSpecies.BlackBear or AnimalSpecies.BrownBear or AnimalSpecies.PolarBear;

    private static bool ProfileHunts(AnimalSpecies predator, AnimalSpecies prey) =>
        EntityProfiles.Get(predator).Hunt?.Prey.Contains(prey) == true;

    private static void CheckProfileOverrides()
    {
        var defaults = EntityProfiles.Get(AnimalSpecies.MeadowBunny);
        var profile = defaults with
        {
            Name = "Test Bunny",
            Habitats = Habitat.Savanna,
            Rates = defaults.Rates with { InitialHunger = 0.25, HungerPerSecond = 0.08, TilesPerSecond = 1 },
            Life = defaults.Life with { MaturitySeconds = 2 },
        };
        Check(profile.Prefers(RegionType.Savanna) && !profile.Prefers(RegionType.Forest), "Habitat override had no effect.");
        var navigation = new GroundAnimalNavigation(tile => tile.Y == 0 && Math.Abs(tile.X) < 3, _ => true);
        var animal = new GroundAnimalBehavior(profile, Vector2I.Zero, navigation, new Random(1));
        animal.Tick(0.25, [Vector2.Right], _ => false, _ => false);
        Check(animal.DisplayName == "Test Bunny" && Math.Abs(animal.Hunger - 0.27) < 0.0001
            && Math.Abs(animal.Position.X + 0.4f) < 0.0001, "Name, metabolism, or movement did not use the profile.");
        animal.Tick(1.75, [], _ => false, _ => false);
        Check(animal.Life.IsMature, "Lifecycle did not use the profile.");

        var redFox = EntityProfiles.Get(AnimalSpecies.RedFox);
        redFox = redFox with
        {
            Rates = redFox.Rates with { InitialHunger = 0.8 },
            Hunt = redFox.Hunt with { Prey = [AnimalSpecies.Cow] },
        };
        var fox = new GroundAnimalBehavior(redFox, Vector2I.Zero, navigation, new Random(1));
        var cow = new GroundAnimalBehavior(AnimalSpecies.Cow, Vector2I.Right, navigation, new Random(1));
        fox.TickWithWildlife(1, [], _ => false, _ => false, [animal]);
        Check(fox.Action != GroundAnimalAction.Hunt, "Predator still selected prey removed from its profile.");
        fox = new(redFox, Vector2I.Zero, navigation, new Random(1));
        fox.TickWithWildlife(1, [], _ => false, _ => false, [cow]);
        Check(fox.Action == GroundAnimalAction.Hunt, "Predator did not select prey added to its profile.");
    }

    private HashSet<AnimalSpecies> CheckBunniesAndFoxes(Node2D renderer)
    {
        HashSet<AnimalSpecies> matured = [];
        Vector2I[] habitat = [.. Enumerable.Range(0, 5).Select(x => new Vector2I(x, 0))];
        var navigation = new GroundAnimalNavigation(tile => tile.Y == 0 && tile.X is >= 0 and < 5, _ => true);
        foreach (var (foxKind, bunnyKind) in new[]
        {
            (AnimalSpecies.RedFox, AnimalSpecies.MeadowBunny),
            (AnimalSpecies.SnowFox, AnimalSpecies.SnowBunny),
        })
        {
            bool red = foxKind == AnimalSpecies.RedFox;
            Check(ProfileHunts(foxKind, AnimalSpecies.Chicken) == red
                && ProfileHunts(foxKind, AnimalSpecies.Penguin) != red,
                $"{foxKind}: legacy prey list changed.");
            var fox = new GroundAnimalBehavior(foxKind, Vector2I.Zero, navigation, new Random(1));
            var bunny = new GroundAnimalBehavior(bunnyKind, new(4, 0), navigation, new Random(2));
            int warmup = (int)Math.Ceiling(fox.Profile.Hunt.HungerThreshold / fox.Profile.Rates.HungerPerSecond);
            for (int second = 0; second < warmup; second++)
                fox.TickWithWildlife(1, [], _ => false, _ => false, [bunny], Vector2I.Zero);
            HashSet<PredatorHuntStage> stages = [];
            for (int tick = 0; tick < 300 && (bunny.Life.DeathCause == null || fox.Action == GroundAnimalAction.Hunt); tick++)
            {
                fox.TickWithWildlife(0.1, [], _ => false, _ => false, [bunny]);
                if (fox.HuntStage is { } stage)
                    stages.Add(stage);
            }
            Check(stages.SetEquals([PredatorHuntStage.Stalk, PredatorHuntStage.Charge, PredatorHuntStage.Attack, PredatorHuntStage.Feed])
                && bunny.Life.DeathCause == AnimalDeathCause.Predation && fox.Hunger < 0.3,
                $"{foxKind}: did not stalk, chase, pounce and feed.");
            var survivor = new GroundAnimalBehavior(bunnyKind, new(2, 0), navigation, new Random(3));
            survivor.Tick(0.25, [Vector2.Right], _ => true, _ => true);
            Check(survivor.Action == GroundAnimalAction.Flee && survivor.Position.X > 2, $"{bunnyKind}: did not flee.");

            var life = new AnimalLife(bunnyKind);
            life.Advance(29, 0, 0);
            Check(!life.IsMature, $"{bunnyKind}: matured early.");
            life.Advance(1, 0, 0);
            Check(life.IsMature && life.MateRadiusInTiles == 10, $"{bunnyKind}: maturity or mate radius changed.");
            life.Advance(99, 1, 1);
            Check(life.DeathCause == null, $"{bunnyKind}: starved early.");
            life.Advance(1, 1, 1);
            Check(life.DeathCause == AnimalDeathCause.Starvation, $"{bunnyKind}: did not starve on schedule.");

            foreach (var species in new[] { foxKind, bunnyKind })
            {
                var pair = new GroundAnimalPopulation(species.ToString(), (_, _) => true, (_, _) => true);
                SeedPair(pair, species, habitat, navigation);
                for (int tick = 0; tick < 3000 && pair.Members.Count == 2; tick++)
                {
                    if (species == foxKind)
                        foreach (var member in pair.Members)
                            member.Agent.Feed(0.1);
                    pair.Advance(0.1);
                }
                Check(pair.Members.Count == 3 && pair.Members[2].BornInWorld
                    && pair.Members[2].Agent.Species == species && !pair.Members[2].Agent.Life.IsMature,
                    $"{species}: expected a kit of the same entity kind.");
                if (renderer == null)
                    continue;
                var kit = pair.Members[2].Agent;
                renderer.Call("sync", _renderState.Ground(pair), TileSize);
                var sprite = CheckSprites(pair, renderer)[kit];
                var juvenileFrames = sprite.SpriteFrames;
                for (int second = 0; second < 91 && !kit.Life.IsMature; second++)
                    pair.Advance(1);
                renderer.Call("sync", _renderState.Ground(pair), TileSize);
                Check(kit.Life.IsMature && CheckSprites(pair, renderer)[kit] == sprite
                    && sprite.SpriteFrames != juvenileFrames, $"{species}: kit did not grow into the correct adult sprite.");
                matured.Add(species);
            }
        }
        return matured;
    }

    private static void CheckLionAndGazelle()
    {
        var navigation = new GroundAnimalNavigation(tile => tile.Y == 0 && tile.X is >= 0 and <= 8, _ => true);
        var lion = new GroundAnimalBehavior(AnimalSpecies.Lion, Vector2I.Zero, navigation, new Random(1));
        var gazelle = new GroundAnimalBehavior(AnimalSpecies.Gazelle, new(6, 0), navigation, new Random(2));
        Check(lion.Hunger == 0, "Lion did not start satiated.");
        bool ConsumeForage(Vector2I _) => throw new InvalidOperationException("Lion grazed.");
        int warmup = (int)Math.Ceiling(lion.Profile.Hunt.HungerThreshold / lion.Profile.Rates.HungerPerSecond);
        for (int second = 0; second < warmup; second++)
            lion.TickWithWildlife(1, [], _ => true, ConsumeForage, [gazelle], Vector2I.Zero);
        HashSet<PredatorHuntStage> stages = [];
        for (int tick = 0; tick < 300 && (gazelle.Life.DeathCause == null || lion.Action == GroundAnimalAction.Hunt); tick++)
        {
            lion.TickWithWildlife(0.1, [], _ => true, ConsumeForage, [gazelle]);
            if (lion.HuntStage is { } stage)
                stages.Add(stage);
        }
        Check(stages.SetEquals([PredatorHuntStage.Stalk, PredatorHuntStage.Charge, PredatorHuntStage.Attack, PredatorHuntStage.Feed])
            && gazelle.Life.DeathCause == AnimalDeathCause.Predation && lion.Hunger < 0.3,
            "Lion did not stalk, chase, catch, and feed on the gazelle.");

        var survivor = new GroundAnimalBehavior(AnimalSpecies.Gazelle, new(4, 0), navigation, new Random(3));
        survivor.Tick(0.25, [new Vector2(3, 0)], _ => true, _ => true);
        Check(survivor.Action == GroundAnimalAction.Flee && survivor.Position.X > 4,
            "Gazelle did not flee an approaching predator.");

        Vector2I[] habitat = [.. Enumerable.Range(0, 9).Select(x => new Vector2I(x, 0))];
        foreach (var species in new[] { AnimalSpecies.Lion, AnimalSpecies.Gazelle })
        {
            var pair = new GroundAnimalPopulation(species.ToString(), (_, _) => true, (_, _) => true);
            SeedPair(pair, species, habitat, navigation);
            for (int tick = 0; tick < 3200 && pair.Members.Count == 2; tick++)
            {
                if (species == AnimalSpecies.Lion)
                    foreach (var member in pair.Members)
                        member.Agent.Feed(0.1); // Isolate breeding from prey availability.
                pair.Advance(0.1);
            }
            Check(pair.Members.Count == 3 && pair.Members[2].BornInWorld
                && pair.Members[2].Agent.Species == species && !pair.Members[2].Agent.Life.IsMature,
                $"{species}: expected a juvenile of the same kind.");
        }
    }

    private static void CheckHitPoints()
    {
        foreach (var species in Enum.GetValues<AnimalSpecies>())
        {
            var life = new AnimalLife(species);
            var hp = life.HP;
            Check(hp.Maximum > 0 && hp.Fraction == 1, $"{species} did not spawn at full health.");
            life.TakeHit(5, AnimalDeathCause.HumanDefense);
            life.Advance(8, 0, 0);
            Check(hp.Current == hp.Maximum - 5, $"{species} healed during combat recovery.");
            life.Advance(1, 0, 0);
            Check(hp.Current > hp.Maximum - 5 && hp.Fraction < 1, $"{species} did not recover.");
            life.TakeHit(hp.Maximum, AnimalDeathCause.HumanDefense);
            life.TakeHit(1, AnimalDeathCause.Predation);
            life.Advance(10, 0, 0);
            Check(hp.Current == 0 && life.DeathCause == AnimalDeathCause.HumanDefense,
                $"{species} revived or changed death cause.");
        }
    }

    private static void CheckHumanPredation()
    {
        static bool Walkable(Vector2I tile) => tile.Y == 0 && tile.X is >= 0 and <= 2;
        var navigation = new GroundAnimalNavigation(Walkable, Walkable);
        var lion = EntityProfiles.Get(AnimalSpecies.Lion);
        var ledger = new PopulationLedger();
        var humans = new HumanEnvironment(Walkable) { Ledger = ledger };
        var human = new HumanAgent(humans, Vector2I.Right, seed: 1);
        var population = new GroundAnimalPopulation("human-predation", (_, _) => false, (_, _) => false, ledger)
            { Humans = humans };

        Check(population.TryPlace(lion, Vector2I.Zero, navigation) && population.TryPlace(lion, new(2, 0), navigation),
            "The human predation fixture could not place both lions.");
        const double delta = 0.1;
        int warmupTicks = (int)Math.Ceiling(0.84 / (lion.Rates.HungerPerSecond * delta));
        for (int tick = 0; tick < warmupTicks; tick++)
            population.Advance(delta);
        Check(human.Death == HumanDeath.None && population.Members.All(member => member.Agent.HuntStage == null),
            "A lion below the human prey threshold started a hunt.");

        for (int tick = 0; tick < 200 && human.Needs.Health == 1; tick++)
            population.Advance(delta);
        Check(human.Needs.Health is > 0 and < 1 && human.CanBeHunted
            && population.Members.All(member => member.Agent.HuntStage != PredatorHuntStage.Feed),
            "A nonfatal strike killed the human or fed a predator.");
        for (int tick = 0; tick < 200; tick++)
            population.Advance(delta);
        Check(human.Needs.HP.Current == 0 && human.Death == HumanDeath.Predation && !humans.HasTraffic(Vector2I.Right),
            "A hungry lion did not capture the exposed human and clear its traffic.");
        Check(population.Members.Count(member => member.Agent.Hunger < 0.2) == 1,
            "Exactly one lion should feed from a captured human.");
        Check(ledger.Events.Count(entry => entry.Id == human.PopulationId && entry.Kind == "death"
            && entry.Detail == "Predation") == 1, "Human predation was not recorded exactly once.");
    }

    private static void CheckBears()
    {
        Vector2I[] habitat = [.. Enumerable.Range(0, 5).Select(x => new Vector2I(x, 0))];
        var navigation = new GroundAnimalNavigation(tile => tile.Y == 0 && tile.X is >= 0 and < 5, _ => true);
        var blockedNavigation = new GroundAnimalNavigation(tile => tile.Y == 0 && tile.X is 0 or 2, _ => true);
        foreach (var species in new[] { AnimalSpecies.BlackBear, AnimalSpecies.BrownBear, AnimalSpecies.PolarBear })
        {
            var preyKind = species == AnimalSpecies.PolarBear ? AnimalSpecies.Penguin : AnimalSpecies.Doe;
            Check(!ProfileHunts(species, AnimalSpecies.Chicken)
                && ProfileHunts(species, AnimalSpecies.Sheep) == (species != AnimalSpecies.PolarBear),
                $"{species}: legacy prey list changed.");
            var prey = new GroundAnimalBehavior(preyKind, new(4, 0), navigation, new Random(2));
            var bear = new GroundAnimalBehavior(species, Vector2I.Zero, navigation, new Random(1));
            // Keep the bear at its starting tile until hungry so the chase cannot begin in attack range.
            for (int second = 0; second < 43; second++)
                bear.TickWithWildlife(1, [], _ => false, _ => false, [prey], Vector2I.Zero);
            HashSet<PredatorHuntStage> stages = [];
            bool fed = false;
            for (int tick = 0; tick < 1000; tick++)
            {
                bear.TickWithWildlife(0.1, [], _ => false, _ => false, [prey]);
                if (bear.HuntStage is { } stage)
                    stages.Add(stage);
                if (prey.Life.DeathCause == AnimalDeathCause.Predation && bear.Hunger < 0.3)
                {
                    fed = true;
                    break;
                }
            }
            Check(fed && stages.SetEquals([PredatorHuntStage.Charge, PredatorHuntStage.Attack, PredatorHuntStage.Feed]),
                $"{species}: did not charge, catch reachable prey, and feed.");

            bear = new(species, Vector2I.Zero, blockedNavigation, new Random(3));
            prey = new(preyKind, new(2, 0), blockedNavigation, new Random(4));
            for (int second = 0; second < 110; second++)
                bear.TickWithWildlife(1, [], _ => false, _ => false, [prey]);
            Check(bear.Position == Vector2.Zero && prey.Life.DeathCause == null,
                $"{species}: reached prey across a blocked tile.");

            var pair = new GroundAnimalPopulation(species.ToString(), (_, _) => true, (_, _) => true);
            SeedPair(pair, species, habitat, navigation);
            for (int tick = 0; tick < 3000 && pair.Members.Count == 2; tick++)
                pair.Advance(0.1);
            Check(pair.Members.Count == 3 && pair.Members[2] is { BornInWorld: true }
                && pair.Members[2].Agent.Species == species && !pair.Members[2].Agent.Life.IsMature,
                $"{species}: did not produce a cub of its own entity kind.");
        }
    }

    private static void CheckDoeAndStag()
    {
        Vector2I[] habitat = [.. Enumerable.Range(0, 5).Select(x => new Vector2I(x, 0))];
        var navigation = new GroundAnimalNavigation(tile => tile.Y == 0 && tile.X is >= 0 and < 5, _ => true);
        var pair = new GroundAnimalPopulation("doe and stag", (_, _) => true, (_, _) => true);
        SeedPair(pair, AnimalSpecies.Doe, habitat, navigation);
        Check(pair.Members.Count == 2 && pair.Members[0] is { IsFemale: true, Agent.Species: AnimalSpecies.Doe }
            && pair.Members[1] is { IsFemale: false, Agent.Species: AnimalSpecies.Stag },
            "Doe and stag did not spawn as independent entities in their legacy breeding roles.");
        var founders = pair.Members.ToArray();
        for (int tick = 0; tick < 449; tick++)
        {
            pair.Advance(0.1);
            Check(pair.Members.Count == 2, "A doe bred before the pair matured.");
        }
        for (int tick = 0; tick < 2500 && pair.Members.Count == 2; tick++)
            pair.Advance(0.1);
        Check(pair.Members.Count == 3 && pair.Eggs.Count == 0 && pair.Members[2].BornInWorld
            && IsDoeOrStag(pair.Members[2].Agent.Species)
            && pair.Members[2].IsFemale == (pair.Members[2].Agent.Species == AnimalSpecies.Doe)
            && pair.Members[2].Agent.Life.AgeSeconds == 0 && founders.All(member => !member.Agent.CanBreed),
            "Doe and stag did not produce a live fawn with its own entity kind and enter cooldown.");

        foreach (var species in new[] { AnimalSpecies.Doe, AnimalSpecies.Stag })
        {
            var animal = new GroundAnimalBehavior(species, new(2, 0), navigation, new Random(1));
            animal.Tick(0.25, [new Vector2(3, 0)], _ => false, _ => false);
            Check(animal.Action == GroundAnimalAction.Flee && Math.Abs(animal.Position.X - 1.72) < 0.001,
                $"{species}: legacy flee speed or direction changed.");
            var life = new AnimalLife(species);
            life.Advance(44, 0, 0);
            Check(!life.IsMature, $"{species}: matured early.");
            life.Advance(1, 0, 0);
            Check(life.IsMature && life.CanBreed(0.6, 0.65, 0), $"{species}: legacy maturity or breeding limits changed.");
            life.StartBreedingCooldown();
            life.Advance(99, 0, 0);
            Check(!life.CanBreed(0, 0, 0), $"{species}: cooldown ended early.");
            life.Advance(1, 0, 0);
            Check(life.CanBreed(0, 0, 0), $"{species}: cooldown did not end after 100 seconds.");
            life.Advance(89, 1, 1);
            Check(life.DeathCause == null, $"{species}: starved early.");
            life.Advance(1, 1, 1);
            Check(life.DeathCause == AnimalDeathCause.Starvation, $"{species}: did not starve after 90 seconds.");
        }
    }

    private static Dictionary<GroundAnimalBehavior, AnimatedSprite2D> CheckSprites(GroundAnimalPopulation population, Node2D renderer)
    {
        var sprites = renderer.GetChildren().OfType<AnimatedSprite2D>().ToList();
        Check(sprites.Count == population.Members.Count, "The sprite count did not match the live population.");
        Dictionary<GroundAnimalBehavior, AnimatedSprite2D> matched = [];
        foreach (var member in population.Members)
        {
            var animal = member.Agent;
            string species = animal.Species.ToString().ToLowerInvariant();
            string folder = animal.Species switch
            {
                AnimalSpecies.BlackBear => "bear/black",
                AnimalSpecies.BrownBear => "bear/brown",
                AnimalSpecies.PolarBear => "bear/polar",
                AnimalSpecies.MeadowBunny => "bunny/meadow",
                AnimalSpecies.SnowBunny => "bunny/snow",
                AnimalSpecies.RedFox => "fox/red",
                AnimalSpecies.SnowFox => "fox/snow",
                _ => species,
            };
            string path = $"res://assets/animals/{folder}/";
            string clip = animal.Action switch
            {
                GroundAnimalAction.Roam => "move",
                GroundAnimalAction.Graze => !animal.IsFeeding ? "move"
                    : animal.Profile.Art.ForageSheet == "feed" ? "feed" : "graze",
                GroundAnimalAction.Rest => "rest",
                GroundAnimalAction.Produce => "produce",
                GroundAnimalAction.Flee => "flee",
                GroundAnimalAction.Hunt when IsFox(animal.Species) => animal.HuntStage switch
                {
                    PredatorHuntStage.Stalk => "move",
                    PredatorHuntStage.Charge => "flee",
                    PredatorHuntStage.Attack => "pounce",
                    _ => "feed",
                },
                GroundAnimalAction.Hunt when animal.HuntStage == PredatorHuntStage.Charge
                    && animal.Species == AnimalSpecies.Lion => "chase",
                GroundAnimalAction.Hunt => animal.HuntStage?.ToString().ToLowerInvariant(),
                _ => "idle",
            };
            bool juvenile = member.BornInWorld && !animal.Life.IsMature;
            var position = (animal.Position + new Vector2(0.5f, 0.625f)) * TileSize;
            int index = sprites.FindIndex(sprite =>
            {
                if (sprite.Position != position || sprite.Animation != clip || !sprite.IsPlaying())
                    return false;
                var idle = (AtlasTexture)sprite.SpriteFrames.GetFrameTexture("idle", 0);
                string sheet = idle.Atlas.ResourcePath;
                if (!sheet.StartsWith(path) || sheet[path.Length..].Contains('/') != juvenile)
                    return false;
                return !IsDoeOrStag(animal.Species) || sheet.EndsWith(juvenile
                    ? "/fawn/animal_deer_fawn_idle_4x4.svg"
                    : $"/animal_deer_{species}_idle_4x4.svg");
            });
            Check(index >= 0, $"No {species} sprite with the correct stage, position, and animation.");
            var sprite = sprites[index];
            Check(sprite.SpriteFrames.GetFrameCount(clip) == 16 && float.IsFinite(sprite.Scale.Y) && sprite.Scale.Y > 0,
                $"Invalid animation frames or scale for {species}.");
            if (IsBear(animal.Species))
                Check(sprite.SpriteFrames.GetFrameCount("charge") == 16 && sprite.SpriteFrames.GetFrameCount("feed") == 16
                    && sprite.SpriteFrames.GetFrameCount("attack") == 16
                    && sprite.SpriteFrames.GetAnimationLoopMode("attack") == SpriteFrames.LoopMode.None,
                    $"{species}: hunt animations are missing or the attack loops.");
            if (animal.Species == AnimalSpecies.Lion)
                Check(sprite.SpriteFrames.GetFrameCount("stalk") == 16
                    && sprite.SpriteFrames.GetFrameCount("chase") == 16
                    && sprite.SpriteFrames.GetFrameCount("attack") == 16
                    && sprite.SpriteFrames.GetFrameCount("feed") == 16, "Lion hunt animations are incomplete.");
            if (IsFox(animal.Species))
                Check(sprite.SpriteFrames.GetFrameCount("pounce") == 16
                    && sprite.SpriteFrames.GetAnimationLoopMode("pounce") == SpriteFrames.LoopMode.None,
                    $"{species}: missing non-looping pounce animation.");
            matched.Add(animal, sprite);
            sprites.RemoveAt(index);
        }
        return matched;
    }

    private static void CheckEscapeAndBlockedDiagonal()
    {
        var navigation = new GroundAnimalNavigation(tile => tile.Y == 0 && Math.Abs(tile.X) <= 3, _ => true);
        var sheep = new GroundAnimalBehavior(AnimalSpecies.Sheep, Vector2I.Zero, navigation, new Random(1));
        sheep.Tick(0.25, [Vector2.Right], _ => false, _ => false);
        Check(sheep.Action == GroundAnimalAction.Flee && sheep.Position.X < 0 && !sheep.IsAtTile,
            "Sheep did not flee away from an emergency threat.");
        sheep.Tick(0.7, [Vector2.Left], _ => false, _ => false);
        Check(sheep.Tile == Vector2I.Left && sheep.IsAtTile, "Sheep retargeted before finishing a safe tile step.");

        navigation = new(tile => tile == Vector2I.Zero || tile == Vector2I.One, _ => true);
        Check(!navigation.CanMove(Vector2I.Zero, Vector2I.One)
            && navigation.FindRoute(Vector2I.Zero, tile => tile == Vector2I.One, 1) == null,
            "A diagonal route cut across two blocked tiles.");

        navigation = new(_ => true, _ => true, (from, to) => from != Vector2I.Right || to != Vector2I.One);
        Check(!navigation.CanMove(Vector2I.Zero, Vector2I.One)
            && navigation.FindRoute(Vector2I.Zero, tile => tile == Vector2I.One, 1) == null,
            "A diagonal route ignored a blocked edge from a side tile.");
    }

    private static void CheckWeightedRoutes()
    {
        Vector2I goal = new(2, 0);
        Vector2I detour = new(1, -1);
        var navigation = new GroundAnimalNavigation(
            tile => tile.X is >= 0 and <= 2 && tile.Y is -1 or 0,
            tile => tile.Y == -1 || tile == goal);

        var direct = navigation.FindRoute(Vector2I.Zero, tile => tile == goal, 2);
        var preferred = navigation.FindRoute(Vector2I.Zero, tile => tile == goal, 2, outsidePenalty: 2);
        Check(navigation.FindRoute(Vector2I.Zero, tile => tile == goal, 1, outsidePenalty: 2) == null,
            "Weighted search exceeded the step limit.");
        Check(direct != null && direct.SequenceEqual([Vector2I.Right, goal]),
            "Unweighted search changed its first-discovered route or a later search modified it.");
        Check(preferred != null && preferred.SequenceEqual([detour, goal]),
            "Weighted search did not revisit the goal via the cheaper habitat route.");
    }

    private static void CheckStarvation()
    {
        Vector2I[] tiles = [.. Enumerable.Range(0, 12).Select(x => new Vector2I(x, 0))];
        var navigation = new GroundAnimalNavigation(tile => tile.Y == 0 && tile.X is >= 0 and < 12, _ => true);
        var population = new GroundAnimalPopulation("no forage", (_, _) => false, (_, _) => false);
        foreach (var species in new[] { AnimalSpecies.Chicken, AnimalSpecies.Cow, AnimalSpecies.Sheep, AnimalSpecies.Pig })
            SeedPair(population, species, tiles, navigation);
        var founders = population.Members.ToArray();
        Check(founders.Length == 8, "Starvation fixture did not initialize all founder pairs.");
        for (int second = 0; second < 200; second++)
            population.Advance(1);
        Check(founders.Where(member => member.Agent.Species == AnimalSpecies.Cow)
                .All(member => member.Agent.Life.DeathCause == AnimalDeathCause.Starvation)
            && population.Members.Count == 6, "Cows did not starve and leave the population before other species.");
        for (int second = 200; second < 250; second++)
            population.Advance(1);
        Check(population.Members.Count == 0 && founders.All(member =>
            member.Agent.Life.DeathCause == AnimalDeathCause.Starvation), "Starved animals were not retired.");
    }

    private static void SeedPair(GroundAnimalPopulation population, AnimalSpecies species,
        IReadOnlyList<Vector2I> tiles, GroundAnimalNavigation navigation)
    {
        var habitat = new GroundAnimalPopulation.HabitatMap(navigation, tiles);
        population.SeedProfile(EntityProfiles.Get(species), habitat, habitat);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
