using System.Drawing;
using System.Globalization;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class SkyMath
{
    public const double SteadyBelow = 0.3;

    public static int TrendSign(double? perWindow) =>
        perWindow is not { } t || !double.IsFinite(t) ? 0 : t >= SteadyBelow ? 1 : t <= -SteadyBelow ? -1 : 0;

}

internal sealed partial class WeatherWidget
{
    public const string ChipsLook = "chips";
    private static readonly string[] ChipParts = { "air", "track", "wind", "humidity", "wet" };
    private readonly float[] _chipW = new float[5];
    private readonly string[] _chipValue = new string[5];
    private readonly PointF[] _trend = new PointF[3];

    internal void TrendArrow(HudPainter p, float x, float cy, float size, double? perWindow)
    {
        int sign = SkyMath.TrendSign(perWindow);
        if (perWindow is null) return;
        var c = sign > 0 ? p.P.WarnText : sign < 0 ? p.P.ClutchInput : p.P.Muted;
        float h = size / 2;
        if (sign == 0)
        {
            _trend[0] = new PointF(x + size, cy);
            _trend[1] = new PointF(x + size * 0.35f, cy - h * 0.8f);
            _trend[2] = new PointF(x + size * 0.35f, cy + h * 0.8f);
            p.Line(x, cy, x + size * 0.5f, cy, c, Math.Max(1.5f, size * 0.18f));
        }
        else
        {
            float tip = cy - sign * h, back = cy + sign * h * 0.1f;
            _trend[0] = new PointF(x + h, tip);
            _trend[1] = new PointF(x, back);
            _trend[2] = new PointF(x + size, back);
            p.Line(x + h, back, x + h, cy + sign * h, c, Math.Max(1.5f, size * 0.2f));
        }
        p.G.FillPolygon(p.Brush(c), _trend);
    }

    private static float TrendRoom(HudPainter p, HudView v) => v.Options.Bool("trendArrow") && v.Race.Weather.TrackPerWindow is not null ? 14 * p.Density : 0;

    private void DrawChips(HudPainter p, HudView v, Func<double?, string> temp)
    {
        var f = v.Frame;
        float d = p.Density;
        var font = p.SmallBold;
        float chipH = p.PillHeight, pad = 8 * d, icon = 12 * d, gap = 6 * d;
        float rowH = chipH + 12 * d;
        var bounds = new RectangleF(p.Bounds.X, p.Bounds.Y, p.Bounds.Width, Math.Min(p.Bounds.Height, rowH));
        p.Panel(bounds);
        _chipValue[0] = temp(_air);
        _chipValue[1] = temp(_track);
        _chipValue[2] = _windSpeed is { } ws ? PooledText.Number("", RaceFormat.SpeedValue(ws, v.PlainSpeedUnits), "0", CultureInfo.InvariantCulture, PooledText.Concat(" ", RaceFormat.SpeedUnit(v.PlainSpeedUnits))) : RaceFormat.Missing;
        _chipValue[3] = _humidity is { } h ? PooledText.Number("", h * 100, "0", CultureInfo.InvariantCulture, "%") : RaceFormat.Missing;
        _chipValue[4] = f.TrackWetness is null ? RaceFormat.Missing : f.DeclaredWet == true && f.TrackWetness <= 1 ? "Declared wet" : v.Options.Bool("wetLevel") && f.TrackWetness > 1 ? PooledText.Concat("Wet ", RaceFormat.WetLevel(f.TrackWetness)) : RaceFormat.Wetness(f.TrackWetness);
        float total = 0;
        for (int i = 0; i < 5; i++)
        {
            _chipW[i] = pad + icon + 5 * d + p.Measure(p.LabelText(ChipLabel(i)), p.Label) + 5 * d + p.Measure(_chipValue[i], font) + pad + (i == 1 ? TrendRoom(p, v) : 0);
            total += _chipW[i] + gap;
        }
        p.NeedWidth(total + 12 * d);
        p.Need(Math.Max(bounds.Width, total + 12 * d), rowH);
        var area = bounds.Inflated(-6 * d, -6 * d);
        var order = v.Options.Arranged("weather.chips", ChipParts);
        Span<float> sizes = stackalloc float[5];
        float used = 0;
        for (int n = 0; n < order.Count; n++)
        {
            int i = order[n];
            bool fits = used + _chipW[i] <= area.Width + 0.5f;
            sizes[i] = fits ? _chipW[i] : -1;
            if (fits) used += _chipW[i] + gap;
            else p.Overflow?.Add(("chips", ChipParts[i]));
        }
        Span<RectangleF> boxes = stackalloc RectangleF[5];
        p.Arrange(v, "weather.chips", area, true, gap, ChipParts, sizes, boxes);
        for (int i = 0; i < 5; i++)
        {
            if (sizes[i] < 0) continue;
            var chip = new RectangleF(boxes[i].X, area.Y + (area.Height - chipH) / 2, boxes[i].Width, chipH);
            var tint = ChipTint(p, f, i);
            p.Fill(chip, p.Raised(p.P.Dark ? 0.07 : 0.04), p.Terminal ? 0 : chipH / 2);
            p.Fill(chip, HudPalette.Alpha(tint, i == 1 ? ChipGlow(p, v) : 30), p.Terminal ? 0 : chipH / 2);
            float cx = chip.X + pad + icon / 2, cy = chip.Y + chipH / 2;
            if (LineIcons(v)) LineChipIcon(p, v, i, cx, cy, icon, tint);
            else ChipIcon(p, v, i, cx, cy, icon, tint);
            float x = chip.X + pad + icon + 5 * d;
            string label = p.LabelText(ChipLabel(i));
            float lw = p.Measure(label, p.Label) + 2;
            p.Text(label, p.Label, p.LabelColor, new RectangleF(x, chip.Y, lw, chipH), HAlign.Left, VAlign.Center, false);
            x += lw + 3 * d;
            float vw = p.Measure(_chipValue[i], font) + 2;
            var ink = i == 4 && f.TrackWetness is not null ? f.TrackWetness > 1 || f.DeclaredWet == true ? p.P.WarnText : p.P.GoodText : p.P.Heading;
            p.Text(_chipValue[i], font, ink, new RectangleF(x, chip.Y, vw, chipH), HAlign.Left, VAlign.Center, false);
            if (i == 1 && TrendRoom(p, v) > 0) TrendArrow(p, x + vw + 3 * d, cy, 9 * d, v.Race.Weather.TrackPerWindow);
        }
    }

