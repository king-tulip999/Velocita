using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal enum MiniState : byte { Ahead, Running, Unknown, Best, Faster, Slower }

internal readonly record struct LiftSpot(int FirstPiece, int BrakePiece, int Length, double PerLapShare);

internal static class WidgetMath
{
    public const int MiniSectors = 24;
    public const double MinGapSpeed = 5;

    public static double? GapMetres(double? delta, double? speed) =>
        delta is { } d && double.IsFinite(d) && speed is { } s && double.IsFinite(s) && s >= MinGapSpeed ? d * s : null;

    public static (int From, int To, float Amount) Swing(DeltaTrace trace, bool loss)
    {
        int last = trace.Filled;
        int lowAt = -1, bestFrom = -1, bestTo = -1;
        float low = 0, best = 0;
        for (int i = 0; i <= last; i++)
        {
            float value = trace.Current(i);
            if (!float.IsFinite(value)) continue;
            if (!loss) value = -value;
            if (lowAt < 0 || value < low) { low = value; lowAt = i; continue; }
            if (value - low > best) { best = value - low; bestFrom = lowAt; bestTo = i; }
        }
        return (bestFrom, bestTo, best);
    }

    public static (int First, int Last) MiniBins(int block, int blocks = MiniSectors)
    {
        int first = block * DeltaTrace.Bins / blocks;
        int last = (block + 1) * DeltaTrace.Bins / blocks - 1;
        return (first, last);
    }

    public static float MiniGain(DeltaTrace trace, int block, int blocks = MiniSectors)
    {
        var (first, last) = MiniBins(block, blocks);
        if (trace.Filled < last) return float.NaN;
        float start = block == 0 ? 0 : Finite(trace, first - 1, -1);
        float end = Finite(trace, last, -1);
        return float.IsFinite(start) && float.IsFinite(end) ? end - start : float.NaN;
    }

    private static float Finite(DeltaTrace trace, int bin, int step)
    {
        for (int k = 0; k < 4 && bin >= 0 && bin < DeltaTrace.Bins; k++, bin += step)
            if (float.IsFinite(trace.Current(bin))) return trace.Current(bin);
        return float.NaN;
    }

    public static MiniState Mini(DeltaTrace toBest, DeltaTrace toOptimal, int block, int blocks = MiniSectors)
    {
        var (first, last) = MiniBins(block, blocks);
        if (toBest.Filled < first) return MiniState.Ahead;
        if (toBest.Filled < last) return MiniState.Running;
        float optimal = MiniGain(toOptimal, block, blocks);
        if (float.IsFinite(optimal) && optimal <= 0.0005f) return MiniState.Best;
        float best = MiniGain(toBest, block, blocks);
        if (!float.IsFinite(best)) return float.IsFinite(optimal) ? MiniState.Slower : MiniState.Unknown;
        return best < 0 ? MiniState.Faster : MiniState.Slower;
    }

    public static double Share(double value, double total) => total > 0 && double.IsFinite(value) ? Math.Clamp(value / total, 0, 1) : 0;

    public static (int Lit, int WindowFrom, int WindowTo) StintBlocks(double lapsOfFuel, double? windowOpensIn, int? stops, int blocks)
    {
        int lit = Math.Clamp((int)Math.Floor(lapsOfFuel + 1e-9), 0, blocks);
        if (stops is not > 0 || windowOpensIn is not { } opens) return (lit, -1, -1);
        int from = Math.Clamp((int)Math.Floor(opens), 0, blocks);
        int to = Math.Clamp(lit, from, blocks);
        return (lit, from, to);
    }

    public static double? SavedThisLap(IReadOnlyList<double> pieces, double pct, double? usedSoFar, double fromPct = 0)
    {
        if (usedSoFar is not { } used || !double.IsFinite(pct) || pct <= fromPct + 0.05 || pieces.Count == 0) return null;
        double expected = BurnZones.Between(pieces, fromPct, Math.Min(1, pct));
        return expected > 0 ? expected - used : null;
    }

    public static int LiftSpots(IReadOnlyList<double> fuel, IReadOnlyList<double> throttle, IReadOnlyList<double> brake, Span<LiftSpot> into)
    {
        int n = fuel.Count, found = 0;
        if (n == 0 || throttle.Count != n || brake.Count != n || into.Length == 0) return 0;
        double least = double.PositiveInfinity, total = 0;
        for (int i = 0; i < n; i++)
        {
            least = Math.Min(least, fuel[i]);
            total += fuel[i];
        }
        if (!(total > 0)) return 0;
        for (int b = 0; b < n; b++)
        {
            if (brake[b] < BurnZones.BrakingZone || brake[(b - 1 + n) % n] >= BurnZones.BrakingZone) continue;
            int len = 0;
            double run = 0;
            for (int k = 1; k < n; k++)
            {
                int i = (b - k + n) % n;
                if (!BurnZones.Straight(throttle[i], brake[i])) break;
                len++;
                run += fuel[i] - least;
            }
            if (len == 0 || !(run > 0)) continue;
            var spot = new LiftSpot((b - len + n) % n, b, len, run / len / total);
            int at = found;
            while (at > 0 && into[at - 1].PerLapShare < spot.PerLapShare) at--;
            if (at >= into.Length) continue;
            for (int m = Math.Min(found, into.Length - 1); m > at; m--) into[m] = into[m - 1];
            into[at] = spot;
            if (found < into.Length) found++;
        }
        return found;
    }

    public static (double Q1, double Median, double Q3) Quartiles(ReadOnlySpan<double> sorted) =>
        (LapSpread.Percentile(sorted, 0.25), LapSpread.Percentile(sorted, 0.5), LapSpread.Percentile(sorted, 0.75));

    public static double RingSweep(double? delta, double range) =>
        delta is { } d && double.IsFinite(d) && range > 0 ? Math.Clamp(Math.Abs(d) / range, 0, 1) * 360 : 0;

    public static double PowerShare(double watts, double scale) => scale > 0 && double.IsFinite(watts) ? Math.Clamp(watts / scale, -1, 1) : 0;
}
