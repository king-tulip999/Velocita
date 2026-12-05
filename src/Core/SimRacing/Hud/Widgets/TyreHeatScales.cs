using System.Drawing;

namespace Core.SimRacing.Hud.Widgets;

internal static class TyreHeat
{
    public const string ColdHot = "coldhot", One = "one", Fire = "heat";

    public static double Share(double celsius, int low, int high)
    {
        double from = low - 15, to = high + 10;
        return Math.Clamp((celsius - from) / Math.Max(1, to - from), 0, 1);
    }

    public static Color Of(HudPalette p, double? celsius, int low, int high, string scale, Color tint)
    {
        if (scale != One && scale != Fire || celsius is not { } t || !double.IsFinite(t)) return TyresWidget.Heat(p, celsius, low, high);
        double s = Share(t, low, high);
        if (scale == One) return HudPalette.Mix(HudPalette.Mix(p.Surface, tint, 0.16), tint, s);
        var ember = HudPalette.Mix(p.Bg, p.Danger, 0.4);
        if (s < 0.45) return HudPalette.Mix(ember, p.Danger, s / 0.45);
        if (s < 0.8) return HudPalette.Mix(p.Danger, p.Warn, (s - 0.45) / 0.35);
        return HudPalette.Mix(p.Warn, HudPalette.Mix(p.Warn, p.Heading, 0.7), (s - 0.8) / 0.2);
    }
}

internal static class TyreTargets
{
    public static double? Off(double? kpa, int low, int high)
    {
        if (kpa is not { } k || !double.IsFinite(k) || k <= 0) return null;
        if (low > high) (low, high) = (high, low);
        return k < low - 0.05 ? low - k : k > high + 0.05 ? k - high : 0;
    }

    public static int Tone(double? kpa, int low, int high, int redPast)
    {
        if (Off(kpa, low, high) is not { } off) return -1;
        if (off <= 0) return 0;
        return redPast > 0 && off > redPast ? 2 : 1;
    }
}

internal sealed partial class TyresWidget
{
    public const string WearBars = "bars", PaintPick = "pick", PaintOwn = "paint";

    private string _scale = TyreHeat.ColdHot;
    private Color _tint;
    private bool _wearBars;
    private List<string>? _paintFrom;
    private Color? _paint1, _paint2;

    private void Prepare(HudPainter p, HudView v)
    {
        _scale = v.Options.Choice("tempScale");
        _tint = !p.P.Night && v.Options.ColorOf("tempColor") is { } own ? own : p.P.Accent;
        _wearBars = v.Options.Choice("wearShow") == WearBars;
        if (!ReferenceEquals(_paintFrom, v.Config.PaintColors))
        {
            _paintFrom = v.Config.PaintColors;
            _paint1 = _paintFrom is { Count: > 0 } a ? PaintColors.Parse(a[0]) : null;
            _paint2 = _paintFrom is { Count: > 1 } b ? PaintColors.Parse(b[1]) : null;
        }
    }

    private Color HeatOf(HudPalette p, double? celsius, int low, int high) => TyreHeat.Of(p, celsius, low, high, _scale, _tint);

    private static (int Low, int High) Target(HudView v, int tire) =>
        tire >= 2 && v.Options.Bool("rearWindow") ? (v.Options.Int("rearLow"), v.Options.Int("rearHigh")) : (v.Options.Int("windowLow"), v.Options.Int("windowHigh"));

    private static Color TargetInk(HudPainter p, HudView v, int tire, double? kpa)
    {
        if (!v.Options.Bool("window")) return p.P.Heading;
        var (low, high) = Target(v, tire);
        return TyreTargets.Tone(kpa, low, high, v.Options.Int("windowFar")) switch
        {
            0 => p.P.GoodText,
            1 => p.P.WarnText,
            2 => p.P.DangerText,
            _ => p.P.Heading,
        };
    }

    private static void WearCells(HudPainter p, RectangleF r, double? left)
    {
        const int cells = 6;
        float d = p.Density, gap = 2 * d, w = (r.Width - gap * (cells - 1)) / cells, h = Math.Min(r.Height, 9 * d);
        if (w < 2 * d) return;
        float y = r.Y + (r.Height - h) / 2;
        int lit = left is { } l ? (int)Math.Round(Math.Clamp(l, 0, 1) * cells) : 0;
        var on = left is { } wl ? WearBase(p, wl) : p.P.Muted;
        for (int c = 0; c < cells; c++)
            p.Fill(new RectangleF(r.X + c * (w + gap), y, w, h), c < lit ? on : HudPalette.Alpha(p.P.Text, 34), p.Terminal ? 0 : p.CornerRadius(1.5f));
    }

    private bool ThreeTemps(HudPainter p, HudView v, RectangleF r, bool right)
    {
        float d = p.Density, gap = 2 * d;
        var font = p.Font(12f, true);
        float cw = Math.Min(32 * d, (r.Width - gap * 2 - 2 * d) / 3);
        if (cw < 20 * d) return false;
        int low = v.Options.Int("low"), high = v.Options.Int("high");
        float h = Math.Min(r.Height - 2 * d, p.LineHeight(font) + 4 * d);
        float x = right ? r.X : r.Right - cw * 3 - gap * 2, y = r.Y + (r.Height - h) / 2;
        for (int k = 0; k < 3; k++)
        {
            var cell = new RectangleF(x + k * (cw + gap), y, cw, h);
            var heat = HeatOf(p.P, _temps[k], low, high);
            p.Fill(cell, heat, p.CornerRadius(3));
            p.Text(TempNumber(_temps[k], v.TempUnits), font, HudPalette.On(heat), cell, HAlign.Center, VAlign.Center, false);
        }
        return true;
    }

    private (Color? Body, Color? Roof) CarPaint(HudPainter p, HudView v)
    {
        if (p.P.Night) return (null, null);
        return v.Options.Choice("carPaint") switch
        {
            PaintPick => (v.Options.ColorOf("carColor"), null),
            PaintOwn => (_paint1, _paint2),
            _ => (null, null),
        };
    }
}
