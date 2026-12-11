using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class LionProfile
{
    internal static readonly EntityProfile Definition = new(Lion, "Lion", Habitat.Savanna,
        new("lion", "cub", 0.75f, 0.75f * 0.68f, YoungPrefix: "animal_lion_savannah_cub", ForageSheet: "feed",
            Hunt: new(StalkClip: "stalk", PursuitClip: "chase", FeedFramesPerSecond: 8)))
    {
        Rates = new() { EatsForage = false, InitialHunger = 0 },
        Hunt = new([Gazelle, Doe, Stag, Camel, Cow]) { HungerThreshold = 0.55, SearchRadius = 10, StalkSeconds = 2, ChaseSpeed = 1.9f },
    };
}
