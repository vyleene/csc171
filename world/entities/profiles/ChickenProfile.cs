using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class ChickenProfile
{
    internal static readonly EntityProfile Definition = new(Chicken, "Chicken", Habitat.Inland,
        new("chicken", "chick", 0.33f, 0.33f * 0.68f))
    {
        Life = new() { EggIncubationSeconds = 20 },
        EggArt = new(2),
    };
}
