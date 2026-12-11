using System;

namespace Kinfield.People;

internal enum HumanStage { Child, Adult, Elder }
internal enum HumanDeath { None, OldAge, Deprivation }

internal sealed class HumanNeeds
{
    internal double Hunger { get; set; } = 0.12;
    internal double Fatigue { get; set; } = 0.04;
    internal double Health { get; private set; } = 1;

    internal void Advance(double delta, double distance, double endurance, HumanStage stage)
    {
        double rate = stage switch { HumanStage.Child => 0.73, HumanStage.Elder => 0.92, _ => 1 };
        Hunger = Math.Min(1, Hunger + 0.011 * delta * rate);
        Fatigue = Math.Min(1, Fatigue + TravelFatigue(distance, endurance));
        if (Hunger >= 0.95)
            Health = Math.Max(0, Health - 0.008 * delta);
        else if (Health > 0 && Hunger < 0.40)
            Health = Math.Min(1, Health + 0.002 * delta);
    }

    internal static double TravelFatigue(double distance, double endurance) => 0.025 * distance / endurance;
    internal void Eat() => Hunger = Math.Clamp(Hunger - 0.55, 0, 1);
    internal void Rest(double amount) => Fatigue = Math.Clamp(Fatigue - amount, 0, 1);
}

internal sealed class HumanLife(double age, double curiosity, double endurance)
{
    internal const double SecondsPerYear = 36;
    internal const double AdultAge = 21 * SecondsPerYear;
    internal const double ElderAge = 60 * SecondsPerYear;
    internal const double MaximumAge = 90 * SecondsPerYear;

    internal double Age { get; private set; } = age;
    internal double Curiosity => curiosity;
    internal double Endurance => endurance;
    internal HumanStage Stage => Age < AdultAge ? HumanStage.Child : Age < ElderAge ? HumanStage.Adult : HumanStage.Elder;
    internal float Pace => Stage switch { HumanStage.Child => 0.86f, HumanStage.Elder => 0.75f, _ => 1f };
    internal bool SeekingFamily { get; set; }

    internal void Advance(double delta)
    {
        var previous = Stage;
        Age += delta;
        if (previous == HumanStage.Child && Stage == HumanStage.Adult)
            SeekingFamily = true;
    }
}
