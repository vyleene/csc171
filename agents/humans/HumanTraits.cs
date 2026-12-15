using System;
using System.Collections.Generic;
using T = Kinfield.People.HumanTrait;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

[Flags]
internal enum HumanTrait : ulong
{
    None = 0, BigGuy = 1, Tiny = 1 << 1, LightningFast = 1 << 2, Sluggish = 1 << 3,
    IronBody = 1 << 4, Frail = 1 << 5, Tireless = 1 << 6, Glutton = 1 << 7,
    SmallAppetite = 1 << 8, Regenerative = 1 << 9, Brave = 1 << 10, Coward = 1 << 11,
    Kindhearted = 1 << 12, Greedy = 1 << 13, Workaholic = 1 << 14, Lazy = 1 << 15,
    Adventurous = 1 << 16, Homebody = 1 << 17, Genius = 1 << 18, NaturalLeader = 1 << 19,
    GreenThumb = 1 << 20, BeastFriend = 1 << 21, LongLived = 1 << 22, Lucky = 1 << 23,
    SecondChance = 1UL << 24, Mentor = 1UL << 25, Storyteller = 1UL << 26, SeedSaver = 1UL << 27,
    Rainmaker = 1UL << 28, BerryNose = 1UL << 29, PackRat = 1UL << 30, Catnapper = 1UL << 31,
    TeamPlayer = 1UL << 32, LoneWolf = 1UL << 33, LivingMap = 1UL << 34, Scatterbrain = 1UL << 35,
    Woodworker = 1UL << 36, Prospector = 1UL << 37, MasterBuilder = 1UL << 38, Quartermaster = 1UL << 39,
    Herbalist = 1UL << 40, Tracker = 1UL << 41, DeepSleeper = 1UL << 42, Camper = 1UL << 43,
    Outgoing = 1UL << 44, Reserved = 1UL << 45, QuickStudy = 1UL << 46, LateBloomer = 1UL << 47,
}

internal enum Rarity { Common = 9, Uncommon = 6, Rare = 3 }

internal static class HumanTraits
{
    internal sealed record Definition(T Trait, string Name, Rarity Rarity, string Effect,
        Func<HumanAttributes, double> Affinity, T Opposite = T.None)
    {
        // Each flag's bit position is its permanent row-major sprite slot.
        internal int Icon => System.Numerics.BitOperations.TrailingZeroCount((ulong)Trait);
        internal string OppositeName => Opposite == T.None ? "" :
            Catalog[System.Numerics.BitOperations.TrailingZeroCount((ulong)Opposite)].Name;

        internal string Description(bool legacy) => legacy ? Effect : Trait switch
        {
            T.Tiny => Effect + " Walking adds 10% less fatigue per tile.",
            T.Sluggish => Effect + " Walking adds 15% less fatigue per tile.",
            T.Glutton => Effect + " Eating also restores up to 8 energy points.",
            _ => Effect,
        };

        internal double Chance(HumanAttributes attributes) =>
            (int)Rarity * 0.01 * (0.25 + 0.015 * Affinity(attributes));
    }

