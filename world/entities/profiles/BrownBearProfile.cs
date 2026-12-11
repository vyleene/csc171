using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class BrownBearProfile
{
    internal static readonly EntityProfile Definition = new(BrownBear, "Brown Bear", Habitat.Woodland,
        new("bear/brown", "cub", 0.86f, 0.86f * 0.68f, ForageSheet: "feed", Hunt: new()))
    {
        Hunt = new([Doe, Stag, MeadowBunny, SnowBunny, Sheep, Pig]),
    };
}
