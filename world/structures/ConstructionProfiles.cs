using System.Collections.Generic;
using Godot;

namespace Kinfield.Structures;

internal readonly record struct ConstructionProfile(int Wood, int Stone, int RequiredFood = 0, int RequiredHouses = 0)
{
    internal Vector2I Materials => new(Wood, Stone);
}

internal static class ConstructionProfiles
{
    internal static readonly ConstructionProfile Tier1Blacksmith = new(Wood: 4, Stone: 12);
    internal const int BlacksmithOre = 2;

    // Each entry is the total cost to build or upgrade to that tier, not the cost per stage.
    internal static IReadOnlyList<ConstructionProfile> Houses { get; } =
    [
        new(Wood: 4, Stone: 2),
        new(Wood: 8, Stone: 4),
        new(Wood: 16, Stone: 8),
        new(Wood: 12, Stone: 6), // Loft, three additional beds in the existing footprint.
    ];

    // RequiredFood is a stockpile threshold. RequiredHouses counts finished houses
    // at the previous hall tier or higher. Neither is spent by construction.
    internal static IReadOnlyList<ConstructionProfile> TownHalls { get; } =
    [
        new(Wood: 8, Stone: 4, RequiredFood: 16),
        new(Wood: 16, Stone: 8, RequiredFood: 32, RequiredHouses: 4),
        new(Wood: 32, Stone: 16, RequiredFood: 64, RequiredHouses: 8),
    ];
}
