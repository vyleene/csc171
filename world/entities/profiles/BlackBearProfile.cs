using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class BlackBearProfile
{
    internal static readonly EntityProfile Definition = new(BlackBear, "Black Bear", Habitat.Woodland,
        new("bear/black", "cub", 0.86f, 0.86f * 0.68f, ForageSheet: "feed", Hunt: new()))
    {
        Ecology = new(2, 400, 10),
        Rates = new() { HungerPerSecond = 0.007, GrazeHunger = 0.40 },
        Life = new() { BreedingMaxHunger = 0.60, BreedingMaxFatigue = 0.60, MateRadius = 22, BreedingCooldownSeconds = 150 },
        Hunt = new([Doe, Stag, MeadowBunny, SnowBunny, Sheep, Pig]) { HumanHungerThreshold = 0.85 },
    };
}
