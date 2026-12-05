using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Race;

internal sealed class SlowCarAhead
{
    public const double SampleSeconds = 0.5, SlowKph = 60, StoppedKph = 8, MyLeastKph = 80;

    private readonly double[] _lastPct = new double[TelemetryFrame.MaxCars];
    private readonly double[] _speed = new double[TelemetryFrame.MaxCars];
    private readonly bool[] _known = new bool[TelemetryFrame.MaxCars];
    private double _lastTime = double.NaN;

    public int Car { get; private set; } = -1;
    public double Metres { get; private set; }
    public double Kph { get; private set; }

    public void Clear()
    {
        Array.Clear(_known);
        _lastTime = double.NaN;
        Car = -1;
    }

    public double? SpeedKph(int car) => (uint)car < TelemetryFrame.MaxCars && _known[car] ? _speed[car] : null;

    public static double Ahead(double myPct, double carPct)
    {
        double gap = carPct - myPct;
        if (gap < 0) gap += 1;
        return gap;
    }

    public static bool OnTrack(TrackSurface s, bool pitRoad) => !pitRoad && s is TrackSurface.OnTrack or TrackSurface.OffTrack;

    public void Update(TelemetryFrame f, double range)
    {
        if (f.SessionTime is not { } t || f.Session.TrackLengthKm is not > 0 || (uint)f.PlayerCarIdx >= TelemetryFrame.MaxCars)
        {
            Car = -1;
            return;
        }
        double length = f.Session.TrackLengthKm.Value * 1000;
        if (double.IsNaN(_lastTime) || t < _lastTime || t - _lastTime > 5)
        {
            for (int i = 0; i < TelemetryFrame.MaxCars; i++) _lastPct[i] = f.CarLapDistPct[i];
            Array.Clear(_known);
            _lastTime = t;
            Car = -1;
            return;
        }
        double dt = t - _lastTime;
        if (dt < SampleSeconds) return;
        _lastTime = t;
        for (int i = 0; i < TelemetryFrame.MaxCars; i++)
        {
            double now = f.CarLapDistPct[i], before = _lastPct[i];
            _lastPct[i] = now;
            if (now < 0 || before < 0 || !OnTrack(f.CarSurface[i], f.CarOnPitRoad[i]))
            {
                _known[i] = false;
                continue;
            }
            double moved = now - before;
            if (moved < -0.5) moved += 1;
            if (moved < 0 || moved > 0.5)
            {
                _known[i] = false;
                continue;
            }
            double kph = moved * length / dt * 3.6;
            _speed[i] = _known[i] ? _speed[i] * 0.4 + kph * 0.6 : kph;
            _known[i] = true;
        }
        int me = f.PlayerCarIdx;
        Car = -1;
        if (f.Speed is not { } mine || mine * 3.6 < MyLeastKph || range <= 0) return;
        double myPct = f.CarLapDistPct[me];
        if (myPct < 0) return;
        double nearest = double.MaxValue;
        for (int i = 0; i < TelemetryFrame.MaxCars; i++)
        {
            if (i == me || !_known[i] || _speed[i] >= SlowKph) continue;
            double metres = Ahead(myPct, f.CarLapDistPct[i]) * length;
            if (metres > range || metres >= nearest) continue;
            nearest = metres;
            Car = i;
            Metres = metres;
            Kph = _speed[i];
        }
    }
}
