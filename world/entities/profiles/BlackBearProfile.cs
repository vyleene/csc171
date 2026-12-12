using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class BlackBearProfile
{
    internal static readonly EntityProfile Definition = new(BlackBear, "Black Bear", Habitat.Woodland,
        new("bear/black", "cub", 0.86f, 0.86f * 0.68f, ForageSheet: "feed", Hunt: new()))
    {
        Ecology = new(2, 400, 10),
        Life = new() { BreedingMaxHunger = 0.60, BreedingMaxFatigue = 0.60, MateRadius = 18 },
        Hunt = new([Doe, Stag, MeadowBunny, SnowBunny, Sheep, Pig]) { HumanHungerThreshold = 0.85 },
    };
}
