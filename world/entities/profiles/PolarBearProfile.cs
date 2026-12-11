using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class PolarBearProfile
{
    internal static readonly EntityProfile Definition = new(PolarBear, "Polar Bear", Habitat.Tundra,
        new("bear/polar", "cub", 0.86f, 0.86f * 0.68f, ForageSheet: "feed", Hunt: new()))
    {
        Hunt = new([MeadowBunny, SnowBunny, Penguin]),
    };
}
