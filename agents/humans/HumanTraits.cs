using System;
using System.Collections.Generic;
using static Kinfield.People.Gene;
using T = Kinfield.People.HumanTrait;

namespace Kinfield.People;

[Flags]
internal enum HumanTrait : uint
{
    None = 0,
    Strong = 1U << 0,
    Weak = 1U << 1,
    Swift = 1U << 2,
    Sluggish = 1U << 3,
    Tireless = 1U << 4,
    Frail = 1U << 5,
    IronBody = 1U << 6,
    LongLived = 1U << 7,
    Athletic = 1U << 8,
    Hardy = 1U << 9,
    Genius = 1U << 10,
    Observant = 1U << 11,
    Oblivious = 1U << 12,
    PhotographicMemory = 1U << 13,
    Forgetful = 1U << 14,
    Adventurous = 1U << 15,
    Homebody = 1U << 16,
    Resourceful = 1U << 17,
    Methodical = 1U << 18,
    KeenSenses = 1U << 19,
    Brave = 1U << 20,
    Coward = 1U << 21,
    Kindhearted = 1U << 22,
    Selfish = 1U << 23,
    Workaholic = 1U << 24,
    Lazy = 1U << 25,
    Outgoing = 1U << 26,
    Reserved = 1U << 27,
    TeamPlayer = 1U << 28,
    LoneWolf = 1U << 29,
    NaturalLeader = 1U << 30,
    Compassionate = 1U << 31,
}

internal enum TraitCategory { Physical, Mental, Personality }

internal static class HumanTraits
{
    internal readonly record struct Requirement(Gene Gene, int Threshold, bool Minimum)
    {
        internal bool Met(HumanAttributes attributes) =>
            Minimum ? attributes[Gene] >= Threshold : attributes[Gene] <= Threshold;

        public override string ToString() => $"{Gene} {(Minimum ? ">=" : "<=")} {Threshold}";
    }

    private static Requirement Min(Gene gene, int score) => new(gene, score, true);
    private static Requirement Max(Gene gene, int score) => new(gene, score, false);

    internal sealed record Definition(T Trait, string Name, int Icon, TraitCategory Category, string Effect,
        Requirement[] Requirements, T Opposite = T.None)
    {
        internal int Index => System.Numerics.BitOperations.TrailingZeroCount((uint)Trait);
        internal string OppositeName => Opposite == T.None ? "" :
            Catalog[System.Numerics.BitOperations.TrailingZeroCount((uint)Opposite)].Name;

        internal string Rule => string.Join(" and ", Requirements);

        internal bool Matches(HumanAttributes attributes)
        {
            foreach (var requirement in Requirements)
                if (!requirement.Met(attributes)) return false;
            return true;
        }
    }

