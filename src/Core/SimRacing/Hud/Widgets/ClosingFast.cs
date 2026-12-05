using System.Drawing;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class ClosingFast
{
    public static readonly HudOption On = HudOption.Bool("closingFast", "Closing fast", false,
        "The car behind you that's catching you quickest gets amber bars at both ends of its row");

    public static readonly HudOption Rate = HudOption.Number("closingRate", "Gaining at least", 0.5, 0.1, 3, 0.1, Units.S,
        "A lap. Slower cars behind aren't marked");

    public static readonly HudOption[] Options = { On, Rate };

    private const double WrapShare = 0.45;

    private sealed class Memo
    {
        public TelemetryFrame? Frame;
        public long Sequence;
        public double Lap;
        public readonly double[] Gaps = new double[TelemetryFrame.MaxCars], Trends = new double[TelemetryFrame.MaxCars];
    }

    [ThreadStatic] private static Memo? _memo;

    public static int Car(HudPainter p, HudView v, ReadOnlySpan<int> shown)
    {
        if (v.Def.Option(On.Key) is null || !v.Options.Bool(On.Key)) return -1;
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if ((uint)me >= TelemetryFrame.MaxCars) return -1;
        var m = _memo ??= new Memo();
        if (!ReferenceEquals(m.Frame, f) || m.Sequence != f.Sequence)
        {
            m.Frame = f;
            m.Sequence = f.Sequence;
            m.Lap = FieldOrder.LapTimeOf(f, me) ?? 0;
            for (int car = 0; car < TelemetryFrame.MaxCars; car++)
            {
                m.Gaps[car] = double.NaN;
                m.Trends[car] = double.NaN;
                if (car == me || !f.CarActive(car) || f.CarOnPitRoad[car]) continue;
                if (FieldOrder.GapSeconds(f, me, car, v.Race.Profile) is not { } gap) continue;
                m.Gaps[car] = gap;
                if (v.Race.Gaps.Trend(car) is { } trend) m.Trends[car] = trend;
            }
        }
        if (m.Lap <= 0) return -1;
        int found = Pick(m.Gaps, m.Trends, m.Lap, v.Options.Number(Rate.Key), shown);
        return found < 0 && p.IsPreview ? Nearest(m.Gaps, m.Lap, shown) : found;
    }

    internal static int Pick(ReadOnlySpan<double> gaps, ReadOnlySpan<double> trends, double lap, double perLap, ReadOnlySpan<int> shown)
    {
        int best = -1;
        double fastest = -perLap / lap;
        foreach (int car in shown)
        {
            if ((uint)car >= (uint)gaps.Length) continue;
            double gap = gaps[car], trend = trends[car];
            if (double.IsNaN(gap) || double.IsNaN(trend) || gap >= 0 || -gap > lap * WrapShare) continue;
            if (trend <= fastest)
            {
                fastest = trend;
                best = car;
            }
        }
        return best;
    }

    private static int Nearest(ReadOnlySpan<double> gaps, double lap, ReadOnlySpan<int> shown)
    {
        int best = -1;
        double nearest = double.MaxValue;
        foreach (int car in shown)
            if ((uint)car < (uint)gaps.Length && gaps[car] < 0 && -gaps[car] < nearest && -gaps[car] <= lap * WrapShare)
            {
                nearest = -gaps[car];
                best = car;
            }
        return best;
    }

    public static void Under(HudPainter p, RectangleF row, bool dim)
    {
    }

    public static void Over(HudPainter p, RectangleF row, bool dim)
    {
        float w = MathF.Round(Math.Max(3, 4 * p.Density)), edge = Math.Max(1, p.Density);
        var ink = dim ? HudPalette.Alpha(p.P.Warn, 170) : p.P.Warn;
        var rim = HudPalette.Alpha(Color.Black, dim ? 90 : 160);
        foreach (float x in stackalloc float[] { row.X, row.Right - w })
        {
            var bar = new RectangleF(x, row.Y, w, row.Height);
            p.Fill(RectangleF.Inflate(bar, edge, 0), rim);
            p.Fill(bar, ink);
        }
    }
}
