using System;

namespace Kinfield.Simulation;

public sealed class HitPoints(int maximum)
{
    private double _recoveryDelay;
    public int Maximum { get; } = maximum;
    public double Current { get; private set; } = maximum;
    public double Fraction => Current / Maximum;

    // True only when protection against a fatal hit was consumed.
    internal bool Damage(double amount, bool combat = true, bool spareOnFatalHit = false)
    {
        if (amount <= 0 || Current == 0)
            return false;
        Current = Math.Max(0, Current - amount);
        if (combat)
            _recoveryDelay = 8;
        if (Current >= 1e-8)
            return false;
        Current = spareOnFatalHit ? 1 : 0;
        return spareOnFatalHit;
    }

    internal void Heal(double amount)
    {
        if (Current > 0 && amount > 0) Current = Math.Min(Maximum, Current + amount);
    }

    internal void Recover(double delta, double rate)
    {
        double available = Math.Max(0, delta - _recoveryDelay);
        _recoveryDelay = Math.Max(0, _recoveryDelay - delta);
        Heal(available * rate);
    }
}
