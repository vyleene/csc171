using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class DoeProfile
{
    internal static readonly EntityProfile Definition = new(Doe, "Doe", Habitat.Woodland | Habitat.Savanna,
        new("doe", "fawn", 0.62f, 0.43f, AdultPrefix: "animal_deer_doe", YoungPrefix: "animal_deer_fawn"))
    {
        MateSpecies = Stag,
        Life = new() { MaturitySeconds = 45, StarvationSeconds = 90, BreedingCooldownSeconds = 100,
            BreedingRetrySeconds = 4, BreedingMaxHunger = 0.6, BreedingMaxFatigue = 0.65 },
    };
}
