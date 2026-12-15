using System;
using Kinfield.Terrain;

namespace Kinfield.People;

// Study v1 separates child decisions, sex, litter size, placement and routing.
// Founder decisions, profile streams and the pair lottery retain their reference seeds.
internal sealed class StudyStreams(int seed)
{
    internal const string Version = "study-v1";
    internal readonly Random Litter = new(seed ^ 0x53495A45);
    internal readonly Random Sex = new(seed ^ 0x53455821);
    internal readonly Random Decisions = new(seed ^ 0x42414259);
    internal readonly Random Placement = new(seed ^ 0x504C4143);
    internal static int RouteSeed(int decisionSeed) => decisionSeed ^ 0x524F5554;
}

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
