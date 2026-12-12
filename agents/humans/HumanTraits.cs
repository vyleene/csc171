using System;
using System.Collections.Generic;
using T = Kinfield.People.HumanTrait;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

[Flags]
internal enum HumanTrait
{
    None = 0, BigGuy = 1, Tiny = 1 << 1, LightningFast = 1 << 2, Sluggish = 1 << 3,
    IronBody = 1 << 4, Frail = 1 << 5, Tireless = 1 << 6, Glutton = 1 << 7,
    SmallAppetite = 1 << 8, Regenerative = 1 << 9, Brave = 1 << 10, Coward = 1 << 11,
    Kindhearted = 1 << 12, Greedy = 1 << 13, Workaholic = 1 << 14, Lazy = 1 << 15,
    Adventurous = 1 << 16, Homebody = 1 << 17, Genius = 1 << 18, NaturalLeader = 1 << 19,
    GreenThumb = 1 << 20, BeastFriend = 1 << 21, LongLived = 1 << 22, Lucky = 1 << 23,
}

internal enum Rarity { Common = 9, Uncommon = 6, Rare = 3 }

internal static class HumanTraits
{
    internal sealed record Definition(T Trait, string Name, Rarity Rarity, string Effect,
        Func<HumanAttributes, double> Affinity, T Opposite = T.None)
    {
        internal double Chance(HumanAttributes attributes) =>
            (int)Rarity * 0.01 * (0.25 + 0.015 * Affinity(attributes));
    }

    internal static readonly IReadOnlyList<Definition> Catalog = new Definition[]
    {
        new(T.BigGuy, "Big Guy", Rarity.Uncommon, "+25% size, +20 max HP", a => (a.Strength + a.Vitality) / 2.0, T.Tiny),
        new(T.Tiny, "Tiny", Rarity.Uncommon, "−20% size, −15 max HP", a => 100 - a.Strength, T.BigGuy),
        new(T.LightningFast, "Lightning Fast", Rarity.Rare, "+40% movement speed", a => (a.Dexterity + a.Endurance) / 2.0, T.Sluggish),
        new(T.Sluggish, "Sluggish", Rarity.Common, "−25% movement speed", a => 100 - a.Dexterity, T.LightningFast),
        new(T.IronBody, "Iron Body", Rarity.Rare, "−25% predator damage", a => (a.Vitality + a.Endurance) / 2.0, T.Frail),
        new(T.Frail, "Frail", Rarity.Uncommon, "−25 max HP", a => 100 - a.Vitality, T.IronBody),
        new(T.Tireless, "Tireless", Rarity.Rare, "−40% exertion fatigue", a => a.Endurance),
        new(T.Glutton, "Glutton", Rarity.Common, "+35% hunger growth", a => a.Strength, T.SmallAppetite),
        new(T.SmallAppetite, "Small Appetite", Rarity.Uncommon, "−25% hunger growth", a => a.Endurance, T.Glutton),
        new(T.Regenerative, "Regenerative", Rarity.Rare, "Double healing while well fed", a => a.Vitality),
        new(T.Brave, "Brave", Rarity.Common, "Can stand ground at 55% HP", a => a.Courage, T.Coward),
        new(T.Coward, "Coward", Rarity.Common, "Flees sooner and avoids fighting", a => 100 - a.Courage, T.Brave),
        new(T.Kindhearted, "Kindhearted", Rarity.Common, "+30% voluntary sharing priority", a => (a.Empathy + a.Generosity) / 2.0, T.Greedy),
        new(T.Greedy, "Greedy", Rarity.Common, "-35% voluntary sharing priority, -20% stockpile deposit priority", a => 100 - a.Generosity, T.Kindhearted),
        new(T.Workaholic, "Workaholic", Rarity.Uncommon, "+15% work priority when fed and rested", a => a.Diligence, T.Lazy),
        new(T.Lazy, "Lazy", Rarity.Common, "-15% work priority, +15% leisure priority", a => 100 - a.Diligence, T.Workaholic),
        new(T.Adventurous, "Adventurous", Rarity.Common, "Explores up to 20 steps from here", a => a.Curiosity, T.Homebody),
        new(T.Homebody, "Homebody", Rarity.Common, "Roams up to 5 steps and prefers their own home", a => 100 - a.Curiosity, T.Adventurous),
        new(T.Genius, "Genius", Rarity.Rare, "+50% practice gain", a => (a.Intelligence + a.Recall) / 2.0),
        new(T.NaturalLeader, "Natural Leader", Rarity.Rare, "+0.12 leadership score", a => (a.Sociability + a.Intelligence + a.Courage) / 3.0),
        new(T.GreenThumb, "Green Thumb", Rarity.Uncommon, "+25% farming speed", a => (a.Diligence + a.Dexterity) / 2.0),
        new(T.BeastFriend, "Beast Friend", Rarity.Uncommon, "+25% livestock handling speed", a => (a.Empathy + a.Courage) / 2.0),
        new(T.LongLived, "Long-Lived", Rarity.Rare, "+30% maximum lifespan", a => a.Vitality),
        new(T.Lucky, "Lucky", Rarity.Rare, "20% chance of extra food, wood or stone if it fits", a => 50),
    };

    internal static bool Has(this T traits, T trait) => (traits & trait) != 0;

    internal static T Generate(int seed, HumanAttributes attributes)
    {
        var random = new Random(seed ^ 0x4E414D45);
        // Shuffle so the first entries have no advantage when the four slots fill.
        Span<int> order = stackalloc int[Catalog.Count];
        for (int i = 0; i < order.Length; i++)
            order[i] = i;
        random.Shuffle(order);
        T result = T.None;
        int count = 0;
        foreach (int index in order)
        {
            var entry = Catalog[index];
            if (result.Has(entry.Opposite) || random.NextDouble() >= entry.Chance(attributes))
                continue;
            result |= entry.Trait;
            if (++count == 4)
                break;
        }
        return result;
    }

    internal static double Productivity(this T traits, Kind action) => action switch
    {
        Kind.Till or Kind.Plant or Kind.Water or Kind.Weed or Kind.Harvest when traits.Has(T.GreenThumb) => 1.25,
        Kind.FeedLivestock or Kind.TameLivestock or Kind.HarvestLivestock when traits.Has(T.BeastFriend) => 1.25,
        _ => 1,
    };
}
