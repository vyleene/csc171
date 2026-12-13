using System;
using System.Collections.Generic;

namespace Kinfield.People;

internal readonly record struct HumanName(string Given, string Family)
{
    internal string Full => $"{Given} {Family}";
}

// Scoped to a single world. Naming never consumes simulation or genetics draws.
internal sealed class HumanNames
{
    private static readonly HumanName[] MaleFounders =
    [
        new("Kenji", "Gloria"),
        new("Lex", "Cabasag"),
        new("Francis", "Gerondio"),
        new("Calvyn", "Adeva"),
        new("Michael", "Novela"),
        new("Reymark", "Degamo"),
        new("Jericho", "Villadolid"),
        new("Julius", "Zalsos"),
        new("Jeric", "Balos"),
        new("Desmond", "Bongcawel"),
        new("Sammy", "Ditanongun"),
    ];
    private int _nextMaleFounder;

    private static readonly string[] Female =
    [
        "Ada", "Alma", "Anya", "Aria", "Bea", "Bryn", "Cora", "Dawn", "Eden", "Eira",
        "Ella", "Esme", "Faye", "Fern", "Flora", "Freya", "Hana", "Hazel", "Iris", "Ivy",
        "Jade", "June", "Kaia", "Lena", "Lily", "Luna", "Lyra", "Mae", "Mara", "Mira",
        "Nell", "Nora", "Olive", "Opal", "Orla", "Poppy", "Rina", "Rose", "Ruby", "Sage",
        "Sora", "Tala", "Tess", "Thea", "Uma", "Vera", "Wren", "Yara", "Zara", "Zoe",
    ];

    private static readonly string[] Male =
    [
        "Alden", "Amir", "Arlo", "Asa", "Ben", "Bram", "Cai", "Cal", "Cedar", "Cole",
        "Dane", "Dax", "Eli", "Ellis", "Emil", "Ezra", "Finn", "Felix", "Gabe", "Hugo",
        "Ian", "Ivo", "Jace", "Jules", "Kai", "Kian", "Leo", "Levi", "Liam", "Luca",
        "Max", "Milo", "Nico", "Noah", "Oren", "Oscar", "Otto", "Owen", "Pax", "Remy",
        "Rian", "Robin", "Rowan", "Silas", "Theo", "Toby", "Vale", "Will", "Yuri", "Zane",
    ];

    private static readonly string[] Families =
    [
        "Ash", "Baker", "Bell", "Birch", "Bloom", "Brook", "Burns", "Byrd", "Clay", "Cook",
        "Dale", "Dunn", "Elm", "Field", "Finch", "Ford", "Fox", "Frost", "Gray", "Green",
        "Hale", "Hart", "Heath", "Hill", "Holt", "Lake", "Lane", "Lark", "Lee", "Marsh",
        "Mills", "Moon", "Moss", "Oak", "Park", "Pike", "Pine", "Reed", "Rook", "Shaw",
        "Sky", "Snow", "Stone", "Swift", "Thorn", "Wade", "Ward", "West", "Wood", "Wynn",
    ];

    private readonly HashSet<string> _arrivals = [];
    private readonly Dictionary<(int, int), string> _couples = [];
    private readonly Dictionary<(string, bool), HashSet<string>> _given = [];

    internal HumanName Assign(int profileSeed, bool female, IReadOnlyList<HumanAgent> parents)
    {
        // Generated founders and manual placements share the same per-world sequence.
        if (!female && parents.Count == 0 && _nextMaleFounder < MaleFounders.Length)
            return MaleFounders[_nextMaleFounder++];

        var random = new Random(profileSeed ^ 0x4E414D53);
        string family;
        if (parents.Count == 0)
            family = Pick(Families, _arrivals, random);
        else if (parents.Count == 1)
            family = parents[0].Name.Family;
        else
        {
            var a = parents[0];
            var b = parents[1];
            if (a.Id > b.Id) (a, b) = (b, a);
            var key = (a.Id, b.Id);
            if (!_couples.TryGetValue(key, out family))
                _couples[key] = family = random.Next(2) == 0 ? a.Name.Family : b.Name.Family;
        }
        if (!_given.TryGetValue((family, female), out var used))
            _given[(family, female)] = used = [];
        return new(Pick(female ? Female : Male, used, random), family);
    }

    // Reuse a name only after exhausting the pool, even in long-running worlds.
    private static string Pick(string[] pool, HashSet<string> used, Random random)
    {
        if (used.Count == pool.Length) used.Clear();
        int start = random.Next(pool.Length);
        while (!used.Add(pool[start])) start = (start + 1) % pool.Length;
        return pool[start];
    }
}
