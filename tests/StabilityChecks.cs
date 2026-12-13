using System;
using System.Linq;
using Godot;
using Kinfield.Chunks;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Simulation;

namespace Kinfield.Tests;

public partial class StabilityChecks : Node
{
    public override void _Ready()
    {
        try
        {
            VillageJobChecks.Run();
            CheckFamilyDiagnostics();
            CheckDependentLimit();
            HumanCharacteristicChecks.Run();
            HumanFamilyChecks.Run();
            HumanHousingChecks.Run();
            HumanTraitChecks.Run();
            CheckSpeed();
            GD.Print("Stability checks passed.");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private void CheckSpeed()
    {
        var scene = GD.Load<PackedScene>("res://world/world.tscn").Instantiate();
        AddChild(scene);
        var world = scene.Get("_world").As<WorldChunks>();
        CheckJobProfile(world);
        CheckLegacySave(world);
        world.HumanFounderCount = HumanEntityProfile.OriginalFounderCount;
        PopulationLedger.Event[] expected = null;
        foreach (int speed in new[] { 1, 2, 4 })
        {
            scene.Call("_present_world", world.GenerateForMode("animals-small", new(128, 128),
                GeneticMode.NonGA, legacyTraits: true));
            world.GetHumans().Environment.UseVillageJobs = false; // Reference birth at 1248.15 s.
            // Fast-forward to the second before the first reference birth.
            for (int i = 0; i < 1248 * 60; i++) world.AdvanceSimulation(1.0 / 60);
            int before = world.Population.Events.Count;
            double time = world.GetHumans().Environment.Time;
            scene.Call("_set_simulation_speed", 0);
            scene.Call("_physics_process", 1.0 / 60);
            Require(!scene.IsPhysicsProcessing() && world.GetHumans().Environment.Time == time
                && world.Population.Events.Count == before, "Pause advanced the world.");
            scene.Call("_set_simulation_speed", speed);
            for (int i = 0; i < 60 / speed; i++) scene.Call("_physics_process", 1.0 / 60);
            Require(scene.IsPhysicsProcessing() && Math.Abs(world.GetHumans().Environment.Time - time - 1) < 1e-6
                && world.Population.Events.Skip(before).Any(e => e.Species == "Human" && e.Kind == "birth"),
                "Speed check did not cross a birth in one simulated second.");
            expected ??= world.Population.Events.ToArray();
            Require(expected.SequenceEqual(world.Population.Events), "Simulation speed changed the ledger.");
        }
    }

    private static void CheckLegacySave(WorldChunks world)
    {
        string path = ProjectSettings.GlobalizePath($"res://.godot/legacy-traits-{Guid.NewGuid()}.kinfield");
        try
        {
            world.GenerateForMode("42", new(128, 128), GeneticMode.GA, legacyTraits: true);
            var founders = world.GetHumans().Environment.Humans.Select(h => h.Traits).ToArray();
            for (int i = 0; i < 2; i++)
            {
                world.AdvanceSimulation(1.0 / 60);
                Require(world.SaveGame(path, Vector2.Zero, 1, 1, false, -1) && world.ReadSave(path).Count > 0
                    && world.RestoreGame().HasArea(), "Could not restore a version 1 save.");
                var people = world.GetHumans();
                Require(people.InspectHuman(0)["catalog"].AsGodotDictionary().Count == 36
                    && founders.SequenceEqual(people.Environment.Humans.Select(h => h.Traits)),
                    "A version 1 save changed profiles on restore.");
            }
            world.GenerateWithGenetics("42", new(128, 128), true);
            var fresh = world.GetHumans().Environment.Humans.Select(h => h.Traits).ToArray();
            Require(fresh.Any(t => (t & ~HumanTraits.LegacyMask) != 0)
                && fresh.Select(t => t & HumanTraits.LegacyMask).SequenceEqual(founders),
                "A new world lost its specialties or changed previous rolls.");
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    private void CheckJobProfile(WorldChunks world)
    {
        world.Generate("animals-small", new Vector2I(128, 128));
        CheckJobSprites(world);
        var people = world.GetHumans();
        Require(people.Environment.Humans.Count == 8, "New worlds must start with eight founders.");
        var person = people.Environment.Humans[0];
        person.Village = new HumanVillage(Vector2I.Zero);
        var profile = GD.Load<PackedScene>("res://ui/human_profile.tscn").Instantiate();
        AddChild(profile);
        profile.Call("display", people.InspectNearby(person.Motion.Position, 0.5f));
        var label = profile.GetNode<Label>("Contents/Header/Info/Job");
        Require(label.Visible && label.Text == "Hunter / Forager", "Inspector did not show the assigned job.");
        var rows = profile.GetNode<GridContainer>("Contents/Skills");
        Require(rows.GetChildCount() == 2 * Enum.GetValues<HumanSkill>().Length, "Inspector missed a skill.");
        person.Skills.Practice(HumanActionKind.TreatWounds, HumanAttributes.Neutral);
        person.Village = null;
        profile.Call("refresh", people);
        foreach (var skill in Enum.GetValues<HumanSkill>())
        {
            var title = rows.GetChildren().Cast<Label>().Single(l => l.Text == skill.ToString());
            Require(title.TooltipText.Length > "Out of 100. ".Length
                && rows.GetChild<Label>(title.GetIndex() + 1).Text == person.Skills[skill].ToString(),
                $"Missing hint or stale inspector value for {skill}.");
        }
        Require(!label.Visible, "Inspector kept the old village job.");
        profile.QueueFree();

        var child = new HumanAgent(people.Environment, person.Motion.Tile, 902, 0,
            parents: [person, people.Environment.Humans[1]]);
        person.Advance(person.MaximumAge);
        var family = people.InspectFamily(person.Id);
        Require(family["dead"].AsBool() && family["children"].AsGodotArray().Count == 1
            && people.InspectFamily(child.Id)["generation"].AsInt32() == 1
            && people.InspectHuman(person.Id).Count == 0,
            "Deceased parents must remain in the tree without a live profile.");
        Require(people.InspectFamily(-1).Count == 0 && people.InspectFamily(child.Id + 1).Count == 0,
            "An invalid family index returned a person.");
    }

    private void CheckJobSprites(WorldChunks world)
    {
        var renderer = GD.Load<GDScript>("res://world/entities/rendering/human_renderer.gd").New().As<Node2D>();
        AddChild(renderer);
        var people = world.GetHumans().GetRenderState();
        foreach (var clip in new[] { HumanClip.Basket, HumanClip.Treat, HumanClip.Milk })
        {
            people["count"] = 2;
            people["poses"] = new[] { false, true }.Select(female =>
                HumanEntityProfile.ArtId(HumanStage.Adult, female) | ((int)clip << 3) | (9 << 9)).ToArray();
            renderer.Call("sync", people, 32f);
            Require(renderer.GetChildCount() == 2, "Missing adult work sprites.");
            foreach (var sprite in renderer.GetChildren().Cast<AnimatedSprite2D>())
            {
                Require(sprite.Frame == 8, "Work pose did not follow the action clock.");
                CheckSheet(sprite, clip.ToString().ToLowerInvariant(), 24);
            }
        }
        renderer.QueueFree();

        var animals = world.GetAnimals();
        var batch = animals.GetGroundRenderState();
        var actions = batch["actions"].AsByteArray();
        for (int i = 0; i < animals.Ground.Members.Count; i++)
            if (animals.Ground.Members[i].Agent.Species is AnimalSpecies.Cow or AnimalSpecies.Chicken)
                actions[i] = (byte)GroundAnimalAction.Produce;
        batch["actions"] = actions;
        var ground = GD.Load<GDScript>("res://world/entities/rendering/ground_animal_renderer.gd").New().As<Node2D>();
        AddChild(ground);
        ground.Call("sync", batch, 32f);
        foreach (string species in new[] { "Chicken", "Cow" })
        {
            var sprite = ground.GetChildren().OfType<AnimatedSprite2D>()
                .First(s => s.GetMeta("species_name").AsString() == species);
            CheckSheet(sprite, "produce", species == "Cow" ? 24 : 16);
        }
        ground.QueueFree();
        GD.Print("Village job sprite checks passed.");

        static void CheckSheet(AnimatedSprite2D sprite, string name, int side)
        {
            Require(sprite.Animation == name && sprite.SpriteFrames.GetFrameCount(name) == 16, $"Missing {name} frames.");
            var sheet = (AtlasTexture)sprite.SpriteFrames.GetFrameTexture(name, 0);
            using var image = sheet.Atlas.GetImage();
            Require(image.GetSize() == Vector2I.One * (side * 4), $"Incorrect {name} sprite size.");
            for (int i = 0; i < 16; i++)
            {
                using var cell = image.GetRegion(new Rect2I(i % 4 * side, i / 4 * side, side, side));
                Require(cell.GetUsedRect().HasArea() && cell.GetPixel(0, 0).A == 0, $"Invalid {name} cell {i}.");
            }
        }
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void CheckDependentLimit()
    {
        bool open = false;
        var world = new HumanEnvironment(tile => open || tile == Vector2I.Zero, 42) { Ledger = new() };
        var village = new HumanVillage(Vector2I.Right);
        village.Homes.Add(new(Vector2I.Zero) { Tier = 3 });
        HumanAgent Parent(int seed, bool female) => new(world, Vector2I.Zero, seed,
            HumanLife.AdultAge - 3.9, female) { Village = village };
        HumanAgent[] parents = [Parent(123, true), Parent(124, false)];
        for (int i = 0; i < 50; i++) world.Advance(0.1);
        open = true;
        var trace = new PopulationDiagnostics(world);
        for (int children = 1; children <= 2; children++)
        {
            _ = new HumanAgent(world, Vector2I.Left, 200 + children, 0, parents: parents) { Village = village };
            trace.Observe(world.Families, village, world.Humans.ToArray(), world.Time);
            var check = trace.Checks[^1];
            Require(check.Proximity == 1 && check.Dependents == 2 - children
                && check.FeasiblePairs == 2 - children, "Dependent limit blocked the wrong pair.");
        }
    }

    private static void CheckFamilyDiagnostics()
    {
        var empty = new HumanEnvironment(_ => true);
        var census = new PopulationDiagnostics(empty);
        empty.RecordFamilyCheck = census.Observe;
        empty.Advance(0.1);
        _ = new HumanAgent(empty, Vector2I.Zero, 77);
        empty.Advance(3.1);
        Require(census.Checks is [{ VillageX: null, Living: 0 }, { VillageX: null, Living: 1, Members: 0 }],
            "Missing empty or unsettled family check.");

        foreach (var mode in Enum.GetValues<GeneticMode>())
        foreach (int adults in new[] { 2, 4 })
        {
            var observed = Run(adults, mode, true);
            var control = Run(adults, mode, false);
            Require(observed.Events.SequenceEqual(control.Events) && observed.Profiles.SequenceEqual(control.Profiles),
                "Exhaustive family diagnostics changed the litter or the draw sequence.");
        }

        static (PopulationLedger.Event[] Events, PopulationDiagnostics.Profile[] Profiles) Run(int count, GeneticMode mode, bool observe)
        {
            bool open = false;
            var world = new HumanEnvironment(cell => open || cell == Vector2I.Zero, 42, genetics: mode) { Ledger = new() };
            var village = new HumanVillage(Vector2I.Right);
            village.Homes.Add(new(Vector2I.Zero) { Tier = 1 });
            village.Homes.Add(new(Vector2I.Left) { Tier = 2 });
            var adults = Enumerable.Range(0, count).Select(i => new HumanAgent(world, Vector2I.Zero, 123 + i,
                HumanLife.AdultAge - 3.9, female: i % 2 == 0) { Village = village }).ToArray();
            var trace = new PopulationDiagnostics(world);
            if (observe)
                world.RecordFamilyCheck = trace.Observe;
            trace.CaptureEntries();

            // Two greetings before adulthood, then a check with no open birth tiles.
            for (int tick = 0; tick < 70; tick++)
                world.Advance(0.1);
            int pairs = count / 2 * (count / 2);
            Require(world.Humans.Count == count && double.IsNegativeInfinity(village.LastBirth)
                && village.Homes.All(h => h.Family == null) && adults.All(h => double.IsNegativeInfinity(h.LastBirth)),
                "Rejected pairs changed family reservations or cooldowns.");
            if (observe)
                Require(trace.Checks[^1].Home == pairs && trace.Checks[^1].FeasiblePairs == 0,
                    "Blocked tiles were not distinguished from missing homes.");

            open = true;
            for (int tick = 0; tick < 35 && world.Humans.Count == count; tick++)
                world.Advance(0.1);
            trace.CaptureEntries();
            Require(world.Humans.Count > count, "Missing litter.");
            var parents = world.Humans[count].Parents;
            Require((mode != GeneticMode.NonGA || parents.SequenceEqual(adults.Take(2)))
                && world.Humans.Skip(count).All(h => h.Parents.SequenceEqual(parents))
                && adults.Except(parents).All(h => double.IsNegativeInfinity(h.LastBirth)), "Wrong parents or cooldown.");
            if (observe)
            {
                trace.VerifyLitters();
                var check = trace.Checks[^1];
                Require(check.Members == count && check.Beds == 7 && check.ReadyFemales == count / 2
                    && check.ReadyMales == count / 2 && check.AdultPairs == pairs && check.Housing == pairs
                    && check.VillageCooldown == pairs && check.Needs == pairs && check.ParentCooldown == pairs
                    && check.Ancestry == pairs && check.Bond == pairs && check.Proximity == pairs
                    && check.Dependents == pairs && check.Home == pairs && check.FeasiblePairs == pairs
                    && check.LitterSize == world.Humans.Count - count, "Repeated homes inflated pair counts.");
            }
            world.Advance(3.1);
            if (observe)
                Require(trace.Checks[^1] is { Housing: > 0, VillageCooldown: 0, FeasiblePairs: 0 },
                    "Village cooldown did not block a second litter.");
            return (world.Ledger.Events.ToArray(), trace.Profiles());
        }
    }
}
