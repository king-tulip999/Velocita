using Core.Config;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Race;

internal readonly record struct TireRanges(double? PressureMin, double? PressureMax, double? TempMin, double? TempMax)
{
    public bool Any => PressureMin is not null || PressureMax is not null || TempMin is not null || TempMax is not null;
}

internal static class TireRangeCheck
{
    private static readonly string[] Corners = { "LF", "RF", "LR", "RR" };

    public static TireRanges Of(HudAlertSetting? s) => s is null ? default
        : new TireRanges(Positive(s.PressureMin), Positive(s.PressureMax), Positive(s.TempMin), Positive(s.TempMax));

    private static double? Positive(double? v) => v is > 0 && double.IsFinite(v.Value) ? v : null;

    public static double? Hottest(TelemetryFrame f, int i) => Pick(Pick(Valid(f.TyreTempInner[i]), Valid(f.TyreTempMiddle[i]), true), Valid(f.TyreTempOuter[i]), true);

    public static double? Average(TelemetryFrame f, int i)
    {
        double sum = 0;
        int n = 0;
        if (Valid(f.TyreTempInner[i]) is { } a) { sum += a; n++; }
        if (Valid(f.TyreTempMiddle[i]) is { } b) { sum += b; n++; }
        if (Valid(f.TyreTempOuter[i]) is { } c) { sum += c; n++; }
        return n > 0 ? sum / n : null;
    }

    private static double? Valid(double? t) => t is { } x && double.IsFinite(x) && x > 0 ? x : null;

    private static double? Pick(double? a, double? b, bool most) => a is null ? b : b is null ? a : most ? Math.Max(a.Value, b.Value) : Math.Min(a.Value, b.Value);

    public static double Signature(TelemetryFrame f)
    {
        double sig = 0;
        for (int i = 0; i < 4; i++)
            sig = sig * 1.37 + (f.TyreColdPressure[i] ?? -1) + 3.1 * (f.TyreTempInner[i] ?? -1) + 5.3 * (f.TyreTempMiddle[i] ?? -1) + 7.7 * (f.TyreTempOuter[i] ?? -1);
        return sig;
    }

    public static string? Problem(TelemetryFrame f, TireRanges r, HudUnits units)
    {
        if (!r.Any) return null;
        var parts = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            if (f.TyreColdPressure[i] is { } kpa and > 0)
            {
                if (r.PressureMin is { } lo && kpa < lo) parts.Add($"{Corners[i]} {RaceFormat.Pressure(kpa, units)} low");
                else if (r.PressureMax is { } hi && kpa > hi) parts.Add($"{Corners[i]} {RaceFormat.Pressure(kpa, units)} high");
            }
            if (r.TempMax is { } hot && Hottest(f, i) is { } top && top > hot) parts.Add($"{Corners[i]} {RaceFormat.Temp(top, units)} hot");
            else if (r.TempMin is { } cold && Average(f, i) is { } avg && avg < cold) parts.Add($"{Corners[i]} {RaceFormat.Temp(avg, units)} cold");
        }
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }
}
