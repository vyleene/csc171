using System;

namespace Kinfield.Simulation;

public enum Injury { Healthy, Hurt, Wounded, Critical, Dead }

public sealed class HitPoints(int maximum)
{
    private double _recoveryDelay;
    public int Maximum { get; private set; } = maximum > 0 ? maximum : throw new ArgumentOutOfRangeException(nameof(maximum));
    public double Current { get; private set; } = maximum;
    public double Fraction => Current / Maximum;
    public double RecoveryDelay => _recoveryDelay;
    public Injury Condition => Fraction switch
    {
        <= 0 => Injury.Dead,
        <= 0.25 => Injury.Critical,
        <= 0.5 => Injury.Wounded,
        < 1 => Injury.Hurt,
        _ => Injury.Healthy,
    };

    // Gradual penalties avoid a sudden speed jump when crossing a health band.
    internal double Mobility => 1 - 0.30 * Math.Max(0, 1 - 2 * Fraction);
    internal bool SeriouslyInjured => Current > 0 && Current <= Maximum * 0.5;

    internal void Resize(int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (limit == Maximum) return;
        Current = Fraction * limit;
        Maximum = limit;
    }

    internal void Damage(double amount, bool combat = true)
    {
        if (!double.IsFinite(amount) || amount <= 0 || Current == 0)
            return;
        Current = Math.Max(0, Current - amount);
        if (Current < 1e-8) Current = 0;
        // A quarter-health blow interrupts healing for eight seconds. A smaller
        // follow-up hit cannot shorten an existing recovery lockout.
        if (Current == 0) _recoveryDelay = 0;
        else if (combat) _recoveryDelay = Math.Max(_recoveryDelay, Math.Min(12, 4 + 16 * amount / Maximum));
    }

    internal void Heal(double amount)
    {
        if (Current > 0 && amount > 0 && double.IsFinite(amount))
            Current = Math.Min(Maximum, Current + amount);
    }

    internal void Recover(double delta, double rate)
    {
        if (delta <= 0 || !double.IsFinite(delta) || Current == 0) return;
        double available = Math.Max(0, delta - _recoveryDelay);
        _recoveryDelay = Math.Max(0, _recoveryDelay - delta);
        Heal(available * rate);
    }
}
