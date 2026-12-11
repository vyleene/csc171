using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class StagProfile
{
    internal static readonly EntityProfile Definition = new(Stag, "Stag", Habitat.Woodland | Habitat.Savanna,
        new("stag", "fawn", 0.76f, 0.43f, AdultPrefix: "animal_deer_stag", YoungPrefix: "animal_deer_fawn"))
    {
        MateSpecies = Doe,
        SeedsFounders = false,
        Life = new() { MaturitySeconds = 45, StarvationSeconds = 90, BreedingCooldownSeconds = 100,
            BreedingRetrySeconds = 4, BreedingMaxHunger = 0.6, BreedingMaxFatigue = 0.65 },
    };
}
