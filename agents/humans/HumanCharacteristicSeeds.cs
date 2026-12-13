using System;
using Kinfield.Terrain;

namespace Kinfield.People;

// One pair of streams per human environment. The existing human seed already
// incorporates the world seed. These labels and the draw order define the control.
internal sealed class HumanCharacteristicSeeds(int humanSeed)
{
    internal const string Version = "non-ga-v2";
    private readonly Random _placement = Stream(humanSeed, "placement");
    private readonly Random _birth = Stream(humanSeed, "birth");

    internal int NextPlacement() => _placement.Next();
    internal int NextBirth() => _birth.Next();

    private static Random Stream(int seed, string origin)
    {
        string key = FormattableString.Invariant($"{Version}:human-characteristics:{origin}:{seed}");
        return new Random(unchecked((int)TerrainMath.TextSeed(key)));
    }
}
