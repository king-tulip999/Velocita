namespace Core.SimRacing.Hud.Widgets;

internal sealed class Glide
{
    private const double Forget = 0.5, Settled = 0.25;
    private readonly double[] _value, _seen;
    private readonly double _rate;
    private double _movedAt = double.NegativeInfinity;

    public Glide(int size, double rate)
    {
        _value = new double[size];
        _seen = new double[size];
        Array.Fill(_seen, double.NegativeInfinity);
        _rate = rate;
    }

    public bool Busy => RowMotion.Clock - _movedAt < 0.1;

    public float To(int slot, double target, bool still)
    {
        if ((uint)slot >= (uint)_value.Length) return (float)target;
        double now = RowMotion.Clock, dt = now - _seen[slot];
        _seen[slot] = now;
        if (still || dt > Forget || dt < 0)
        {
            _value[slot] = target;
            return (float)target;
        }
        _value[slot] += (target - _value[slot]) * (1 - Math.Exp(-dt * _rate));
        if (Math.Abs(target - _value[slot]) > Settled) _movedAt = now;
        return (float)_value[slot];
    }
}
