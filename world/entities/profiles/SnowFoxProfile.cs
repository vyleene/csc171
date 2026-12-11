using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class SnowFoxProfile
{
    internal static readonly EntityProfile Definition = new(SnowFox, "Snow Fox", Habitat.Tundra,
        new("fox/snow", "kit", 0.45f, 0.45f * 0.68f, ForageSheet: "feed",
            Hunt: new(PursuitClip: "flee", StrikeClip: "pounce")))
    {
        Rates = new() { EatsForage = false, InitialHunger = 0 },
        Hunt = new([MeadowBunny, SnowBunny, Penguin]) { HungerThreshold = 0.68, SearchRadius = 7, StalkSeconds = 2, ChaseSpeed = 1.9f },
    };
}
