using Kinfield.People;
using Kinfield.Simulation;
using Profile = Godot.Collections.Dictionary;

namespace Kinfield.Entities;

// Render snapshots reserve five bits for the requested animation.
internal enum HumanClip : byte
{
    Idle, Move, Flee, Rest, Gather, Eat, Receive, GatherStone, CraftAxe, Chop, Give, Hunt, Stockpile, Carry, Build, Water, Weed, Fight,
    Basket, Treat, Milk, Spear, Sword, Bow, StonePick, CopperPick, IronPick, DiamondPick, Forge,
}

// Humans share the entity rendering pipeline but use their own needs and life history.
internal static class HumanEntityProfile
{
    internal const string Name = "Human";
    internal const int Founders = 22;
    internal const int OriginalFounderCount = 4;
    internal const int FounderSpacing = 2;
    internal const float ThreatClearance = 4;

    internal static bool Prefers(RegionType region) => region is RegionType.Forest or RegionType.BirchWoods
        or RegionType.Savanna or RegionType.Tundra;

    internal static bool IsThreat(AnimalSpecies species) =>
        species is AnimalSpecies.BlackBear or AnimalSpecies.BrownBear or AnimalSpecies.PolarBear or AnimalSpecies.Lion or AnimalSpecies.Wolf;

    internal static int ArtId(HumanStage stage, bool female) => 2 * (int)stage + (female ? 1 : 0);

    internal static string IdleSheet => SheetPath(AdultArt(female: false), "idle");

    internal static Profile BuildArt()
    {
        Profile profiles = new();
        foreach (var stage in System.Enum.GetValues<HumanStage>())
        {
            profiles[ArtId(stage, false)] = Describe(stage, female: false);
            profiles[ArtId(stage, true)] = Describe(stage, female: true);
        }
        profiles.MakeReadOnly();
        return profiles;
    }

    private static Profile Describe(HumanStage stage, bool female)
    {
        string sex = female ? "female" : "male";
        string child = female ? "girl" : "boy";
        var (path, height) = stage switch
        {
            HumanStage.Child => ($"children/{child}/human_{child}", 0.60),
            HumanStage.Elder => ($"elders/{sex}/human_elder_{sex}", 0.78),
            _ => (AdultArt(female), 0.84),
        };
        bool adult = stage == HumanStage.Adult;
        Profile clips = new();
        Add(HumanClip.Idle, "idle", "idle", 6);
        Add(HumanClip.Move, "move", adult ? "walk" : "roam", 10);
        Add(HumanClip.Flee, "flee", adult ? "run" : "flee", 16);
        Add(HumanClip.Rest, "rest", "rest", 6);
        Add(HumanClip.Gather, "gather", "gather", 10, false);
        Add(HumanClip.Eat, "eat", "eat", 8, false);
        Add(HumanClip.Receive, "receive", "receive", 12, false);
        if (adult)
        {
            Add(HumanClip.GatherStone, "gather_stone", "gather_stone", 10, false);
            Add(HumanClip.CraftAxe, "craft_axe", "craft_axe", 16, false);
            Add(HumanClip.Chop, "chop", "chop", 12, false);
            Add(HumanClip.Give, "give", "give", 12, false);
            Add(HumanClip.Hunt, "hunt", "hunt_capture", 12, false);
            Add(HumanClip.Stockpile, "stockpile", "stockpile_use", 12, false);
            Add(HumanClip.Carry, "carry", "carry_walk", 10);
            Add(HumanClip.Build, "build", "build_work", 12);
            Add(HumanClip.Water, "water", "water", 10, false);
            Add(HumanClip.Forge, "forge", "forge", 12, false);
            Add(HumanClip.Spear, "spear", "spear", 16, false);
            Add(HumanClip.Sword, "sword", "sword", 16, false);
            Add(HumanClip.Bow, "bow", "bow", 16, false);
            Add(HumanClip.StonePick, "stone_pick", "stone_pick", 12, false);
            Add(HumanClip.CopperPick, "copper_pick", "copper_pick", 12, false);
            Add(HumanClip.IronPick, "iron_pick", "iron_pick", 12, false);
            Add(HumanClip.DiamondPick, "diamond_pick", "diamond_pick", 12, false);
            Add(HumanClip.Fight, "fight", "fight", 16, false);
            Add(HumanClip.Weed, "weed", "weed", 10, false);
            Add(HumanClip.Basket, "basket", "basket", 10, false);
            Add(HumanClip.Treat, "treat", "treat", 8, false);
            Add(HumanClip.Milk, "milk", "milk", 8, false);
        }
        clips.MakeReadOnly();
        Profile result = new() { ["height_in_tiles"] = height, ["clips"] = clips };
        result.MakeReadOnly();
        return result;

        void Add(HumanClip clip, string animation, string sheet, double fps, bool loop = true) =>
            clips[(int)clip] = new Profile
            {
                ["name"] = animation, ["path"] = SheetPath(path, sheet), ["fps"] = fps, ["loop"] = loop,
            };
    }

    private static string AdultArt(bool female)
    {
        string sex = female ? "female" : "male";
        return $"adults/{sex}/human_{sex}";
    }

    private static string SheetPath(string path, string clip) => $"res://assets/humans/{path}_{clip}_4x4.svg";
}
