using System;

namespace Kinfield.Simulation;

public sealed class HitPoints(int maximum)
{
    private double _recoveryDelay;
    public int Maximum { get; } = maximum;
    public double Current { get; private set; } = maximum;
    public double Fraction => Current / Maximum;

    internal void Damage(double amount, bool combat = true)
    {
        if (amount <= 0 || Current == 0)
            return;
        Current = Math.Max(0, Current - amount);
        if (Current < 1e-8)
            Current = 0;
        if (combat)
            _recoveryDelay = 8;
    }

    internal void Recover(double delta, double rate)
    {
        double available = Math.Max(0, delta - _recoveryDelay);
        _recoveryDelay = Math.Max(0, _recoveryDelay - delta);
        if (Current > 0 && rate > 0)
            Current = Math.Min(Maximum, Current + available * rate);
    }
}
