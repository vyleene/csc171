using static Kinfield.Simulation.AnimalSpecies;

namespace Kinfield.Entities;

internal static class WolfProfile
{
    internal static readonly EntityProfile Definition = new(Wolf, "Wolf", Habitat.Woodland | Habitat.Tundra,
        new("wolf", "pup", 0.64f, 0.42f, ForageSheet: "feed",
            Hunt: new(PursuitClip: "flee", StrikeClip: "pounce")))
    {
        Ecology = new(3, 420, 12, MinimumCapacity: 6),
        // Seasonal berries are a last resort, not a replacement for a full kill.
        Rates = new() { EatsForage = true, InitialHunger = 0.25, HungerPerSecond = 0.0038,
            GrazeHunger = 0.78, GrazeRelief = 0.32, GrazeSeconds = 2.5 },
        Life = new() { BreedingCooldownSeconds = 135, MateRadius = 22, BreedingMaxHunger = 0.68 },
        Hunt = new([Doe, Stag, MeadowBunny, SnowBunny, Sheep, Chicken, Pig])
        {
            HungerThreshold = 0.45, HumanHungerThreshold = 0.58, SearchRadius = 13, RouteLimit = 18,
            StalkSeconds = 0.8, ChaseSpeed = 2.45f, AttackSeconds = 0.65, FeedRelief = 0.85,
        },
    };
}
