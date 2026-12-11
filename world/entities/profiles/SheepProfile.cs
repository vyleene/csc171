using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class SheepProfile
{
    internal static readonly EntityProfile Definition = new(Sheep, "Sheep", Habitat.Inland,
        new("sheep", "lamb", 0.58f, 0.58f * 0.68f));
}
