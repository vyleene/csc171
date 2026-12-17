using System;
using System.Collections.Generic;
using static Kinfield.People.Gene;
using T = Kinfield.People.HumanTrait;

namespace Kinfield.People;

[Flags]
internal enum HumanTrait : ulong
{
    None = 0,
    Brawny = 1UL << 0,
    Delicate = 1UL << 1,
    Nimble = 1UL << 2,
    Clumsy = 1UL << 3,
    Energetic = 1UL << 4,
    Lethargic = 1UL << 5,
    Robust = 1UL << 6,
    Fragile = 1UL << 7,
    FastHealer = 1UL << 8,
    SlowHealer = 1UL << 9,
    LightEater = 1UL << 10,
    Gluttonous = 1UL << 11,
    ColdAdapted = 1UL << 12,
    HeatAdapted = 1UL << 13,
    LongLived = 1UL << 14,
    ShortLived = 1UL << 15,
    Ingenious = 1UL << 16,
    SimpleMinded = 1UL << 17,
    Observant = 1UL << 18,
    Oblivious = 1UL << 19,
    Retentive = 1UL << 20,
    Forgetful = 1UL << 21,
    Inquisitive = 1UL << 22,
    Uncurious = 1UL << 23,
    Strategic = 1UL << 24,
    Impulsive = 1UL << 25,
    Focused = 1UL << 26,
    Distractible = 1UL << 27,
    Adaptable = 1UL << 28,
    Rigid = 1UL << 29,
    Creative = 1UL << 30,
    Conventional = 1UL << 31,
    Fearless = 1UL << 32,
    Fearful = 1UL << 33,
    Diligent = 1UL << 34,
    Lazy = 1UL << 35,
    Patient = 1UL << 36,
    Impatient = 1UL << 37,
    Ambitious = 1UL << 38,
    Content = 1UL << 39,
    Optimistic = 1UL << 40,
    Pessimistic = 1UL << 41,
    Calm = 1UL << 42,
    Anxious = 1UL << 43,
    Persistent = 1UL << 44,
    EasilyDiscouraged = 1UL << 45,
    Adventurous = 1UL << 46,
    Homebody = 1UL << 47,
    Extroverted = 1UL << 48,
    Introverted = 1UL << 49,
    Generous = 1UL << 50,
    Greedy = 1UL << 51,
    Compassionate = 1UL << 52,
    Indifferent = 1UL << 53,
    Cooperative = 1UL << 54,
    Independent = 1UL << 55,
    Charismatic = 1UL << 56,
    Awkward = 1UL << 57,
    Loyal = 1UL << 58,
    Fickle = 1UL << 59,
    Protective = 1UL << 60,
    SelfPreserving = 1UL << 61,
    Nurturing = 1UL << 62,
    Neglectful = 1UL << 63,
}

