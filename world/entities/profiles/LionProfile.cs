using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class LionProfile
{
    internal static readonly EntityProfile Definition = new(Lion, "Lion", Habitat.Savanna,
        new("lion", "cub", 0.75f, 0.75f * 0.68f, YoungPrefix: "animal_lion_savannah_cub", ForageSheet: "feed",
            Hunt: new(StalkClip: "stalk", PursuitClip: "chase", FeedFramesPerSecond: 8)))
    {
        Ecology = new(1, 650, 5, MinimumCapacity: 4),
        Rates = new() { EatsForage = false, InitialHunger = 0, HungerPerSecond = 0.0045 },
        Hunt = new([Gazelle, Doe, Stag, Camel, Cow])
        {
            HungerThreshold = 0.50, HumanHungerThreshold = 0.85, SearchRadius = 18, RouteLimit = 21,
            StalkSeconds = 2, ChaseSpeed = 1.9f, FeedRelief = 0.92,
        },
        Life = new() { BreedingCooldownSeconds = 240, BreedingMaxHunger = 0.60, MateRadius = 20 },
    };
}
