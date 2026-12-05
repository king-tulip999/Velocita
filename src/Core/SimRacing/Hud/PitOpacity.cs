using System.Globalization;
using Core.Config;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud;

internal static class PitOpacity
{
    public const string Key = "style.pitOpacity";
    public const int Min = 20, Max = 100, DefaultValue = 60;

    public static int? Of(HudWidgetConfig w) =>
        w.Options.TryGetValue(Key, out var raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? Math.Clamp(v, Min, Max) : null;

    public static string Text(int value) => Math.Clamp(value, Min, Max).ToString(CultureInfo.InvariantCulture);

    public static bool InPits(TelemetryFrame f) =>
        f.Status == SimStatus.Connected && !f.IsReplayPlaying && (f.IsInGarage || f.OnPitRoad || f.InPitStall);

    public static int For(HudWidgetConfig w, TelemetryFrame f) => InPits(f) && Of(w) is { } pits ? pits : w.Opacity;
}
