using Core.SimRacing.FuelEngine;

namespace Core.SimRacing.Race;

internal enum FuelTone { Good, Warn, Danger }

internal static class FuelStintMath
{
    public const double TrendShare = 0.01;

    public static double? Trend(IReadOnlyList<FuelLapSample> laps, double? average, int recent)
    {
        if (average is not > 0 || recent < 1) return null;
        double sum = 0;
        int n = 0;
        for (int i = laps.Count - 1; i >= 0 && n < recent; i--)
            if (laps[i].IsEligible) { sum += laps[i].FuelUsedLiters; n++; }
        if (n < Math.Min(2, recent)) return null;
        return sum / n - average.Value;
    }

    public static int Direction(double? trend, double? average) =>
        trend is not { } t || average is not > 0 ? 0 : t > average.Value * TrendShare ? 1 : t < -average.Value * TrendShare ? -1 : 0;

    public static (int Earliest, int Latest)? Window(int lap, FuelPlan? plan)
    {
        if (plan is not { Stops: > 0, WindowOpensIn: { } opens }) return null;
        int earliest = lap + (int)Math.Ceiling(Math.Max(0, opens) - 1e-9);
        int latest = lap + (int)Math.Floor(plan.LapsOfFuel + 1e-9);
        return (earliest, Math.Max(lap, latest));
    }

    public static FuelTone BarTone(double? lapsOfFuel, double amberBelow, double redBelow)
    {
        if (lapsOfFuel is not { } laps) return FuelTone.Good;
        if (laps < Math.Min(redBelow, amberBelow)) return FuelTone.Danger;
        return laps < amberBelow ? FuelTone.Warn : FuelTone.Good;
    }
}
