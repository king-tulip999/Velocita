using Core.SessionStats;
using Core.SimRacing.Coach;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal readonly record struct ShiftBand(double Lo, double Mid, double Hi, int Count, double Land)
{
    public bool Known => Count > 0;
}

internal static class ShiftLearn
{
    public const int Fastest = 5, MaxGear = 10, Before = 6, After = 6, NeutralGap = 10;

    public static ShiftBand[] Learn(IReadOnlyList<(double[] Gear, double[] Rpm, double Time)> laps, int fastest = Fastest)
    {
        var order = new List<int>(laps.Count);
        for (int i = 0; i < laps.Count; i++)
            if (laps[i].Gear.Length > 1 && laps[i].Gear.Length == laps[i].Rpm.Length && double.IsFinite(laps[i].Time) && laps[i].Time > 0) order.Add(i);
        order.Sort((a, b) => laps[a].Time.CompareTo(laps[b].Time));
        var ups = new List<double>[MaxGear + 1];
        var lands = new List<double>[MaxGear + 1];
        for (int g = 0; g <= MaxGear; g++) { ups[g] = new List<double>(); lands[g] = new List<double>(); }
        for (int k = 0; k < Math.Min(fastest, order.Count); k++)
        {
            var (gear, rpm, _) = laps[order[k]];
            int last = -1, lastAt = -1;
            for (int i = 0; i < gear.Length; i++)
            {
                if (!double.IsFinite(gear[i])) continue;
                int g = (int)Math.Round(gear[i]);
                if (g < 1) continue;
                if (last >= 1 && g == last + 1 && i - lastAt <= NeutralGap && g <= MaxGear)
                {
                    double top = Peak(rpm, Math.Max(0, lastAt - Before), lastAt, true), low = Peak(rpm, i, Math.Min(rpm.Length - 1, i + After), false);
                    if (top > 0) ups[last].Add(top);
                    if (low > 0 && low < top) lands[g].Add(low);
                }
                last = g;
                lastAt = i;
            }
        }
        var bands = new ShiftBand[MaxGear + 1];
        for (int g = 1; g <= MaxGear; g++)
        {
            ups[g].Sort();
            lands[g].Sort();
            double land = lands[g].Count > 0 ? Quantile(lands[g], 0.5) : 0;
            bands[g] = ups[g].Count == 0 ? new ShiftBand(0, 0, 0, 0, land)
                : new ShiftBand(Quantile(ups[g], 0.25), Quantile(ups[g], 0.5), Quantile(ups[g], 0.75), ups[g].Count, land);
        }
        return bands;
    }

    private static double Peak(double[] rpm, int from, int to, bool highest)
    {
        double best = highest ? 0 : double.MaxValue;
        for (int i = from; i <= to; i++)
            if (double.IsFinite(rpm[i]) && rpm[i] > 0) best = highest ? Math.Max(best, rpm[i]) : Math.Min(best, rpm[i]);
        return best == double.MaxValue ? 0 : best;
    }

    internal static double Quantile(List<double> sorted, double q)
    {
        if (sorted.Count == 1) return sorted[0];
        double at = q * (sorted.Count - 1);
        int i = (int)Math.Floor(at);
        return i >= sorted.Count - 1 ? sorted[^1] : sorted[i] + (sorted[i + 1] - sorted[i]) * (at - i);
    }

    public static bool Lugging(double? rpm, int? gear, double? throttle, double land, double idle, double shift)
    {
        if (rpm is not { } r || gear is not { } g || g < 2 || throttle is not > 0.5) return false;
        double floor = land > 0 ? land * 0.92 : idle + (shift - idle) * 0.45;
        return r < floor;
    }
}

internal static class ShiftWindow
{
    private static object? _from;
    private static ShiftBand[] _bands = Array.Empty<ShiftBand>();
    private static ShiftBand[]? _sample;

    public static ShiftBand Of(HudView v, HudPainter p, int? gear)
    {
        if (gear is not { } g || g < 1) return default;
        var bands = Bands(v.Frame, p.IsPreview || v.Frame.Simulated);
        return g < bands.Length ? bands[g] : default;
    }

    private static ShiftBand[] Bands(TelemetryFrame f, bool sample)
    {
        if (sample) return _sample ??= Sample();
        var live = CoachLive.Shared;
        live.Update(f);
        if (live.Plan is not { } plan) return Array.Empty<ShiftBand>();
        if (ReferenceEquals(plan, _from)) return _bands;
        var laps = new List<(double[], double[], double)>(plan.Laps.Count);
        foreach (var lap in plan.Laps)
            if (lap[TraceChannel.Gear] is { } gear && lap[TraceChannel.Rpm] is { } rpm) laps.Add((gear, rpm, lap.LapTime));
        _bands = ShiftLearn.Learn(laps);
        _from = plan;
        return _bands;
    }

    private static ShiftBand[] Sample()
    {
        var demo = new DemoTelemetry();
        var frame = new TelemetryFrame();
        var laps = new List<(double[], double[], double)>();
        const double step = 0.05, span = 90;
        int n = (int)(span / step);
        for (int lap = 0; lap < 3; lap++)
        {
            var gear = new double[n];
            var rpm = new double[n];
            for (int i = 0; i < n; i++)
            {
                demo.FillAt(frame, 600 + lap * span + i * step);
                gear[i] = frame.Gear ?? 0;
                rpm[i] = frame.Rpm ?? 0;
            }
            laps.Add((gear, rpm, span + lap));
        }
        return ShiftLearn.Learn(laps);
    }
}

internal static class GhostLap
{
    private static LapTrace? _sample;

    public static LapTrace? Of(HudView v, HudPainter p)
    {
        var f = v.Frame;
        if (p.IsPreview || f.Simulated) return _sample ??= CoachSample.Laps.MinBy(l => l.LapTime);
        CoachLive.Shared.Update(f);
        return CoachLive.Shared.Plan?.Best;
    }
}
