using System;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal enum HumanSkill { Gathering, Woodcraft, Farming, Construction, Husbandry, Diplomacy }

// Half-hundredths preserve the exact 1.5x Genius bonus even on odd gains.
internal sealed class HumanSkills(bool genius = false)
{
    private const int UnitsPerPoint = 200;
    private const int Maximum = 100 * UnitsPerPoint;
    private readonly int[] _practice = new int[(int)HumanSkill.Diplomacy + 1];

    internal int this[HumanSkill skill] => _practice[(int)skill] / UnitsPerPoint;

    internal static HumanSkill? SkillFor(Kind action) => action switch
    {
        Kind.Gather or Kind.GatherStone => HumanSkill.Gathering,
        Kind.GatherWood or Kind.Chop or Kind.CraftAxe => HumanSkill.Woodcraft,
        Kind.Till or Kind.Plant or Kind.Water or Kind.Weed or Kind.Harvest => HumanSkill.Farming,
        Kind.BuildStructure or Kind.BuildPasture => HumanSkill.Construction,
        Kind.TameLivestock or Kind.FeedLivestock or Kind.HarvestLivestock => HumanSkill.Husbandry,
        _ => null,
    };

    internal void Practice(Kind action, HumanAttributes attributes)
    {
        if (SkillFor(action) is { } skill)
            Practice(skill, attributes);
    }

    internal void Practice(HumanSkill skill, HumanAttributes attributes)
    {
        ref int points = ref _practice[(int)skill];
        points = Math.Min(Maximum, points + (200 + attributes.Intelligence + attributes.Diligence) * (genius ? 3 : 2));
    }

    internal double WorkRate(Kind action) => SkillFor(action) is { } skill
        ? 1 + 0.15 * _practice[(int)skill] / Maximum : 1;

    internal void Teach(HumanSkills student)
    {
        int best = 0;
        for (int i = 1; i < _practice.Length; i++)
            if (_practice[i] > _practice[best])
                best = i;
        ref int learned = ref student._practice[best];
        if (learned < _practice[best])
            learned = Math.Min(_practice[best], learned + UnitsPerPoint);
    }
}
