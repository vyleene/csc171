using System;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

// Lifetime scores, independent of parentage, age and the agent's decision RNG.
internal readonly record struct HumanAttributes(byte Curiosity, byte Endurance, byte Strength,
    byte Intelligence, byte Sociability, byte Generosity, byte Courage, byte Diligence,
    byte Recall, byte Vitality, byte Dexterity, byte Empathy)
{
    internal static HumanAttributes Neutral => new(50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50);

    internal static HumanAttributes Generate(int seed)
    {
        var random = new Random(seed ^ 0x54415254);
        // Append rolls to keep the original eight scores stable for existing seeds.
        return new(Roll(), Roll(), Roll(), Roll(), Roll(), Roll(), Roll(), Roll(),
            Roll(), Roll(), Roll(), Roll());

        byte Roll()
        {
            // Twelve independent uniforms sum to mean 6 and variance 1.
            double sum = 0;
            for (int i = 0; i < 12; i++)
                sum += random.NextDouble();
            return (byte)Math.Clamp(Math.Round(50 + 15 * (sum - 6)), 0, 100);
        }
    }

    private static double Offset(byte score) => (score - 50) / 50.0;
    internal double RecallSeconds => 120 + 30 * Offset(Recall);
    internal double HealingRate => 0.2 * (1 + 0.25 * Offset(Vitality));
    internal double NeighborHunger => 0.60 - 0.08 * Offset(Empathy);
    internal int StrikeDamage => 20 + Strength / 5;
    internal double Stamina => 1 + 0.10 * Offset(Endurance);
    internal double GreetingGain => 0.1 * (1 + 0.20 * Offset(Sociability));
    internal double Sharing => 1 + 0.18 * Offset(Generosity) + 0.07 * Offset(Sociability);

    // The same bounded factor weights both the base score and the village bonus.
    internal double Preference(Kind kind) => kind switch
    {
        Kind.Roam => 1 + 0.20 * Offset(Curiosity),
        Kind.Gather => 1 + 0.08 * Offset(Curiosity) + 0.04 * Offset(Diligence) + 0.03 * Offset(Endurance),
        Kind.Hunt => 1 + 0.15 * Offset(Courage) + 0.06 * Offset(Strength) + 0.04 * Offset(Endurance),
        Kind.GatherWood or Kind.GatherStone or Kind.Chop =>
            1 + 0.10 * Offset(Strength) + 0.06 * Offset(Endurance) + 0.04 * Offset(Diligence),
        Kind.BuildStructure or Kind.BuildPasture =>
            1 + 0.09 * Offset(Strength) + 0.07 * Offset(Diligence) + 0.04 * Offset(Intelligence),
        Kind.CraftAxe => 1 + 0.15 * Offset(Intelligence),
        Kind.Till or Kind.Plant or Kind.Water or Kind.Weed or Kind.Harvest =>
            1 + 0.09 * Offset(Diligence) + 0.04 * Offset(Endurance) + 0.02 * Offset(Intelligence),
        Kind.TameLivestock => 1 + 0.08 * Offset(Courage) + 0.07 * Offset(Diligence),
        Kind.FeedLivestock or Kind.HarvestLivestock => 1 + 0.15 * Offset(Diligence),
        Kind.StockpileDeposit => 1 + 0.06 * Offset(Generosity) + 0.05 * Offset(Diligence) + 0.04 * Offset(Endurance),
        _ => 1,
    };

    internal double WorkRate(Kind kind) => kind switch
    {
        Kind.GatherWood or Kind.GatherStone or Kind.Chop or Kind.Till or Kind.BuildStructure
            or Kind.BuildPasture => 1 + 0.15 * Offset(Strength),
        Kind.CraftAxe => 1 + 0.15 * Offset(Intelligence) + 0.10 * Offset(Dexterity),
        Kind.Plant or Kind.Weed or Kind.Harvest => 1 + 0.10 * Offset(Dexterity),
        _ => 1,
    };
}
