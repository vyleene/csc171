using System;
using Kinfield.Terrain;

namespace Kinfield.People;

internal sealed class HumanCharacteristicSeeds(int humanSeed)
{
    internal const string Version = "kinfield-v1";
    private readonly Random _placement = Stream(humanSeed, "placement");
    private readonly Random _birth = Stream(humanSeed, "birth");

    internal int NextPlacement() => _placement.Next();
    internal int NextBirth() => _birth.Next();

    private static Random Stream(int seed, string origin)
    {
        string key = FormattableString.Invariant($"{Version}:human-characteristics:{origin}:{seed}");
        return new SimulationRandom(unchecked((int)TerrainMath.TextSeed(key)));
    }
}