    private static readonly Definition[] Original =
    {
        new(T.BigGuy, "Big Guy", Rarity.Uncommon, "Grows 25% larger and gains 20 maximum HP. Still occupies one tile.", a => (a.Strength + a.Vitality) / 2.0, T.Tiny),
        new(T.Tiny, "Tiny", Rarity.Uncommon, "Stands 20% smaller and loses 15 maximum HP.", a => 100 - a.Strength, T.BigGuy),
        new(T.LightningFast, "Lightning Fast", Rarity.Rare, "Moves 40% faster when walking, fleeing or chasing prey.", a => (a.Dexterity + a.Endurance) / 2.0, T.Sluggish),
        new(T.Sluggish, "Sluggish", Rarity.Common, "Moves 25% slower when walking, fleeing or chasing prey.", a => 100 - a.Dexterity, T.LightningFast),
        new(T.IronBody, "Iron Body", Rarity.Rare, "Takes 25% less damage from predators. Hunger damage is unchanged.", a => (a.Vitality + a.Endurance) / 2.0, T.Frail),
        new(T.Frail, "Frail", Rarity.Uncommon, "Loses 25 maximum HP. This stacks with changes from body size.", a => 100 - a.Vitality, T.IronBody),
        new(T.Tireless, "Tireless", Rarity.Rare, "Uses 40% less energy for travel, hunting, taming and defense.", a => a.Endurance),
        new(T.Glutton, "Glutton", Rarity.Common, "Hunger rises 35% faster at every age.", a => a.Strength, T.SmallAppetite),
        new(T.SmallAppetite, "Small Appetite", Rarity.Uncommon, "Hunger rises 25% more slowly at every age.", a => a.Endurance, T.Glutton),
        new(T.Regenerative, "Regenerative", Rarity.Rare, "Heals twice as fast above 60% fullness, after 8 seconds without a hit.", a => a.Vitality),
        new(T.Brave, "Brave", Rarity.Common, "Can defend against predators at 55% health instead of 65% as an adult.", a => a.Courage, T.Coward),
        new(T.Coward, "Coward", Rarity.Common, "Avoids fighting and reacts to passing predators one tile sooner as an adult.", a => 100 - a.Courage, T.Brave),
        new(T.Kindhearted, "Kindhearted", Rarity.Common, "Gives voluntary food offers 30% more priority. Dependent care comes first.", a => (a.Empathy + a.Generosity) / 2.0, T.Greedy),
        new(T.Greedy, "Greedy", Rarity.Common, "Reduces priority for voluntary offers by 35% and routine central deposits by 20%.", a => 100 - a.Generosity, T.Kindhearted),
        new(T.Workaholic, "Workaholic", Rarity.Uncommon, "Gives optional work 15% more priority while fed and rested.", a => a.Diligence, T.Lazy),
        new(T.Lazy, "Lazy", Rarity.Common, "Gives optional work 15% less priority and leisure roaming 15% more.", a => 100 - a.Diligence, T.Workaholic),
        new(T.Adventurous, "Adventurous", Rarity.Common, "Explores up to 20 steps during leisure, even after joining a village.", a => a.Curiosity, T.Homebody),
        new(T.Homebody, "Homebody", Rarity.Common, "Roams up to 5 steps during leisure and favors their own home.", a => 100 - a.Curiosity, T.Adventurous),
        new(T.Genius, "Genius", Rarity.Rare, "Gains 50% more practice in every skill. Lessons from mentors are unchanged.", a => (a.Intelligence + a.Recall) / 2.0),
        new(T.NaturalLeader, "Natural Leader", Rarity.Rare, "Adds 0.12 to leadership. Leading others grants at least 30 Diplomacy and 3 practice gains per year.", a => (a.Sociability + a.Intelligence + a.Courage) / 3.0),
        new(T.GreenThumb, "Green Thumb", Rarity.Uncommon, "Works 25% faster on crops and tree planting.", a => (a.Diligence + a.Dexterity) / 2.0),
        new(T.BeastFriend, "Beast Friend", Rarity.Uncommon, "Tames, feeds and harvests livestock, milks cows and collects eggs 25% faster.", a => (a.Empathy + a.Courage) / 2.0),
        new(T.LongLived, "Long-Lived", Rarity.Rare, "Can live to 117 years instead of 90. Elderhood still begins at 60.", a => a.Vitality),
        new(T.Lucky, "Lucky", Rarity.Rare, "Gathering wild food, wood or stone has a 20% chance to yield one extra if it fits.", a => 50),
    };

    private static readonly Definition[] Expansion =
    {
        new(T.SecondChance, "Second Chance", Rarity.Rare, "Survives the first fatal predator hit with 1 HP. Cannot prevent starvation.", a => (a.Vitality + a.Courage) / 2.0),
        new(T.Mentor, "Mentor", Rarity.Rare, "Teaches up to 1 point of their best skill per greeting, up to their own level.", a => (a.Intelligence + a.Generosity) / 2.0),
        new(T.Storyteller, "Storyteller", Rarity.Uncommon, "Greetings restore 8 energy points to each listener, at most once per listener every 10 seconds.", a => (a.Sociability + a.Empathy) / 2.0),
        new(T.SeedSaver, "Seed Saver", Rarity.Uncommon, "Immediately replants weeded plots after harvest. New crops need fresh care.", a => (a.Diligence + a.Recall) / 2.0),
        new(T.Rainmaker, "Rainmaker", Rarity.Rare, "Also waters unclaimed village plots one tile north, south, east and west.", a => (a.Dexterity + a.Intelligence) / 2.0),
        new(T.BerryNose, "Berry Nose", Rarity.Uncommon, "Searches up to 26 steps for wild food instead of 18.", a => (a.Curiosity + a.Recall) / 2.0),
        new(T.PackRat, "Pack Rat", Rarity.Uncommon, "Carries 12 food, 12 wood and 5 stone. Exceeding normal limits costs 20% more travel energy.", a => (a.Strength + a.Endurance) / 2.0),
        new(T.Catnapper, "Catnapper", Rarity.Common, "Naps outdoors for 1.5 seconds instead of 3 and recovers energy 50% faster.", a => a.Endurance),
        new(T.TeamPlayer, "Team Player", Rarity.Uncommon, "Works 20% faster with someone within 3 tiles at the start of skilled work, 10% slower alone.", a => a.Sociability, T.LoneWolf),
        new(T.LoneWolf, "Lone Wolf", Rarity.Uncommon, "Works 20% faster alone, 10% slower with someone within 3 tiles at the start of skilled work.", a => 100 - a.Sociability, T.TeamPlayer),
        new(T.LivingMap, "Living Map", Rarity.Rare, "Shares one recent location each for food, wood and stone per greeting, preserving sighting ages.", a => (a.Recall + a.Generosity) / 2.0, T.Scatterbrain),
        new(T.Scatterbrain, "Scatterbrain", Rarity.Common, "Forgets resource sites after an outdoor nap. Keeps memories of danger and blocked paths.", a => 100 - a.Recall, T.LivingMap),
    };

