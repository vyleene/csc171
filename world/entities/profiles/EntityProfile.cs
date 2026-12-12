#nullable enable

using System;
using System.Collections.Generic;
using Kinfield.Simulation;

namespace Kinfield.Entities;

[Flags]
internal enum Habitat
{
    None = 0,
    Forest = 1 << (int)RegionType.Forest,
    BirchWoods = 1 << (int)RegionType.BirchWoods,
    Savanna = 1 << (int)RegionType.Savanna,
    Tundra = 1 << (int)RegionType.Tundra,
    Beach = 1 << (int)RegionType.Beach,
    Woodland = Forest | BirchWoods,
    Inland = Woodland | Savanna | Tundra,
}

internal sealed record EntityProfile(AnimalSpecies Species, string Name, Habitat Habitats, EntityArt? Art = null)
{
    internal EntityRates Rates { get; init; } = new();
    internal EntityLife Life { get; init; } = new();
    internal EntityHunt? Hunt { get; init; }
    internal EntityFlight? Flight { get; init; }
    internal EntityEggArt? EggArt { get; init; }
    internal GroundEcology Ecology { get; init; } = new();
    internal AnimalSpecies? MateSpecies { get; init; }
    internal bool SeedsFounders { get; init; } = true;

    internal bool Prefers(RegionType region) => (Habitats & (Habitat)(1 << (int)region)) != 0;
}

// Ground breeding capacity is shared by alternate-sex profiles, such as Doe and Stag.
internal sealed record GroundEcology(int FounderPairs = 4, int HabitatTilesPerAnimal = 160,
    int MaxPopulation = 36, int MinimumCapacity = 8);

internal sealed record EntityEggArt(int Frame, float HeightInTiles = 0.14f);

internal sealed record EntityFlight
{
    internal double InitialPauseMin { get; init; } = 0.2;
    internal double InitialPauseMax { get; init; } = 1.5;
    internal double IdlePauseMin { get; init; } = 2;
    internal double IdlePauseMax { get; init; } = 4;
    internal float MinimumLeg { get; init; } = 1;
    internal float PreferredLeg { get; init; } = 3;
    internal float MaximumLeg { get; init; } = 8;
    internal double EnduranceSeconds { get; init; } = 10;
    internal double TransitionSeconds { get; init; } = 0.45;
    internal double ClimbSeconds { get; init; } = 0.8;
    internal float HeightInTiles { get; init; } = 1.1f;
    internal float PerchHeightInTiles { get; init; } = 0.55f;
    internal double IdleLeadSeconds { get; init; } = 0.5;
    internal double IdleTailSeconds { get; init; } = 0.4;
    internal double FlightUtility { get; init; } = 0.68;
    internal double IdleUtility { get; init; } = 0.01;
    internal int HabitatCapacity { get; init; } = 6;
}

internal sealed record EntityArt(string Folder, string YoungFolder, float AdultHeight, float YoungHeight,
    string MoveSheet = "roam", string? AdultPrefix = null, string? YoungPrefix = null, string ForageSheet = "graze",
    EntityHuntArt? Hunt = null)
{
    internal string AdultSheetPrefix =>
        string.IsNullOrEmpty(AdultPrefix) ? "animal_" + Folder.Replace('/', '_') : AdultPrefix;
}

internal sealed record EntityHuntArt(string StalkClip = "move", string PursuitClip = "charge",
    string StrikeClip = "attack", double FeedFramesPerSecond = 6);

internal sealed record EntityRates
{
    internal bool EatsForage { get; init; } = true;
    internal double InitialHunger { get; init; } = 0.12;
    internal double InitialFatigue { get; init; } = 0.04;
    internal double HungerPerSecond { get; init; } = 0.014;
    internal double IdleFatiguePerSecond { get; init; } = 0.003;
    internal double TravelFatiguePerSecond { get; init; } = 0.025;
    internal double FleeFatiguePerSecond { get; init; } = 0.055;
    internal double RestRecoveryPerSecond { get; init; } = 0.22;
    internal float TilesPerSecond { get; init; } = 0.7f;
    internal float FleeSpeedMultiplier { get; init; } = 1.6f;
    internal double DecisionSeconds { get; init; } = 0.85;
    internal double GrazeHunger { get; init; } = 0.48;
    internal double GrazeSeconds { get; init; } = 1.4;
    internal double GrazeRelief { get; init; } = 0.55;
    internal double RestFatigue { get; init; } = 0.52;
    internal double RestMinimumSeconds { get; init; } = 4.5;
    internal double RestEndFatigue { get; init; } = 0.08;
}

internal sealed record EntityLife
{
    internal double MaturitySeconds { get; init; } = 90;
    internal double LifespanSeconds { get; init; } = 1200;
    internal double StarvationHunger { get; init; } = 0.95;
    internal double StarvationSeconds { get; init; } = 180;
    internal double BreedingCooldownSeconds { get; init; } = 180;
    internal double BreedingRetrySeconds { get; init; } = 6;
    internal double BreedingMaxHunger { get; init; } = 0.5;
    internal double BreedingMaxFatigue { get; init; } = 0.5;
    internal double MateRadius { get; init; } = 12;
    internal double? EggIncubationSeconds { get; init; }
}

internal sealed record EntityHunt(IReadOnlyList<AnimalSpecies> Prey)
{
    internal double HungerThreshold { get; init; } = 0.7;
    internal double? HumanHungerThreshold { get; init; }
    internal float SearchRadius { get; init; } = 6;
    internal double StalkSeconds { get; init; }
    internal float StalkSpeed { get; init; } = 0.75f;
    internal float ChaseSpeed { get; init; } = 1.85f;
    internal float ChaseTriggerRadius { get; init; } = 3;
    internal float AttackReach { get; init; } = 1.5f;
    internal float LostPreyRadius { get; init; } = 13;
    internal double AttackSeconds { get; init; } = 1;
    internal double FeedSeconds { get; init; } = 2;
    internal double FeedRelief { get; init; } = 0.8;
    internal double RetrySeconds { get; init; } = 4;
    internal double TimeoutSeconds { get; init; } = 18;
    internal int RouteLimit { get; init; } = 14;
}
