using System.Collections.Generic;
using System.Linq;
using Kinfield.Simulation;

namespace Kinfield.Entities;

internal static class EntityProfiles
{
    // Keep this order stable: each profile draws founder positions from the world seed.
    internal static IReadOnlyList<EntityProfile> WorldProfiles { get; } =
    [
        ChickenProfile.Definition,
        CowProfile.Definition,
        SheepProfile.Definition,
        PigProfile.Definition,
        DoeProfile.Definition,
        StagProfile.Definition,
        BlackBearProfile.Definition,
        BrownBearProfile.Definition,
        PolarBearProfile.Definition,
        GazelleProfile.Definition,
        LionProfile.Definition,
        MeadowBunnyProfile.Definition,
        RedFoxProfile.Definition,
        SnowBunnyProfile.Definition,
        SnowFoxProfile.Definition,
        RobinProfile.Definition,
        SongbirdProfile.Definition,
        WolfProfile.Definition,
    ];

    // These species can be supplied by simulation callers but are not spawned or rendered yet.
    private static readonly Dictionary<AnimalSpecies, EntityProfile> BySpecies = WorldProfiles.Concat(
    [
        new(AnimalSpecies.Penguin, "Penguin", Habitat.None),
        new(AnimalSpecies.Camel, "Camel", Habitat.None),
    ]).ToDictionary(profile => profile.Species);

    internal static EntityProfile Get(AnimalSpecies species) => BySpecies[species];

    internal static bool TryGet(AnimalSpecies species, out EntityProfile profile) =>
        BySpecies.TryGetValue(species, out profile);
}
