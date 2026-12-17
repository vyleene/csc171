using System;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal enum Gene
{
    Strength, Endurance, Agility, Vitality,
    Intelligence, Perception, Memory, Curiosity,
    Courage, Sociability, Empathy, Discipline
}

// Chromosome order also defines inheritance masks and the three profile groups.
internal readonly record struct HumanAttributes(
    byte Strength, byte Endurance, byte Agility, byte Vitality,
    byte Intelligence, byte Perception, byte Memory, byte Curiosity,
    byte Courage, byte Sociability, byte Empathy, byte Discipline)
{
    internal const int Budget = 600;
    internal static readonly Gene[] Genes = Enum.GetValues<Gene>();

    internal byte this[Gene gene] => gene switch
    {
        Gene.Strength => Strength, Gene.Endurance => Endurance, Gene.Agility => Agility, Gene.Vitality => Vitality,
        Gene.Intelligence => Intelligence, Gene.Perception => Perception, Gene.Memory => Memory, Gene.Curiosity => Curiosity,
        Gene.Courage => Courage, Gene.Sociability => Sociability, Gene.Empathy => Empathy, Gene.Discipline => Discipline,
        _ => throw new ArgumentOutOfRangeException(nameof(gene)),
    };

    // Spread corrections evenly, randomizing the remainder so no gene is favored.
    internal static HumanAttributes Balance(Span<byte> scores, Random random)
    {
        int remaining = Budget;
        foreach (byte value in scores) remaining -= value;
        int step = Math.Sign(remaining);
        Span<int> order = stackalloc int[Genes.Length];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        random.Shuffle(order);
        while (remaining != 0)
        {
            foreach (int i in order)
            {
                int next = scores[i] + step;
                if (next is < 0 or > 100) continue;
                scores[i] = (byte)next;
                remaining -= step;
                if (remaining == 0) break;
            }
        }
        return new(scores[0], scores[1], scores[2], scores[3], scores[4], scores[5],
            scores[6], scores[7], scores[8], scores[9], scores[10], scores[11]);
    }

    internal static HumanAttributes Generate(int seed)
    {
        var random = new Random(seed ^ 0x54415254);
        Span<byte> scores = stackalloc byte[Genes.Length];
        for (int i = 0; i < scores.Length; i++) scores[i] = Roll();
        return Balance(scores, random);

        byte Roll()
        {
            // Twelve independent uniforms sum to mean 6 and variance 1.
            double sum = 0;
            for (int i = 0; i < 12; i++)
                sum += random.NextDouble();
            return (byte)Math.Clamp(Math.Round(50 + 15 * (sum - 6)), 0, 100);
        }
    }

    // Only capabilities use these scores. The chromosome stays integral and balanced.
    internal double Effective(Gene gene, HumanStage stage) => this[gene] * ((stage, gene) switch
    {
        (HumanStage.Child, Gene.Strength) => 0.55,
        (HumanStage.Child, Gene.Endurance or Gene.Intelligence) => 0.75,
        (HumanStage.Child, Gene.Agility or Gene.Perception) => 0.90,
        (HumanStage.Child, Gene.Vitality) => 0.85,
        (HumanStage.Elder, Gene.Strength or Gene.Vitality) => 0.75,
        (HumanStage.Elder, Gene.Endurance) => 0.80,
        (HumanStage.Elder, Gene.Agility) => 0.70,
        (HumanStage.Elder, Gene.Perception) => 0.85,
        _ => 1.0,
    });

    private static double Offset(double score) => (score - 50) / 50.0;
    internal double RecallSeconds => 120 + 30 * Offset(Memory);
    internal int ResourceRange(HumanStage stage) => 18 + (int)Math.Round(4 * Offset(Effective(Gene.Perception, stage)));
    internal float PaceFactor(HumanStage stage) => (float)(1 + 0.10 * Offset(Effective(Gene.Agility, stage)));
    internal int MaxHealth => 100 + (int)Math.Round(15 * Offset(Vitality));
    // Use inherited scores, not age-adjusted capabilities: aging must not
    // move the thresholds that determine the person's current life stage.
    internal double BaseLifespanYears => 65 + 0.35 * Vitality + 0.15 * Endurance;
    internal double Leadership => (Sociability + Intelligence + Courage) / 300.0;
    internal double HealingRate(HumanStage stage) => 0.2 * (1 + 0.25 * Offset(Effective(Gene.Vitality, stage)));
    internal double NeighborHunger => 0.60 - 0.08 * Offset(Empathy);
    internal int StrikeDamage => 20 + Strength / 5;
    internal double Stamina(HumanStage stage) => 1 + 0.10 * Offset(Effective(Gene.Endurance, stage));
    internal double GreetingGain => 0.1 * (1 + 0.20 * Offset(Sociability));
    internal double Sharing => 1 + 0.15 * Offset(Empathy) + 0.06 * Offset(Sociability) + 0.04 * Offset(Discipline);

    // The same bounded factor weights both the base score and the village bonus.
    internal double Preference(Kind kind) => kind switch
    {
        Kind.Roam => 1 + 0.20 * Offset(Curiosity),
        Kind.Gather => 1 + 0.08 * Offset(Curiosity) + 0.04 * Offset(Discipline) + 0.03 * Offset(Endurance),
        Kind.Hunt => 1 + 0.15 * Offset(Courage) + 0.06 * Offset(Strength) + 0.04 * Offset(Endurance),
        Kind.GatherWood or Kind.GatherStone or Kind.Chop =>
            1 + 0.10 * Offset(Strength) + 0.06 * Offset(Endurance) + 0.04 * Offset(Discipline),
        Kind.BuildStructure or Kind.BuildPasture =>
            1 + 0.09 * Offset(Strength) + 0.07 * Offset(Discipline) + 0.04 * Offset(Intelligence),
        Kind.CraftAxe => 1 + 0.15 * Offset(Intelligence),
        Kind.Till or Kind.Plant or Kind.Water or Kind.Weed or Kind.Harvest =>
            1 + 0.09 * Offset(Discipline) + 0.04 * Offset(Endurance) + 0.02 * Offset(Intelligence),
        Kind.TameLivestock => 1 + 0.08 * Offset(Courage) + 0.07 * Offset(Discipline),
        Kind.FeedLivestock or Kind.HarvestLivestock => 1 + 0.15 * Offset(Discipline),
        Kind.StockpileDeposit => 1 + 0.06 * Offset(Empathy) + 0.05 * Offset(Discipline) + 0.04 * Offset(Endurance),
        _ => 1,
    };

    // Shared by job assignment and work speed. All weights sum to 20.
    internal double Aptitude(HumanWork job, HumanStage stage = HumanStage.Adult) => job switch
    {
        HumanWork.Foraging => (7 * Effective(Gene.Perception, stage) + 5 * Memory + 4 * Effective(Gene.Agility, stage) + 4 * Courage) / 20.0,
        HumanWork.Farming => (8 * Discipline + 6 * Effective(Gene.Endurance, stage) + 6 * Effective(Gene.Agility, stage)) / 20.0,
        HumanWork.Livestock => (8 * Empathy + 6 * Discipline + 6 * Courage) / 20.0,
        HumanWork.Materials => (6 * Effective(Gene.Strength, stage) + 5 * Effective(Gene.Endurance, stage) + 5 * Effective(Gene.Perception, stage) + 4 * Memory) / 20.0,
        HumanWork.Construction => (8 * Effective(Gene.Strength, stage) + 7 * Effective(Gene.Intelligence, stage) + 5 * Discipline) / 20.0,
        HumanWork.Provisioning or HumanWork.Hauling => (8 * Effective(Gene.Endurance, stage) + 6 * Empathy + 6 * Discipline) / 20.0,
        HumanWork.Blacksmith => (Effective(Gene.Strength, stage) + Effective(Gene.Intelligence, stage) + Discipline) / 3.0,
        HumanWork.Medicine => (8 * Effective(Gene.Intelligence, stage) + 6 * Empathy + 6 * Effective(Gene.Perception, stage)) / 20.0,
        _ => throw new ArgumentOutOfRangeException(nameof(job)),
    };

    internal double WorkRate(Kind kind, HumanStage stage = HumanStage.Adult)
    {
        double score = kind switch
        {
            Kind.Gather => Aptitude(HumanWork.Foraging, stage),
            Kind.Hunt => (Effective(Gene.Perception, stage) + Effective(Gene.Agility, stage) + Courage) / 3.0,
            Kind.Till or Kind.Plant or Kind.Water or Kind.Weed or Kind.Harvest or Kind.PlantTree =>
                Aptitude(HumanWork.Farming, stage),
            Kind.TameLivestock or Kind.FeedLivestock or Kind.HarvestLivestock or Kind.MilkCow or Kind.CollectEggs =>
                Aptitude(HumanWork.Livestock, stage),
            Kind.GatherWood or Kind.GatherStone or Kind.Chop or Kind.Mine => Aptitude(HumanWork.Materials, stage),
            Kind.BuildStructure or Kind.BuildPasture => Aptitude(HumanWork.Construction, stage),
            Kind.Forge => Aptitude(HumanWork.Blacksmith, stage),
            Kind.CraftGear or Kind.CraftAxe => (Effective(Gene.Intelligence, stage) + Effective(Gene.Agility, stage)) / 2.0,
            Kind.FetchProvisions or Kind.StockPantry or Kind.StockpileDeposit or Kind.StockpileWithdraw
                or Kind.HomeDeposit or Kind.HomeWithdraw => Aptitude(HumanWork.Provisioning, stage),
            Kind.TreatWounds => Aptitude(HumanWork.Medicine, stage),
            _ => 50,
        };
        return 1 + (score - 50) / 200;
    }
}
