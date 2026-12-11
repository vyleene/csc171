using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class PigProfile
{
    internal static readonly EntityProfile Definition = new(Pig, "Pig", Habitat.Inland,
        new("pig", "piglet", 0.50f, 0.50f * 0.68f));
}
