using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class SnowBunnyProfile
{
    internal static readonly EntityProfile Definition = new(SnowBunny, "Snow Bunny", Habitat.Tundra,
        new("bunny/snow", "kit", 0.34f, 0.24f))
    {
        Ecology = new(4, 135, 34, MinimumCapacity: 14),
        Life = new() { MaturitySeconds = 30, StarvationSeconds = 100, BreedingCooldownSeconds = 105,
            BreedingRetrySeconds = 4, BreedingMaxHunger = 0.6, BreedingMaxFatigue = 0.65, MateRadius = 10 },
    };
}
