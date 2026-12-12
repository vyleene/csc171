using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class MeadowBunnyProfile
{
    internal static readonly EntityProfile Definition = new(MeadowBunny, "Meadow Bunny", Habitat.Woodland,
        new("bunny/meadow", "kit", 0.34f, 0.24f))
    {
        Life = new() { MaturitySeconds = 30, StarvationSeconds = 100, BreedingCooldownSeconds = 105,
            BreedingRetrySeconds = 4, BreedingMaxHunger = 0.6, BreedingMaxFatigue = 0.65, MateRadius = 10 },
    };
}
