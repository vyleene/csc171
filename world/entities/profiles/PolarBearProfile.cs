using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class PolarBearProfile
{
    internal static readonly EntityProfile Definition = new(PolarBear, "Polar Bear", Habitat.Tundra,
        new("bear/polar", "cub", 0.86f, 0.86f * 0.68f, ForageSheet: "feed", Hunt: new()))
    {
        Ecology = new(2, 420, 10),
        Life = new() { BreedingMaxHunger = 0.60, BreedingMaxFatigue = 0.60, MateRadius = 18 },
        Hunt = new([MeadowBunny, SnowBunny, Penguin]) { HumanHungerThreshold = 0.85 },
    };
}