    internal static readonly IReadOnlyList<Definition> Catalog =
    [
        // Physical
        new(T.Strong, "Strong", 0, TraitCategory.Physical, "Carries 2 extra food, 2 extra wood and 1 extra stone. Gains hunger 8% faster.",
            [Min(Strength, 69)], T.Weak),
        new(T.Weak, "Weak", 1, TraitCategory.Physical, "Has a smaller build and carries 2 fewer units each of food and wood.",
            [Max(Strength, 31)], T.Strong),
        new(T.Swift, "Swift", 2, TraitCategory.Physical, "Moves 20% faster but gains 10% more fatigue per tile.",
            [Min(Agility, 69)], T.Sluggish),
        new(T.Sluggish, "Sluggish", 3, TraitCategory.Physical, "Moves 15% slower but gains 10% less fatigue per tile.",
            [Max(Agility, 31)], T.Swift),
        new(T.Tireless, "Tireless", 6, TraitCategory.Physical, "Uses 30% less energy for travel and exertion.",
            [Min(Endurance, 85)]),
        new(T.Frail, "Frail", 5, TraitCategory.Physical, "Reduces maximum health by 15 HP.",
            [Max(Vitality, 31)], T.IronBody),
        new(T.IronBody, "Iron Body", 4, TraitCategory.Physical, "Takes 25% less damage from predators.",
            [Min(Vitality, 74), Min(Endurance, 65)], T.Frail),
        new(T.LongLived, "Long-Lived", 22, TraitCategory.Physical, "Can live to 117 years instead of 90.",
            [Min(Vitality, 85)]),
        new(T.Athletic, "Athletic", 30, TraitCategory.Physical, "Uses 15% less energy when walking.",
            [Min(Strength, 58), Min(Agility, 58), Min(Endurance, 55)]),
        new(T.Hardy, "Hardy", 9, TraitCategory.Physical, "Heals 50% faster while well fed.",
            [Min(Vitality, 65), Min(Endurance, 60)]),

        // Mental
        new(T.Genius, "Genius", 18, TraitCategory.Mental, "Crafts and builds 20% faster.",
            [Min(Intelligence, 85)]),
        new(T.Observant, "Observant", 41, TraitCategory.Mental, "Searches 3 steps farther for resources.",
            [Min(Perception, 69)], T.Oblivious),
        new(T.Oblivious, "Oblivious", 42, TraitCategory.Mental, "Searches 3 fewer steps for resources.",
            [Max(Perception, 31)], T.Observant),
        new(T.PhotographicMemory, "Photographic Memory", 34, TraitCategory.Mental, "Remembers resource sites 50% longer.",
            [Min(Memory, 85)], T.Forgetful),
        new(T.Forgetful, "Forgetful", 35, TraitCategory.Mental, "Remembers resource sites 30% less time.",
            [Max(Memory, 31)], T.PhotographicMemory),
        new(T.Adventurous, "Adventurous", 16, TraitCategory.Mental, "Explores up to 20 steps during leisure, even after settling.",
            [Min(Curiosity, 69)], T.Homebody),
        new(T.Homebody, "Homebody", 17, TraitCategory.Mental, "Roams up to 5 steps during leisure and favors home.",
            [Max(Curiosity, 31)], T.Adventurous),
        new(T.Resourceful, "Resourceful", 37, TraitCategory.Mental, "Gathers food, wood and stone 15% faster.",
            [Min(Intelligence, 65), Min(Perception, 60)]),
        new(T.Methodical, "Methodical", 38, TraitCategory.Mental, "Crafts, builds, plants and treats wounds 10% faster.",
            [Min(Intelligence, 65), Min(Discipline, 60)]),
        new(T.KeenSenses, "Keen Senses", 29, TraitCategory.Mental, "Spots prey 1 tile farther away and reacts to passing predators half a tile sooner.",
            [Min(Perception, 70), Min(Memory, 55)]),

        // Personality
        new(T.Brave, "Brave", 10, TraitCategory.Personality, "Can defend at 55% health rather than 65% as an adult.",
            [Min(Courage, 69)], T.Coward),
        new(T.Coward, "Coward", 11, TraitCategory.Personality, "Avoids fighting and reacts to passing predators a tile sooner as an adult.",
            [Max(Courage, 31)], T.Brave),
        new(T.Kindhearted, "Kindhearted", 12, TraitCategory.Personality, "Gives voluntary food offers 30% higher priority.",
            [Min(Empathy, 69)], T.Selfish),
        new(T.Selfish, "Selfish", 13, TraitCategory.Personality, "Reduces voluntary food offer priority by 35% and routine stockpile deposit priority by 20%.",
            [Max(Empathy, 31)], T.Kindhearted),
        new(T.Workaholic, "Workaholic", 14, TraitCategory.Personality, "Prioritizes optional work 15% more while fed and rested.",
            [Min(Discipline, 69)], T.Lazy),
        new(T.Lazy, "Lazy", 15, TraitCategory.Personality, "Prioritizes optional work 15% less while fed and rested and leisure roaming 15% more.",
            [Max(Discipline, 31)], T.Workaholic),
        new(T.Outgoing, "Outgoing", 44, TraitCategory.Personality, "Seeks social visits every 4 seconds and gains 30% more trust on first greetings.",
            [Min(Sociability, 69)], T.Reserved),
        new(T.Reserved, "Reserved", 45, TraitCategory.Personality, "Checks for visits every 8 seconds. Gains 20% less trust on first greetings and 30% more thereafter.",
            [Max(Sociability, 31)], T.Outgoing),
        new(T.TeamPlayer, "Team Player", 32, TraitCategory.Personality, "Prefers shared work sites. Works 20% faster with someone within 3 tiles and 10% slower alone.",
            [Min(Sociability, 65), Min(Empathy, 60)], T.LoneWolf),
        new(T.LoneWolf, "Lone Wolf", 33, TraitCategory.Personality, "Prefers quiet work sites. Works 20% faster alone and 10% slower with someone within 3 tiles.",
            [Max(Sociability, 35), Min(Courage, 60)], T.TeamPlayer),
        new(T.NaturalLeader, "Natural Leader", 19, TraitCategory.Personality, "Adds 0.12 to the village leadership score.",
            [Min(Sociability, 70), Min(Intelligence, 60), Min(Courage, 55)]),
        new(T.Compassionate, "Compassionate", 40, TraitCategory.Personality, "Gives treating wounded villagers 25% higher priority.",
            [Min(Empathy, 65), Min(Discipline, 60)]),
    ];

    internal static bool Has(this T traits, T trait) => (traits & trait) != 0;

    internal static T Express(HumanAttributes attributes)
    {
        T result = T.None;
        foreach (var entry in Catalog)
            if (entry.Matches(attributes)) result |= entry.Trait;
        return result;
    }

    internal static double GreetingFactor(this T traits, bool first) =>
        traits.Has(T.Reserved) ? (first ? 0.8 : 1.3) : first && traits.Has(T.Outgoing) ? 1.3 : 1;
}