    private static readonly Definition[] Specialties =
    {
        new(T.Woodworker, "Woodworker", Rarity.Uncommon, "Gathers wood, chops trees and crafts axes 25% faster.", a => (a.Strength + a.Dexterity) / 2.0),
        new(T.Prospector, "Prospector", Rarity.Uncommon, "Searches 26 steps for stone instead of 18 and gathers it 15% faster.", a => (a.Curiosity + a.Diligence) / 2.0),
        new(T.MasterBuilder, "Master Builder", Rarity.Rare, "Builds and upgrades structures and pastures 25% faster.", a => (a.Strength + a.Intelligence) / 2.0),
        new(T.Quartermaster, "Quartermaster", Rarity.Uncommon, "Moves supplies at stockpiles, homes and pantries 25% faster.", a => (a.Generosity + a.Diligence) / 2.0),
        new(T.Herbalist, "Herbalist", Rarity.Rare, "Each completed treatment restores 5 extra HP to the patient.", a => (a.Empathy + a.Intelligence) / 2.0),
        new(T.Tracker, "Tracker", Rarity.Uncommon, "Spots prey up to 8 tiles away instead of 6. Hunting takes 20% less effort at contact.", a => (a.Courage + a.Recall) / 2.0),
        new(T.DeepSleeper, "Deep Sleeper", Rarity.Common, "Recovers energy 25% faster at home and 10% slower outdoors.", a => a.Vitality, T.Camper),
        new(T.Camper, "Camper", Rarity.Common, "Recovers energy 25% faster outdoors and 10% slower at home.", a => (a.Curiosity + a.Endurance) / 2.0, T.DeepSleeper),
        new(T.Outgoing, "Outgoing", Rarity.Common, "Their trust in each person grows 30% faster on the first greeting.", a => a.Sociability, T.Reserved),
        new(T.Reserved, "Reserved", Rarity.Common, "Their trust in others grows 20% less on first greetings and 30% more on later ones.", a => 100 - a.Sociability, T.Outgoing),
        new(T.QuickStudy, "Quick Study", Rarity.Uncommon, "Gains 25% more practice when starting below 30 in a skill.", a => (a.Intelligence + a.Curiosity) / 2.0, T.LateBloomer),
        new(T.LateBloomer, "Late Bloomer", Rarity.Uncommon, "Gains 25% more practice once a skill reaches 30.", a => (a.Diligence + a.Endurance) / 2.0, T.QuickStudy),
    };

    internal static readonly IReadOnlyList<Definition> Catalog = [.. Original, .. Expansion, .. Specialties];
    internal const int LegacyCount = 36;
    internal const T LegacyMask = (T)((1UL << LegacyCount) - 1);

    internal static bool Has(this T traits, T trait) => (traits & trait) != 0;

    internal static T Generate(int seed, HumanAttributes attributes)
    {
        var random = new Random(seed ^ 0x4E414D45);
        // Keep the seeded shuffle order while considering every compatible trait.
        T result = T.None;
        Roll(Original);
        Roll(Expansion);
        Roll(Specialties);
        return result;

        void Roll(Definition[] pool)
        {
            Span<int> order = stackalloc int[pool.Length];
            for (int i = 0; i < order.Length; i++)
                order[i] = i;
            random.Shuffle(order);
            foreach (int index in order)
            {
                var entry = pool[index];
                if (result.Has(entry.Opposite) || random.NextDouble() >= entry.Chance(attributes))
                    continue;
                result |= entry.Trait;
            }
        }
    }

    internal static double Productivity(this T traits, Kind action) => action switch
    {
        Kind.Till or Kind.Plant or Kind.PlantTree or Kind.Water or Kind.Weed or Kind.Harvest when traits.Has(T.GreenThumb) => 1.25,
        Kind.FeedLivestock or Kind.TameLivestock or Kind.HarvestLivestock
            or Kind.MilkCow or Kind.CollectEggs when traits.Has(T.BeastFriend) => 1.25,
        Kind.GatherWood or Kind.Chop or Kind.CraftAxe when traits.Has(T.Woodworker) => 1.25,
        Kind.GatherStone when traits.Has(T.Prospector) => 1.15,
        Kind.BuildStructure or Kind.BuildPasture when traits.Has(T.MasterBuilder) => 1.25,
        Kind.FetchProvisions or Kind.StockPantry or Kind.StockpileDeposit or Kind.StockpileWithdraw
            or Kind.HomeDeposit or Kind.HomeWithdraw when traits.Has(T.Quartermaster) => 1.25,
        _ => 1,
    };

    internal static double RestRate(this T traits, bool indoors)
    {
        double rate = indoors ? 0.32 : traits.Has(T.Catnapper) ? 0.33 : 0.22;
        if (!traits.Has(T.DeepSleeper | T.Camper)) return rate;
        return rate * (indoors == traits.Has(T.DeepSleeper) ? 1.25 : 0.9);
    }

    internal static double GreetingFactor(this T traits, bool first) =>
        traits.Has(T.Reserved) ? (first ? 0.8 : 1.3) : first && traits.Has(T.Outgoing) ? 1.3 : 1;
}
