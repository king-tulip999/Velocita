using Core.SessionStats;
using Core.SimRacing.Coach;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud;

internal static class SpeedProfile
{
    public const int Bins = 400;
    public const double LeastSpreadMs = 1;

    public static float[]? Normalize(double[] speeds)
    {
        double low = double.MaxValue, high = double.MinValue;
        foreach (double s in speeds)
        {
            if (!double.IsFinite(s)) continue;
            low = Math.Min(low, s);
            high = Math.Max(high, s);
        }
        if (low > high || high - low < LeastSpreadMs) return null;
        var shares = new float[speeds.Length];
        double last = low;
        for (int i = 0; i < speeds.Length; i++)
        {
            double s = double.IsFinite(speeds[i]) ? speeds[i] : last;
            last = s;
            shares[i] = (float)((s - low) / (high - low));
        }
        return shares;
    }

    public static float[]? FromTrace(LapTrace lap, int bins = Bins)
    {
        if (lap.LengthM <= 0 || lap[TraceChannel.Speed] is null) return null;
        var speeds = new double[bins];
        for (int i = 0; i < bins; i++) speeds[i] = lap.At(TraceChannel.Speed, (i + 0.5) / bins * lap.LengthM) ?? double.NaN;
        return Normalize(speeds);
    }

    public static float[] FromBends(float[] bends, int bins = Bins)
    {
        int n = bends.Length;
        var raw = new double[bins];
        for (int i = 0; i < bins; i++) raw[i] = 70 * (n == 0 ? 1 : 1 - Math.Clamp(Math.Abs(FlatMapShape.At(bends, (i + 0.5) / bins)) * 1.6, 0, 0.92));
        var smooth = new double[bins];
        int reach = Math.Max(1, bins / 60);
        for (int i = 0; i < bins; i++)
        {
            double lowest = double.MaxValue;
            for (int k = -reach; k <= reach * 2; k++) lowest = Math.Min(lowest, raw[((i + k) % bins + bins) % bins]);
            smooth[i] = lowest;
        }
        for (int i = 0; i < bins; i++)
        {
            double sum = 0;
            for (int k = -reach; k <= reach; k++) sum += smooth[((i + k) % bins + bins) % bins];
            raw[i] = sum / (reach * 2 + 1);
        }
        return Normalize(raw) ?? new float[bins];
    }

    public static float At(float[] profile, double pct)
    {
        int n = profile.Length;
        if (n == 0) return 0;
        double f = (pct - Math.Floor(pct)) * n - 0.5;
        int i = (int)Math.Floor(f);
        double t = f - i;
        return (float)(profile[(i % n + n) % n] * (1 - t) + profile[((i + 1) % n + n) % n] * t);
    }
}

internal sealed class BestLapSpeed
{
    private object? _from;
    private float[]? _profile;

    public float[]? Get(HudPainter p, TelemetryFrame f, TrackMap? map)
    {
        if (p.IsPreview || f.Simulated)
        {
            if (map is null) return null;
            if (!ReferenceEquals(_from, map)) { _from = map; _profile = SpeedProfile.FromBends(FlatMapShape.Bends(map, f.Session.TrackLengthKm)); }
            return _profile;
        }
        var live = CoachLive.Shared;
        live.Update(f);
        if (live.Plan?.Best is not { } best) return null;
        if (!ReferenceEquals(_from, best)) { _from = best; _profile = SpeedProfile.FromTrace(best); }
        return _profile;
    }
}
