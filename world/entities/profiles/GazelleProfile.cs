using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class GazelleProfile
{
    internal static readonly EntityProfile Definition = new(Gazelle, "Gazelle", Habitat.Savanna,
        new("gazelle", "calf", 0.58f, 0.58f * 0.68f))
    {
        Ecology = new(4, 100, 28, MinimumCapacity: 14),
        Life = new() { MaturitySeconds = 65, BreedingCooldownSeconds = 125, BreedingMaxHunger = 0.60 },
    };
}
