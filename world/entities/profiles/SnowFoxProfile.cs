using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class SnowFoxProfile
{
    internal static readonly EntityProfile Definition = new(SnowFox, "Snow Fox", Habitat.Tundra,
        new("fox/snow", "kit", 0.45f, 0.45f * 0.68f, ForageSheet: "feed",
            Hunt: new(PursuitClip: "flee", StrikeClip: "pounce")))
    {
        Ecology = new(3, 270, 14, MinimumCapacity: 10),
        Rates = new() { InitialHunger = 0, HungerPerSecond = 0.008, GrazeHunger = 0.68 },
        Life = new() { BreedingMaxHunger = 0.60, BreedingMaxFatigue = 0.60, MateRadius = 18 },
        Hunt = new([MeadowBunny, SnowBunny, Penguin]) { HungerThreshold = 0.68, SearchRadius = 7, StalkSeconds = 2, ChaseSpeed = 1.9f },
    };
}
