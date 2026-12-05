using System.Drawing;
using Core.Config;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class WeatherWidget
{
    public const string RainTrendRow = "rainTrend", TrackGraphRow = "trackGraph";
    public const double RainSteadyBelow = 0.02;

    private (int Key, string Text) _rainTrend = (int.MinValue, ""), _sinceStart = (int.MinValue, "");
    private HudUnits _sinceUnits;

    internal static int RainTrendSign(double? perWindow) =>
        perWindow is not { } t || !double.IsFinite(t) ? 0 : t >= RainSteadyBelow ? 1 : t <= -RainSteadyBelow ? -1 : 0;

    private string RainTrendText(HudView v)
    {
        if (v.Frame.Precipitation is not { } now) return RaceFormat.Missing;
        var per = v.Race.Weather.RainPerWindow;
        int sign = RainTrendSign(per);
        if (per is null) return now > 0.005 ? "Raining" : "Dry";
        if (sign == 0) return now > 0.005 ? "Steady" : "Dry";
        int pct = (int)Math.Round(Math.Abs(per.Value) * 100);
        int key = sign * 1000 + pct;
        if (_rainTrend.Key == key) return _rainTrend.Text;
        string text = sign > 0 ? PooledText.Number("Heavier · +", pct, "%") : PooledText.Number("Easing · −", pct, "%");
        _rainTrend = (key, text);
        return text;
    }

    private static Color RainTrendColor(HudPainter p, HudView v) => RainTrendSign(v.Race.Weather.RainPerWindow) switch
    {
        > 0 => p.P.WarnText,
        < 0 => p.P.GoodText,
        _ => p.P.Muted,
    };

    private string TrackSinceStart(HudView v)
    {
        var history = v.Race.Weather.History;
        if (history.Count < 2) return RaceFormat.Missing;
        double change = history[^1].Track - history[0].Track;
        int key = (int)Math.Round(change * 10);
        if (_sinceStart.Key == key && _sinceUnits == v.TempUnits) return _sinceStart.Text;
        string text = PooledText.Concat(key < 0 ? "−" : "+", RaceFormat.TempDelta(Math.Abs(key / 10.0), v.TempUnits));
        _sinceStart = (key, text);
        _sinceUnits = v.TempUnits;
        return text;
    }

    private static void TrackSpark(HudPainter p, HudView v, RectangleF r)
    {
        var history = v.Race.Weather.History;
        if (r.Width < 16 || r.Height < 4) return;
        float d = p.Density;
        if (history.Count < 2)
        {
            p.Line(r.X, r.Y + r.Height / 2, r.Right, r.Y + r.Height / 2, HudPalette.Alpha(p.P.LineStrong, 90), 1);
            return;
        }
        double lo = double.MaxValue, hi = double.MinValue;
        for (int i = 0; i < history.Count; i++)
        {
            lo = Math.Min(lo, history[i].Track);
            hi = Math.Max(hi, history[i].Track);
        }
        if (hi - lo < 1) { double mid = (hi + lo) / 2; lo = mid - 0.5; hi = mid + 0.5; }
        double t0 = history[0].T, span = Math.Max(1, history[^1].T - t0);
        float X(int i) => r.X + (float)((history[i].T - t0) / span) * r.Width;
        float Y(int i) => r.Bottom - (float)((history[i].Track - lo) / (hi - lo)) * r.Height;
        var line = p.P.AccentText;
        for (int i = 1; i < history.Count; i++) p.Line(X(i - 1), Y(i - 1), X(i), Y(i), line, 1.5f * d);
        p.Dot(X(history.Count - 1), Y(history.Count - 1), 2.5f * d, p.P.Heading);
    }
}
