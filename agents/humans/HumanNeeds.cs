using System;
using Kinfield.Simulation;

namespace Kinfield.People;

internal enum HumanStage { Child, Adult, Elder }
internal enum HumanDeath { None, OldAge, Deprivation, Predation, Disease, Infection, Cancer, Heatstroke, Hypothermia }

internal sealed class HumanNeeds(int maximum = 100)
{
    internal double Hunger { get; set; } = 0.12;
    internal double Fatigue { get; set; } = 0.04;
    internal HitPoints HP { get; } = new(maximum);
    internal double Health => HP.Fraction;
    [Historical(27)] internal HumanIllness Illness;
    internal bool NeedsRest => HP.SeriouslyInjured || Illness.NeedsRest;
    internal double Mobility => HP.Mobility * Illness.Pace * (1 - 0.35 * ThermalStress);
    [Historical(29)] private double _thermalLoad;
    internal double ThermalStress => Math.Abs(_thermalLoad);
    internal bool SeekRelief => ThermalStress >= 0.25;
    internal string ThermalCondition => _thermalLoad switch
    {
        >= 0.6 => "Heatstroke",
        >= 0.25 => "Heat exhaustion",
        <= -0.6 => "Hypothermia",
        <= -0.25 => "Chills",
        _ => "",
    };

    internal HumanDeath AdvanceTemperature(double delta, double rate, bool indoors)
    {
        // Temperature, not distance travelled, determines whether exposure continues.
        if (indoors || rate == 0)
            _thermalLoad = Math.CopySign(Math.Max(0, ThermalStress - delta * (indoors ? 0.5 : 0.25)), _thermalLoad);
        else
            _thermalLoad += delta * rate;
        if (ThermalStress < 1 - 1e-9) return HumanDeath.None;
        return _thermalLoad > 0 ? HumanDeath.Heatstroke : HumanDeath.Hypothermia;
    }

    internal double SecondsToThermalDeath(double rate) =>
        rate == 0 ? 0 : (Math.Sign(rate) - _thermalLoad) / rate;
    internal bool Starving => Hunger >= 0.95;
    internal bool Exhausted => Fatigue >= 0.8;

    internal void Advance(double delta, double distance, double endurance, HumanStage stage, HumanFood food,
        double hungerFactor, double healingRate)
    {
        double rate = stage switch { HumanStage.Child => 0.73, HumanStage.Elder => 0.92, _ => 1 };
        double gain = HungerGain(1, food, rate * hungerFactor);
        // Split a tick at the hunger thresholds, even when it spans both.
        double TimeBelow(double threshold) => Hunger >= threshold ? 0
            : gain > 0 ? Math.Min(delta, (threshold - Hunger) / gain) : delta;
        double fed = TimeBelow(0.40);
        double starving = delta - TimeBelow(0.95);
        Hunger = Math.Min(1, Hunger + gain * delta);
        Fatigue = Math.Min(1, Fatigue + TravelFatigue(distance, endurance));
        if (fed > 0) HP.Recover(fed, healingRate);
        if (fed < delta) HP.Recover(delta - fed, 0);
        if (starving > 0)
            HP.Damage(0.8 * starving, combat: false);
    }

    internal double HungerGain(double seconds, HumanFood food, double ageRate = 1) =>
        food.HungerPerSecond * seconds * ageRate;
    internal static double TravelFatigue(double distance, double endurance) => 0.025 * distance / endurance;
    internal void Eat(HumanFood food, double relief = 1) => Hunger = Math.Clamp(Hunger - food.MealRelief * relief, 0, 1);
    internal void Rest(double amount) => Fatigue = Math.Clamp(Fatigue - amount, 0, 1);
}

internal sealed class HumanLife(double age)
{
    internal const double SecondsPerYear = 36;
    internal const double AdultAge = 21 * SecondsPerYear;

    internal double Age { get; private set; } = age;
    // Derived from the owner's genes and traits at creation and on restore.
    [NonSerialized] internal double ElderThreshold;
    internal HumanStage Stage => Age < AdultAge ? HumanStage.Child : Age < ElderThreshold ? HumanStage.Adult : HumanStage.Elder;
    internal bool SeekingFamily { get; set; }

    internal void Advance(double delta)
    {
        var previous = Stage;
        Age += delta;
        if (previous == HumanStage.Child && Stage == HumanStage.Adult)
            SeekingFamily = true;
    }
}
