using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class RedFoxProfile
{
    internal static readonly EntityProfile Definition = new(RedFox, "Red Fox", Habitat.Woodland,
        new("fox/red", "kit", 0.45f, 0.45f * 0.68f, ForageSheet: "feed",
            Hunt: new(PursuitClip: "flee", StrikeClip: "pounce")))
    {
        Rates = new() { EatsForage = false, InitialHunger = 0 },
        Hunt = new([MeadowBunny, SnowBunny, Chicken]) { HungerThreshold = 0.68, SearchRadius = 7, StalkSeconds = 2, ChaseSpeed = 1.9f },
    };
}