    private static int ChipGlow(HudPainter p, HudView v)
    {
        if (!p.IsPreview || !v.Frame.Simulated || p.ReducedMotion) return 30;
        double phase = 2 * Math.PI * (v.Now % DriftPeriod) / DriftPeriod;
        return 30 + (int)Math.Round(40 * (0.5 + 0.5 * Math.Sin(phase + 0.8)) / 4) * 4;
    }

    private static string ChipLabel(int i) => i switch { 0 => "Air", 1 => "Track", 2 => "Wind", 3 => "Humidity", _ => "Surface" };

    private static Color ChipTint(HudPainter p, TelemetryFrame f, int i) => i switch
    {
        0 => p.P.Lapped,
        1 => p.P.Warn,
        2 => p.P.Slate,
        3 => p.P.ClutchInput,
        _ => f.TrackWetness is > 1 || f.DeclaredWet == true ? p.P.Warn : p.P.Good,
    };

    private static void ChipIcon(HudPainter p, HudView v, int i, float cx, float cy, float size, Color tint)
    {
        var f = v.Frame;
        float d = p.Density, h = size / 2;
        switch (i)
        {
            case 0:
                p.Dot(cx, cy, h * 0.7f, tint);
                break;
            case 1:
                p.Fill(new RectangleF(cx - h * 0.8f, cy - h * 0.25f, h * 1.6f, h * 0.5f), tint);
                break;
            case 2:
                if (f.WindDir is { } from)
                {
                    double heading = v.Options.Bool("turn") && f.YawNorth is { } yaw ? yaw : 0;
                    double toward = from + Math.PI;
                    p.Pointer(cx, cy, size * 0.95f, toward - heading, WindArrow.ColorOf(p, WindArrow.Relation(f.WindSpeed, toward, heading), "headtail"));
                }
                else p.Dot(cx, cy, h * 0.5f, p.P.Muted);
                break;
            case 3:
                p.Dot(cx, cy + h * 0.25f, h * 0.55f, tint);
                p.Line(cx - h * 0.45f, cy, cx, cy - h * 0.8f, tint, Math.Max(1.5f, d * 1.5f));
                p.Line(cx + h * 0.45f, cy, cx, cy - h * 0.8f, tint, Math.Max(1.5f, d * 1.5f));
                break;
            default:
                float w = size * 0.9f;
                p.Fill(new RectangleF(cx - w / 2, cy - h * 0.15f, w, h * 0.55f), HudPalette.Alpha(tint, 200));
                if (f.TrackWetness is > 1) p.Fill(new RectangleF(cx - w / 2, cy - h * 0.15f, w, h * 0.2f), HudPalette.Alpha(p.P.ClutchInput, 220));
                break;
        }
    }
}
