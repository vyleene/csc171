using System;

namespace Kinfield.People;

internal enum Disease { None, Cold, Fever }

// Times are simulation seconds. A wound can be infected independently of a respiratory illness.
internal struct HumanIllness
{
    internal Disease Active { get; private set; }
    internal double Incubation { get; private set; }
    internal double Symptoms { get; private set; }
    internal double ColdImmunity { get; private set; }
    internal double FeverImmunity { get; private set; }
    internal double WoundInfection { get; private set; }

    // Independent of contagious disease, resistance, treatment and acquired immunity.
    internal const double CancerDuration = 10 * HumanLife.SecondsPerYear;
    [field: Historical(28)] internal double CancerRemaining { get; private set; }
    internal double Capacity => CancerRemaining > 0 ? 0.25 + 0.75 * CancerRemaining / CancerDuration : 1;

    internal void CheckCancer(double roll)
    {
        if (CancerRemaining == 0 && roll < 0.0002)
            CancerRemaining = CancerDuration;
    }

    internal bool AdvanceCancer(double delta)
    {
        if (CancerRemaining == 0) return false;
        CancerRemaining -= delta;
        return CancerRemaining <= 1e-7;
    }

    internal bool Contagious => Active != Disease.None && Incubation == 0;
    internal bool NeedsRest => WoundInfection > 0 || (Contagious && Active == Disease.Fever);
    internal double Pace => Capacity * (NeedsRest ? 0.8 : Contagious ? 0.9 : 1);
    internal double DamageRate => !Contagious ? 0 : Active == Disease.Fever ? 1.4 : 0.45;
    internal double TotalDamageRate => DamageRate + (WoundInfection > 0 ? 1 : 0);

    internal void Expose(Disease disease)
    {
        if (Active != Disease.None || disease == Disease.None ||
            (disease == Disease.Cold ? ColdImmunity : FeverImmunity) > 0) return;
        Active = disease;
        Incubation = 4;
        Symptoms = disease == Disease.Cold ? 16 : 24;
    }

    internal void InfectWound()
    {
        if (WoundInfection == 0) WoundInfection = 18;
    }

    internal void Treat()
    {
        WoundInfection = 0;
        if (Contagious) Symptoms *= 0.5;
    }

    internal double Advance(double delta, bool resting)
    {
        ColdImmunity = Math.Max(0, ColdImmunity - delta);
        FeverImmunity = Math.Max(0, FeverImmunity - delta);
        double rate = resting ? 1.5 : 1;
        double damage = Math.Min(delta, WoundInfection / rate);
        WoundInfection = Math.Max(0, WoundInfection - delta * rate);
        if (Active == Disease.None) return damage;

        double sick = Math.Max(0, delta - Incubation);
        Incubation = Math.Max(0, Incubation - delta);
        double duration = Symptoms / rate;
        damage += DamageRate * Math.Min(sick, duration);
        Symptoms = Math.Max(0, Symptoms - sick * rate);
        if (sick >= duration)
        {
            double protection = Math.Max(0, 3 * HumanLife.SecondsPerYear - (sick - duration));
            if (Active == Disease.Cold) ColdImmunity = protection;
            else FeverImmunity = protection;
            Active = Disease.None;
            Symptoms = 0;
        }
        return damage;
    }
}
