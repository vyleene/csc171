using System;

namespace Kinfield;

// Own the state of each long-lived random stream. This is the subtractive
// generator used by seeded Random, with no dependency on private runtime fields.
internal sealed class SimulationRandom : Random
{
    private readonly int[] _values = new int[56];
    private int _index;
    private int _offset = 21;

    internal SimulationRandom(int seed) : base(0)
    {
        int previous = 161803398 - (seed == int.MinValue ? int.MaxValue : Math.Abs(seed));
        _values[55] = previous;
        int next = 1;
        for (int i = 1; i < 55; i++)
        {
            int slot = i * 21 % 55;
            _values[slot] = next;
            next = Difference(previous, next);
            previous = _values[slot];
        }
        for (int pass = 0; pass < 4; pass++)
            for (int i = 1; i <= 55; i++)
                _values[i] = Difference(_values[i], _values[1 + (i + 30) % 55]);
    }

    private static int Difference(int a, int b)
    {
        int value = unchecked(a - b);
        return value < 0 ? value + int.MaxValue : value;
    }

    public override int Next()
    {
        _index = _index % 55 + 1;
        _offset = _offset % 55 + 1;
        int value = Difference(_values[_index], _values[_offset]);
        return _values[_index] = value == int.MaxValue ? value - 1 : value;
    }

    protected override double Sample() => Next() * (1.0 / int.MaxValue);
    public override double NextDouble() => Sample();
    public override int Next(int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxValue);
        return (int)(Sample() * maxValue);
    }
    public override int Next(int minValue, int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minValue, maxValue);
        long range = (long)maxValue - minValue;
        return (int)(minValue + (long)(Sample() * range));
    }
}
