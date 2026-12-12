using Kinfield.Simulation;

namespace Kinfield.Entities;

internal static class SongbirdProfile
{
    internal static readonly EntityProfile Definition = new(AnimalSpecies.Songbird, "Songbird",
        Habitat.Woodland | Habitat.Savanna,
        new("bird/songbird", "fledgeling", 0.47f, 0.47f * 0.68f, YoungPrefix: "animal_songbird_fledgling"))
    {
        Flight = new(),
        EggArt = new(1),
        Rates = new()
        {
            InitialHunger = 0.10, InitialFatigue = 0, HungerPerSecond = 0.045,
            TilesPerSecond = 2.5f, TravelFatiguePerSecond = 0.04, RestRecoveryPerSecond = 0.32,
            GrazeHunger = 0.45, GrazeSeconds = 1.8, RestFatigue = 0.45, RestMinimumSeconds = 2.4,
        },
        Life = new() { MaturitySeconds = 75, BreedingCooldownSeconds = 120, BreedingMaxHunger = 0.62,
            MateRadius = 14, EggIncubationSeconds = 20 },
    };
}
