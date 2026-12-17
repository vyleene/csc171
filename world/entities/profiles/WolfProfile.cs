using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class WolfProfile
{
    internal static readonly EntityProfile Definition = new(Wolf, "Wolf", Habitat.Woodland | Habitat.Tundra,
        new("wolf", "pup", 0.64f, 0.42f, ForageSheet: "feed",
            Hunt: new(PursuitClip: "flee", StrikeClip: "pounce")))
    {
        Ecology = new(2, 420, 12, MinimumCapacity: 6),
        Rates = new() { EatsForage = false, InitialHunger = 0.25, HungerPerSecond = 0.006 },
        Life = new() { BreedingCooldownSeconds = 210, MateRadius = 18, BreedingMaxHunger = 0.6 },
        Hunt = new([Doe, Stag, MeadowBunny, SnowBunny, Sheep, Chicken])
        {
            HungerThreshold = 0.45, HumanHungerThreshold = 0.58, SearchRadius = 13, RouteLimit = 18,
            StalkSeconds = 0.8, ChaseSpeed = 2.35f, AttackSeconds = 0.85, FeedRelief = 0.85,
        },
    };
}
