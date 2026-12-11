using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class CowProfile
{
    internal static readonly EntityProfile Definition = new(Cow, "Cow", Habitat.Inland,
        new("cow", "calf", 0.78f, 0.49f, "walk"))
    {
        Life = new() { MaturitySeconds = 60, StarvationSeconds = 120, BreedingCooldownSeconds = 130,
            BreedingRetrySeconds = 4, BreedingMaxHunger = 0.6, BreedingMaxFatigue = 0.65 },
    };
}