internal enum TraitCategory { Physical, Mental, Personality, Social }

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
        internal int Index => System.Numerics.BitOperations.TrailingZeroCount((ulong)Trait);
        internal string OppositeName => Opposite == T.None ? "" :
            Catalog[System.Numerics.BitOperations.TrailingZeroCount((ulong)Opposite)].Name;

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
        new(T.Brawny, "Brawny", 0, TraitCategory.Physical, "Carries 2 extra food, 2 extra wood and 1 extra stone. Heavy work is 10% faster; hunger rises 8% faster.",
            [Min(Strength, 65), Min(Endurance, 55)], T.Delicate),
        new(T.Delicate, "Delicate", 1, TraitCategory.Physical, "Carries 2 fewer units each of food and wood. Heavy work is 10% slower; hunger rises 8% slower.",
            [Max(Strength, 35), Max(Endurance, 45)], T.Brawny),
        new(T.Nimble, "Nimble", 2, TraitCategory.Physical, "Moves 12% faster and does fine work 10% faster.",
            [Min(Agility, 64), Min(Perception, 56)], T.Clumsy),
        new(T.Clumsy, "Clumsy", 3, TraitCategory.Physical, "Moves 12% slower and does fine work 10% slower.",
            [Max(Agility, 36), Max(Perception, 44)], T.Nimble),
        new(T.Energetic, "Energetic", 4, TraitCategory.Physical, "Gains 15% less fatigue from activity but gets hungry 6% faster.",
            [Min(Endurance, 65), Min(Agility, 55)], T.Lethargic),
        new(T.Lethargic, "Lethargic", 5, TraitCategory.Physical, "Gains 15% more fatigue from activity but gets hungry 15% slower while resting.",
            [Max(Endurance, 35), Max(Agility, 45)], T.Energetic),
        new(T.Robust, "Robust", 6, TraitCategory.Physical, "Gains 12 maximum HP and takes 10% less predator damage.",
            [Min(Vitality, 65), Min(Strength, 55)], T.Fragile),
        new(T.Fragile, "Fragile", 7, TraitCategory.Physical, "Loses 12 maximum HP and takes 10% more predator damage.",
            [Max(Vitality, 35), Max(Strength, 45)], T.Robust),
        new(T.FastHealer, "Fast Healer", 8, TraitCategory.Physical, "Heals 35% faster while well fed.",
            [Min(Vitality, 63), Min(Discipline, 57)], T.SlowHealer),
        new(T.SlowHealer, "Slow Healer", 9, TraitCategory.Physical, "Heals 35% slower while well fed.",
            [Max(Vitality, 37), Max(Discipline, 43)], T.FastHealer),
        new(T.LightEater, "Light Eater", 10, TraitCategory.Physical, "Gets 20% more relief per meal and waits longer before eating.",
            [Max(Strength, 43), Min(Discipline, 64)], T.Gluttonous),
        new(T.Gluttonous, "Gluttonous", 11, TraitCategory.Physical, "Gets 20% less relief per meal and eats sooner.",
            [Min(Strength, 57), Max(Discipline, 36)], T.LightEater),
        new(T.ColdAdapted, "Cold Adapted", 12, TraitCategory.Physical, "Cold stress builds 35% slower. Uses 15% less food outdoors in tundra but 15% more in savanna.",
            [Min(Endurance, 62), Max(Vitality, 41)], T.HeatAdapted),
        new(T.HeatAdapted, "Heat Adapted", 13, TraitCategory.Physical, "Heat stress builds 20% slower. Uses 15% less food outdoors in savanna but 15% more in tundra.",
            [Max(Endurance, 38), Min(Vitality, 59)], T.ColdAdapted),
        new(T.LongLived, "Long-Lived", 14, TraitCategory.Physical, "Adds 5 years to the lifespan set by Vitality and Endurance. Elderhood starts later.",
            [Min(Vitality, 69), Min(Endurance, 53)], T.ShortLived),
        new(T.ShortLived, "Short-Lived", 15, TraitCategory.Physical, "Subtracts 5 years from the lifespan set by Vitality and Endurance. Elderhood starts earlier.",
            [Max(Vitality, 31), Max(Endurance, 47)], T.LongLived),
        // Mental
        new(T.Ingenious, "Ingenious", 16, TraitCategory.Mental, "Crafts and builds 18% faster.",
            [Min(Intelligence, 66), Min(Curiosity, 54)], T.SimpleMinded),
        new(T.SimpleMinded, "Simple-Minded", 17, TraitCategory.Mental, "Prefers gathering over crafting and building.",
            [Max(Intelligence, 34), Max(Curiosity, 46)], T.Ingenious),
        new(T.Observant, "Observant", 18, TraitCategory.Mental, "Searches 3 steps farther for resources and spots prey 1 tile farther away.",
            [Min(Perception, 64), Min(Intelligence, 55)], T.Oblivious),
        new(T.Oblivious, "Oblivious", 19, TraitCategory.Mental, "Searches 3 fewer steps for resources and spots prey 1 tile later.",
            [Max(Perception, 36), Max(Intelligence, 45)], T.Observant),
        new(T.Retentive, "Retentive", 20, TraitCategory.Mental, "Remembers sites, hazards and blocked routes 40% longer.",
            [Min(Memory, 65), Min(Perception, 55)], T.Forgetful),
        new(T.Forgetful, "Forgetful", 21, TraitCategory.Mental, "Remembers sites, hazards and blocked routes 30% less time.",
            [Max(Memory, 35), Max(Perception, 45)], T.Retentive),
        new(T.Inquisitive, "Inquisitive", 22, TraitCategory.Mental, "Strongly favors unexplored areas when roaming.",
            [Min(Curiosity, 64), Min(Perception, 55)], T.Uncurious),
        new(T.Uncurious, "Uncurious", 23, TraitCategory.Mental, "Favors familiar areas when roaming.",
            [Max(Curiosity, 36), Max(Perception, 45)], T.Inquisitive),
        new(T.Strategic, "Strategic", 24, TraitCategory.Mental, "Prioritizes planting, tending crops and stocking pantries for later.",
            [Min(Intelligence, 62), Min(Memory, 58)], T.Impulsive),
        new(T.Impulsive, "Impulsive", 25, TraitCategory.Mental, "Prefers immediately available resources over future harvests.",
            [Max(Intelligence, 38), Min(Curiosity, 59)], T.Strategic),
        new(T.Focused, "Focused", 26, TraitCategory.Mental, "Favors continuing the last productive activity.",
            [Min(Discipline, 64), Min(Memory, 55)], T.Distractible),
        new(T.Distractible, "Distractible", 27, TraitCategory.Mental, "Favors switching activities instead of repeating work.",
            [Max(Discipline, 36), Min(Curiosity, 58)], T.Focused),
        new(T.Adaptable, "Adaptable", 28, TraitCategory.Mental, "Switches tasks more readily after an interruption.",
            [Min(Perception, 61), Max(Memory, 41)], T.Rigid),
        new(T.Rigid, "Rigid", 29, TraitCategory.Mental, "Favors returning to interrupted tasks.",
            [Max(Perception, 39), Min(Memory, 59)], T.Adaptable),
        new(T.Creative, "Creative", 30, TraitCategory.Mental, "Tries different work after a failure.",
            [Min(Curiosity, 61), Min(Agility, 56)], T.Conventional),
        new(T.Conventional, "Conventional", 31, TraitCategory.Mental, "Prefers the last successful type of work after a failure.",
            [Max(Curiosity, 39), Max(Agility, 44)], T.Creative),
        // Personality
        new(T.Fearless, "Fearless", 32, TraitCategory.Personality, "Tolerates closer wildlife and defends at lower health.",
            [Min(Courage, 66), Max(Perception, 43)], T.Fearful),
        new(T.Fearful, "Fearful", 33, TraitCategory.Personality, "Avoids confrontation and gives wildlife a wider berth.",
            [Max(Courage, 34), Min(Perception, 57)], T.Fearless),
        new(T.Diligent, "Diligent", 34, TraitCategory.Personality, "Gives optional work 15% higher priority.",
            [Min(Discipline, 64), Min(Endurance, 55)], T.Lazy),
        new(T.Lazy, "Lazy", 35, TraitCategory.Personality, "Gives optional work 15% less priority and favors leisure.",
            [Max(Discipline, 36), Max(Endurance, 45)], T.Diligent),
        new(T.Patient, "Patient", 36, TraitCategory.Personality, "Accepts longer journeys to work sites.",
            [Min(Discipline, 62), Max(Agility, 41)], T.Impatient),
        new(T.Impatient, "Impatient", 37, TraitCategory.Personality, "Prefers nearby work over long trips.",
            [Max(Discipline, 38), Min(Agility, 59)], T.Patient),
        new(T.Ambitious, "Ambitious", 38, TraitCategory.Personality, "Seeks complex work and gains a leadership advantage.",
            [Min(Courage, 64), Min(Discipline, 56)], T.Content),
        new(T.Content, "Content", 39, TraitCategory.Personality, "Prefers routine work and is less likely to lead.",
            [Max(Courage, 36), Max(Discipline, 44)], T.Ambitious),
        new(T.Optimistic, "Optimistic", 40, TraitCategory.Personality, "Remains willing to take on work after setbacks.",
            [Min(Courage, 63), Min(Vitality, 57)], T.Pessimistic),
        new(T.Pessimistic, "Pessimistic", 41, TraitCategory.Personality, "Becomes reluctant to work after setbacks.",
            [Max(Courage, 37), Max(Vitality, 43)], T.Optimistic),
        new(T.Calm, "Calm", 42, TraitCategory.Personality, "Stays on task under moderate hunger or fatigue and reacts later to passing threats.",
            [Min(Courage, 63), Min(Memory, 57)], T.Anxious),
        new(T.Anxious, "Anxious", 43, TraitCategory.Personality, "Rests earlier and reacts sooner to passing threats.",
            [Max(Courage, 37), Min(Memory, 59)], T.Calm),
        new(T.Persistent, "Persistent", 44, TraitCategory.Personality, "Retries failed activities and remembers interrupted gathering goals longer.",
            [Min(Discipline, 63), Max(Courage, 42)], T.EasilyDiscouraged),
        new(T.EasilyDiscouraged, "Easily Discouraged", 45, TraitCategory.Personality, "Avoids retrying failed activities and drops interrupted gathering goals sooner.",
            [Max(Discipline, 37), Min(Courage, 58)], T.Persistent),
        new(T.Adventurous, "Adventurous", 46, TraitCategory.Personality, "Explores up to 20 steps even after settling.",
            [Min(Curiosity, 65), Min(Courage, 55)], T.Homebody),
        new(T.Homebody, "Homebody", 47, TraitCategory.Personality, "Roams at most 5 steps during leisure and favors home.",
            [Max(Curiosity, 35), Max(Courage, 45)], T.Adventurous),
        // Social
        new(T.Extroverted, "Extroverted", 48, TraitCategory.Social, "Looks for social visits every 4 seconds.",
            [Min(Sociability, 65), Min(Curiosity, 55)], T.Introverted),
        new(T.Introverted, "Introverted", 49, TraitCategory.Social, "Looks for social visits every 9 seconds.",
            [Max(Sociability, 35), Max(Curiosity, 45)], T.Extroverted),
        new(T.Generous, "Generous", 50, TraitCategory.Social, "Favors sharing food and depositing supplies.",
            [Min(Empathy, 64), Min(Sociability, 55)], T.Greedy),
        new(T.Greedy, "Greedy", 51, TraitCategory.Social, "Favors keeping supplies over voluntary sharing and deposits.",
            [Max(Empathy, 36), Max(Sociability, 45)], T.Generous),
        new(T.Compassionate, "Compassionate", 52, TraitCategory.Social, "Gives treating wounds and helping hungry neighbors higher priority.",
            [Min(Empathy, 64), Min(Perception, 55)], T.Indifferent),
        new(T.Indifferent, "Indifferent", 53, TraitCategory.Social, "Gives treating wounds and helping hungry neighbors lower priority.",
            [Max(Empathy, 36), Max(Perception, 45)], T.Compassionate),
        new(T.Cooperative, "Cooperative", 54, TraitCategory.Social, "Prefers work sites with others nearby.",
            [Min(Sociability, 63), Min(Discipline, 57)], T.Independent),
        new(T.Independent, "Independent", 55, TraitCategory.Social, "Prefers working away from others.",
            [Max(Sociability, 37), Min(Intelligence, 59)], T.Cooperative),
        new(T.Charismatic, "Charismatic", 56, TraitCategory.Social, "Gains 25% more trust on first greetings and has a leadership advantage.",
            [Min(Sociability, 66), Min(Courage, 54)], T.Awkward),
        new(T.Awkward, "Awkward", 57, TraitCategory.Social, "Gains 25% less trust on first greetings and is less likely to lead.",
            [Max(Sociability, 34), Max(Courage, 46)], T.Charismatic),
        new(T.Loyal, "Loyal", 58, TraitCategory.Social, "Builds trust faster with familiar people and favors helping friends.",
            [Min(Empathy, 63), Min(Memory, 57)], T.Fickle),
        new(T.Fickle, "Fickle", 59, TraitCategory.Social, "Builds trust more slowly with familiar people and favors new contacts.",
            [Max(Empathy, 37), Max(Memory, 43)], T.Loyal),
        new(T.Protective, "Protective", 60, TraitCategory.Social, "More willing to defend when children or vulnerable villagers are nearby.",
            [Min(Courage, 63), Min(Empathy, 57)], T.SelfPreserving),
        new(T.SelfPreserving, "Self-Preserving", 61, TraitCategory.Social, "Retreats rather than defending when health is below 85%.",
            [Max(Courage, 37), Max(Empathy, 43)], T.Protective),
        new(T.Nurturing, "Nurturing", 62, TraitCategory.Social, "Offers food to dependents earlier and prioritizes their care.",
            [Min(Empathy, 64), Min(Discipline, 56)], T.Neglectful),
        new(T.Neglectful, "Neglectful", 63, TraitCategory.Social, "Waits longer before offering extra food to dependents. Emergency care still takes priority.",
            [Max(Empathy, 36), Max(Discipline, 44)], T.Nurturing),
    ];

    internal static bool Has(this T traits, T trait) => (traits & trait) != 0;

    internal static int Bias(this T traits, T positive, T negative) =>
        traits.Has(positive) ? 1 : traits.Has(negative) ? -1 : 0;

    internal static T Express(HumanAttributes attributes)
    {
        T result = T.None;
        foreach (var entry in Catalog)
            if (entry.Matches(attributes)) result |= entry.Trait;
        return result;
    }
}
