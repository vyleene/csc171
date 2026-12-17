using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class LionProfile
{
    internal static readonly EntityProfile Definition = new(Lion, "Lion", Habitat.Savanna,
        new("lion", "cub", 0.75f, 0.75f * 0.68f, YoungPrefix: "animal_lion_savannah_cub", ForageSheet: "feed",
            Hunt: new(StalkClip: "stalk", PursuitClip: "chase", FeedFramesPerSecond: 8)))
    {
        Ecology = new(2, 650, 10, MinimumCapacity: 8),
        Rates = new() { EatsForage = false, InitialHunger = 0, HungerPerSecond = 0.0032 },
        Hunt = new([Gazelle, Doe, Stag, Camel, Cow, Pig, Sheep, MeadowBunny])
        {
            HungerThreshold = 0.50, HumanHungerThreshold = 0.66, SearchRadius = 18, RouteLimit = 21,
            StalkSeconds = 2, ChaseSpeed = 1.9f, FeedRelief = 0.92,
        },
        Life = new() { BreedingCooldownSeconds = 165, BreedingMaxHunger = 0.68, MateRadius = 24 },
    };
}
