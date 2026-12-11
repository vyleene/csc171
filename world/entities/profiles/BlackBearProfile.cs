using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class BlackBearProfile
{
    internal static readonly EntityProfile Definition = new(BlackBear, "Black Bear", Habitat.Woodland,
        new("bear/black", "cub", 0.86f, 0.86f * 0.68f, ForageSheet: "feed", Hunt: new()))
    {
        Hunt = new([Doe, Stag, MeadowBunny, SnowBunny, Sheep, Pig]),
    };
}
