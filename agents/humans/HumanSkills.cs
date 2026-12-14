using System;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal enum HumanSkill
{
    Gathering, Woodcraft, Farming, Construction, Husbandry, Diplomacy, Hunting, Provisioning, Medicine,
}

internal sealed class HumanSkills(HumanTrait traits = HumanTrait.None)
{
    // Preserve fractional practice when 1.5x Genius and 1.25x learning bonuses stack.
    private const int UnitsPerPoint = 800;
    private const int Maximum = 100 * UnitsPerPoint;
    private static readonly int SkillCount = Enum.GetValues<HumanSkill>().Length;
    private readonly int[] _practice = new int[SkillCount];

    internal int this[HumanSkill skill] => _practice[(int)skill] / UnitsPerPoint;

    internal static HumanSkill? WorkSkill(Kind action) => action switch
    {
        Kind.Gather or Kind.GatherStone => HumanSkill.Gathering,
        Kind.GatherWood or Kind.Chop or Kind.CraftAxe or Kind.PlantTree => HumanSkill.Woodcraft,
        Kind.Till or Kind.Plant or Kind.Water or Kind.Weed or Kind.Harvest => HumanSkill.Farming,
        Kind.BuildStructure or Kind.BuildPasture => HumanSkill.Construction,
        Kind.TameLivestock or Kind.FeedLivestock or Kind.HarvestLivestock
            or Kind.MilkCow or Kind.CollectEggs => HumanSkill.Husbandry,
        Kind.FetchProvisions or Kind.StockPantry => HumanSkill.Provisioning,
        Kind.TreatWounds => HumanSkill.Medicine,
        _ => null,
    };

    internal void Practice(Kind action, HumanAttributes attributes, bool legacyWork = false)
    {
        // The historical replay predates Hunting and used equal rewards for every task.
        var field = action == Kind.Hunt && !legacyWork ? HumanSkill.Hunting : WorkSkill(action);
        if (field is not { } skill) return;
        // Construction stages and completed deliveries are scarcer than routine chores.
        // Give the delivery bonus on stocking the pantry, never on pickup.
        int weight = legacyWork ? 1 : action switch
        {
            Kind.BuildStructure or Kind.BuildPasture or Kind.TameLivestock or Kind.StockPantry => 2,
            Kind.Hunt or Kind.TreatWounds => 3,
            _ => 1,
        };
        Practice(skill, attributes, weight);
    }

    internal void Practice(HumanSkill skill, HumanAttributes attributes) => Practice(skill, attributes, 1);

    private void Practice(HumanSkill skill, HumanAttributes attributes, int weight)
    {
        ref int points = ref _practice[(int)skill];
        int gain = (200 + attributes.Intelligence + attributes.Diligence) * (traits.Has(HumanTrait.Genius) ? 3 : 2);
        bool bonus = traits.Has(points < 30 * UnitsPerPoint ? HumanTrait.QuickStudy : HumanTrait.LateBloomer);
        points = Math.Min(Maximum, points + weight * gain * (bonus ? 5 : 4));
    }

    internal double LeadershipInterval => HumanLife.SecondsPerYear / (traits.Has(HumanTrait.NaturalLeader) ? 3 : 2);

    internal void AssumeLeadership()
    {
        // Recognition for winning office is a minimum, never a repeatable reward.
        ref int diplomacy = ref _practice[(int)HumanSkill.Diplomacy];
        int minimum = traits.Has(HumanTrait.NaturalLeader) ? 30 : 10;
        diplomacy = Math.Max(diplomacy, minimum * UnitsPerPoint);
    }

    // Hunting saves energy at contact without changing pursuit or animation timing.
    internal double HuntingEffort => 1 - 0.15 * _practice[(int)HumanSkill.Hunting] / Maximum;

    internal double WorkRate(Kind action) => WorkSkill(action) is { } skill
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
