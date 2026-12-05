using System.Drawing;
using System.Globalization;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal readonly record struct TachInput(double? Rpm, double Min, double Max, double First, double Shift, double Blink, double Red,
    bool Limiter, double Now, string? Gear, Color GearInk, string? Speed, string? SpeedUnit, string Lights, ShiftBand Band, bool Lugging, bool Steady = false, RpmStyle? Style = null);

internal sealed class TachScratch : IDisposable
{
    public void Dispose() => Path.Dispose();

    public readonly PointF[] Tri = new PointF[3];
    public readonly PointF[] Poly = new PointF[8];
    public readonly PointF[] Wave = new PointF[9];
    public readonly System.Drawing.Drawing2D.GraphicsPath Path = new();
}

internal static class Tach
{
    public const string Dial = "dial", Arc = "arc", Strip = "strip", Center = "center", Horseshoe = "horseshoe", Vertical = "vertical",
        Digital = "digital", HalfMoon = "halfmoon", Analog = "analog", Dots = "dots", Curved = "curved", Arrows = "arrows";
    public const string Classic = "classic", Gt = "gt", F1 = "f1", Single = "single", Rainbow = "rainbow";
    private const double FlashHz = 10;

    public static readonly HudChoice[] Looks =
    {
        new(Arc, "Arc tach", "A 270° dial with a colored sweep, redline band and pointer, gear in the middle"),
        new(Strip, "LED shift strip", "15 lights across the top that turn green, amber, red, then all flash at the shift point"),
        new(Center, "Center-in lights", "Lights fill from both ends and meet in the middle at the shift point"),
        new(Horseshoe, "Horseshoe segments", "Thick separate segments in a horseshoe around the gear"),
        new(Vertical, "Vertical tach", "A tall bar with tick marks and the gear beside it, for narrow spaces"),
        new(Digital, "Big digital RPM", "The RPM as a big number with a thin bar under it; the whole box flashes at the shift point"),
        new(HalfMoon, "Half-moon tach", "A half circle with fine ticks across the top and the numbers below"),
        new(Analog, "Classic analog", "A light face with dark numbers and an orange needle"),
        new(Dots, "Dot ring", "Dots around the gear light one by one as the RPM climbs"),
        new(Curved, "Curved bar", "A bar that bends along a wide curve over the gear"),
        new(Arrows, "Gear with arrows", "A big gear with an up arrow at the shift point and a down arrow when the RPM is too low"),
    };

    public static readonly HudChoice[] LightSets =
    {
        new(Classic, "Green, amber, red", "Blue at the limiter"),
        new(Gt, "GT", "Green and red, all blue at the shift point"),
        new(F1, "Formula", "Green, red and purple"),
        new(Single, "One color", "Every light in the accent color"),
        new(Rainbow, "Rainbow", "Blue through green, yellow, orange and red to purple"),
        RpmOptions.OwnSets[0], RpmOptions.OwnSets[1], RpmOptions.OwnSets[2],
    };

    private static readonly string[] Numbers = Enumerable.Range(0, 41).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray();

    public static bool IsLook(string id)
    {
        foreach (var c in Looks) if (c.Id == id) return true;
        return false;
    }

    public static float Aspect(string look) => look switch
    {
        Strip or Center => 1.7f,
        Curved => 1.5f,
        Digital or HalfMoon => 1.45f,
        Vertical => 0.72f,
        _ => 1f,
    };

    public static double Frac(in TachInput t, double rpm) => t.Max > t.Min ? Math.Clamp((rpm - t.Min) / (t.Max - t.Min), 0, 1) : 0;

    private static bool AtShift(in TachInput t) => t.Rpm is { } r && r >= t.Shift;

    private static bool On(HudPainter p, in TachInput t) => t.Steady || p.NoFlash || ((long)Math.Floor(t.Now * FlashHz * 2) & 1) == 0;

    private static Color Off(HudPainter p) => HudPalette.Alpha(p.P.Muted, 42);

    public static Color BandInk(HudPainter p) => p.P.Night ? p.P.Heading : p.P.Fastest;

    private static Color RedInk(HudPainter p, in TachInput t) => t.Style?.RedInk(p) ?? p.P.Danger;

    private static bool Glows(HudPainter p) => p.P.Dark && !p.ReducedGlow && !p.Terminal;

    public static Color LightColor(HudPainter p, string set, double pos, RpmStyle? style = null)
    {
        pos = Math.Clamp(pos, 0, 1);
        if (style is not null && style.Own(p, pos) is { } own) return own;
        if (p.P.Night && set is Gt or F1 or Rainbow) return HudPalette.Mix(p.P.Muted, p.P.Heading, pos);
        switch (set)
        {
            case Gt: return pos < 0.5 ? p.P.Good : p.P.Danger;
            case F1: return pos < 1 / 3.0 ? p.P.Good : pos < 2 / 3.0 ? p.P.Danger : BandInk(p);
            case Single: return p.P.Accent;
            case Rainbow:
            {
                double at = Math.Round(pos * 12) / 12 * 5;
                int i = Math.Min(4, (int)at);
                return HudPalette.Mix(RainbowStop(p, i), RainbowStop(p, i + 1), at - i);
            }
            default: return pos < 5 / 12.0 ? p.P.Good : pos < 9 / 12.0 ? p.P.Warn : p.P.Danger;
        }
    }

    private static Color RainbowStop(HudPainter p, int i) => i switch { 0 => p.P.Attack, 1 => p.P.Good, 2 => p.P.Warn, 3 => p.P.Defend, 4 => p.P.Danger, _ => BandInk(p) };

    public static Color ShiftColor(HudPainter p, string set, RpmStyle? style = null) => style?.Blink is { } blink ? blink : p.P.Night ? p.P.Heading : set switch
    {
        F1 or Rainbow => p.P.Fastest,
        Single => p.P.Heading,
        _ => p.P.Attack,
    };

    public static Color SweepColor(HudPainter p, in TachInput t, double rpm)
    {
        if (rpm < t.First) return HudPalette.Mix(p.P.Heading, p.P.Muted, 0.3);
        if (rpm >= t.Shift) return t.Lights == Classic && t.Style?.Blink is null ? p.P.Danger : ShiftColor(p, t.Lights, t.Style);
        return LightColor(p, t.Lights, t.Shift > t.First ? (rpm - t.First) / (t.Shift - t.First) : 1, t.Style);
    }

    public static int CenterLit(double? rpm, double first, double shift, int perSide) => InputsWidget.LitLights(rpm, first, shift, perSide);

    public static TachInput ForElement(HudView v, HudPainter p, double? rpm, string lights, bool window, bool gear, bool speed, bool steady = false, RpmStyle? style = null, Color? gearInk = null)
    {
        var f = v.Frame;
        var s = f.Session;
        double max = Math.Max(s.RedlineRpm ?? 0, Math.Max(s.BlinkRpm ?? 0, s.ShiftRpm ?? 0));
        if (max <= 0) max = 8000;
        double min = s.IdleRpm is { } idle && idle < max * 0.6 ? idle : 0;
        double shift = Math.Min(s.ShiftRpm ?? max * 0.95, max), blink = Math.Min(s.BlinkRpm ?? max, max);
        double red = s.RedlineRpm is { } rl ? Math.Min(blink, rl) : blink;
        double first = s.ShiftLightFirstRpm is { } fl && fl < shift ? fl : shift * 0.75;
        if (style is not null) red = style.RedLine(red, first, shift);
        bool limiter = rpm >= blink;
        var band = window || gear ? ShiftWindow.Of(v, p, f.Gear) : default;
        string? speedText = null, unit = null;
        if (speed)
        {
            var src = HudElements.Source("speed");
            speedText = HudElements.Text(src, v, src.Get(v));
            unit = src.Unit!(v);
        }
        bool lugging = ShiftLearn.Lugging(rpm, f.Gear, f.Throttle, band.Land, min, shift);
        return new TachInput(rpm, min, max, first, shift, blink, red, limiter, v.Now, gear ? InputsWidget.GearText(f.Gear) : null,
            limiter ? p.P.Danger : gearInk ?? p.P.Heading, speedText, unit, lights, window ? band : default, lugging, steady, style);
    }

    public static void Draw(HudPainter p, TachScratch s, string look, RectangleF area, in TachInput t)
    {
        float aspect = Aspect(look);
        float u = Math.Max(0.05f, Math.Min(area.Height / 96f, area.Width / (96f * aspect)));
        var r = new RectangleF(area.X + (area.Width - 96 * u * aspect) / 2, area.Y + (area.Height - 96 * u) / 2, 96 * u * aspect, 96 * u);
        switch (look)
        {
            case Arc: DrawArc(p, r, u, t); break;
            case Strip: DrawLeds(p, r, u, t, false, true); break;
            case Center: DrawLeds(p, r, u, t, true, true); break;
            case Horseshoe: DrawHorseshoe(p, r, u, t); break;
            case Vertical: DrawVertical(p, r, u, t); break;
            case Digital: DrawDigital(p, r, u, t); break;
            case HalfMoon: DrawHalfMoon(p, r, u, t); break;
            case Analog: DrawAnalog(p, r, u, t); break;
            case Dots: DrawDots(p, r, u, t); break;
            case Curved: DrawCurved(p, r, u, t, true); break;
            case Arrows: DrawArrows(p, s, r, u, t); break;
        }
    }

    public static void Curve(HudPainter p, Pen pen, RectangleF r, float start, float sweep)
    {
        if (r.Width < 1 || r.Height < 1 || Math.Abs(sweep) < 0.05f || !float.IsFinite(sweep)) return;
        p.G.DrawArc(pen, r, start, sweep);
    }

    private static (float Cx, float Cy, float R) Round(RectangleF r) => (r.X + r.Width / 2, r.Y + r.Height / 2, Math.Min(r.Width, r.Height) / 2);

    private static RectangleF Circle(float cx, float cy, float radius) => new(cx - radius, cy - radius, radius * 2, radius * 2);

    private static float Angle(in TachInput t, double rpm, float start, float span) => start + span * (float)Frac(t, rpm);

    private static PointF Polar(float cx, float cy, float radius, double deg) => new(cx + radius * (float)Math.Cos(deg * Math.PI / 180), cy + radius * (float)Math.Sin(deg * Math.PI / 180));

    private static double Step(in TachInput t) => t.Max - t.Min > 12000 ? 2000 : 1000;

    private static void Face(HudPainter p, float cx, float cy, float radius)
    {
        p.Dot(cx, cy, radius, p.Solid(p.Sunken(0.35), 200));
        p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.LineStrong, 120), 1), Circle(cx, cy, radius - 0.5f));
    }

    private static void Sweep(HudPainter p, RectangleF ring, float width, float start, float span, in TachInput t)
    {
        if (t.Rpm is not { } rpm) return;
        double f = Frac(t, rpm);
        if (f < 0.004) return;
        bool flash = AtShift(t), lit = On(p, t);
        if (Glows(p)) Tach.Curve(p, p.FlatPen(HudPalette.Alpha(SweepColor(p, t, rpm), 60), width + 4), ring, start, span * (float)f);
        const int pieces = 40;
        for (int k = 0; k < pieces; k++)
        {
            double a = (double)k / pieces, b = (double)(k + 1) / pieces;
            if (a >= f) break;
            double mid = t.Min + (a + Math.Min(b, f)) / 2 * (t.Max - t.Min);
            var c = flash ? lit ? ShiftColor(p, t.Lights, t.Style) : SweepColor(p, t, mid) : SweepColor(p, t, mid);
            Tach.Curve(p, p.FlatPen(c, width), ring, start + span * (float)a, span * (float)(Math.Min(b, f) - a) + (b < f ? 0.6f : 0));
        }
    }

    private static void Band(HudPainter p, RectangleF ring, float width, float start, float span, in TachInput t)
    {
        if (!t.Band.Known) return;
        float a = Angle(t, t.Band.Lo, start, span), b = Angle(t, t.Band.Hi, start, span);
        if (b - a < 5) { float m = (a + b) / 2; a = m - 2.5f; b = m + 2.5f; }
        Tach.Curve(p, p.FlatPen(BandInk(p), width), ring, a, b - a);
    }

    private static int TickEvery(in TachInput t) => t.Style?.Ticks ?? -1;

    private static double TickSmall(in TachInput t, double auto) => TickEvery(t) > 0 ? TickEvery(t) : auto;

    private static float TickScale(in TachInput t) => t.Style?.TickLength ?? 1;

    private static Font? TickFont(in TachInput t, Font? font) => t.Style is { TickLabels: false } ? null : font;

    private static void Ticks(HudPainter p, float cx, float cy, float outer, float major, float minor, float start, float span, in TachInput t, Color ink, float width, float labelAt, Font? font)
    {
        int every = TickEvery(t);
        if (every == 0) return;
        float len = TickScale(t);
        if (len > 1) labelAt -= major * (len - 1);
        major *= len;
        minor *= len;
        font = TickFont(t, font);
        double step = every > 0 ? Math.Max(every, 1000) : Step(t), small = every > 0 ? every : step / 2;
        if (every > 0 && every < 1000 && minor <= 0) minor = major * 0.55f;
        for (double v = Math.Ceiling(t.Min / small) * small; v <= t.Max + 1; v += small)
        {
            bool big = Math.Abs(v / step - Math.Round(v / step)) < 1e-6;
            if (!big && minor <= 0) continue;
            float a = Angle(t, v, start, span);
            var o = Polar(cx, cy, outer, a);
            var i = Polar(cx, cy, outer - (big ? major : minor), a);
            p.G.DrawLine(p.FlatPen(big ? ink : HudPalette.Alpha(ink, 150), big ? width : width * 0.6f), o, i);
            if (big && font is not null)
            {
                int n = (int)Math.Round(v / 1000);
                if (n < 0 || n >= Numbers.Length) continue;
                TickLabel(p, font, ink, Polar(cx, cy, labelAt, a), Numbers[n]);
            }
        }
    }

    private static void TickLabel(HudPainter p, Font font, Color ink, PointF at, string text)
    {
        float h = p.LineHeight(font);
        p.Text(text, font, ink, new RectangleF(at.X - h * 1.2f, at.Y - h / 2, h * 2.4f, h), HAlign.Center, VAlign.Center, false);
    }

    private static void Pointer(HudPainter p, float cx, float cy, float from, float to, float start, float span, in TachInput t, Color c, float width)
    {
        if (t.Rpm is not { } rpm) return;
        Needle(p, cx, cy, from, to, Angle(t, rpm, start, span), t, c, width);
    }

    private static void Needle(HudPainter p, float cx, float cy, float from, float to, float a, in TachInput t, Color c, float width)
    {
        string look = t.Style?.Needle ?? RpmOptions.NeedleStandard;
        if (look == RpmOptions.NeedleNone) return;
        if (look == RpmOptions.NeedleThin) width = Math.Max(1, width * 0.5f);
        else if (look == RpmOptions.NeedleWide) width *= 2f;
        var tip = Polar(cx, cy, to, a);
        p.G.DrawLine(p.Pen(c, width), Polar(cx, cy, from, a), tip);
        if (look != RpmOptions.NeedleGlow) return;
        if (!p.ReducedGlow && !p.Terminal) p.Dot(tip.X, tip.Y, width * 2.4f, HudPalette.Alpha(c, p.P.Night ? 45 : 90));
        p.Dot(tip.X, tip.Y, width * 1.05f, c);
    }

    private static float Gear(HudPainter p, in TachInput t, float cx, float cy, float px, float width)
    {
        if (t.Gear is null) return 0;
        float dy = (t.Style?.GearShift ?? 0) * px * 0.3f;
        px *= GearScale(t);
        float gh = p.DisplaySize("8", px).Height;
        p.Display(t.Gear, px, t.GearInk, new RectangleF(cx - width / 2, cy + dy - gh / 2, width, gh), HAlign.Center, VAlign.Center);
        return Math.Max(0, gh + dy * 2);
    }

    private static float GearScale(in TachInput t) => t.Style?.GearScale ?? 1;

    private static float SmallGearScale(in TachInput t) => Math.Min(GearScale(t), 1.2f);

    private static void Speed(HudPainter p, in TachInput t, float cx, float top, float u, float width)
    {
        if (t.Speed is null) return;
        var font = p.Font(10 * u, true);
        var unit = p.Font(Math.Max(5, 6 * u), true);
        float lh = p.LineHeight(font);
        p.Text(t.Speed, font, p.P.Heading, new RectangleF(cx - width / 2, top, width, lh), HAlign.Center, VAlign.Center, false);
        if (t.SpeedUnit is { } su) p.Text(su, unit, p.P.Faint, new RectangleF(cx - width / 2, top + lh - 2 * u, width, p.LineHeight(unit)), HAlign.Center, VAlign.Center, false);
    }

    private static string RpmText(in TachInput t) => t.Rpm is { } r ? PooledText.Number("", (long)(Math.Round(r / 10) * 10)) : RaceFormat.Missing;

    private static void DrawArc(HudPainter p, RectangleF r, float u, in TachInput t)
    {
        var (cx, cy, R) = Round(r);
        const float start = 135, span = 270;
        Face(p, cx, cy, R);
        float ring = 6.5f * u, arcR = R - 5 * u - ring / 2;
        var arc = Circle(cx, cy, arcR);
        float redFrom = Angle(t, t.Red, start, span);
        if (redFrom < start + span - 0.5f) Tach.Curve(p, p.FlatPen(HudPalette.Alpha(RedInk(p, t), 210), 2 * u), Circle(cx, cy, R - 2.4f * u), redFrom, start + span - redFrom);
        Tach.Curve(p, p.FlatPen(HudPalette.Alpha(p.P.Muted, 40), ring), arc, start, span);
        Sweep(p, arc, ring, start, span, t);
        Band(p, Circle(cx, cy, arcR - ring / 2 - 1.6f * u), 2.2f * u, start, span, t);
        Ticks(p, cx, cy, arcR - ring / 2 - 3.4f * u, 3.6f * u, 0, start, span, t, HudPalette.Alpha(p.P.Heading, 170), 1.2f * u, arcR - ring / 2 - 11.5f * u, u >= 0.6f ? p.Font(6.5f * u, true) : null);
        Pointer(p, cx, cy, arcR - ring / 2 - 2 * u, arcR + ring / 2 + 1.5f * u, start, span, t, p.P.Heading, 2.2f * u);
        float gh = Gear(p, t, cx, cy - 3 * u, 30 * u, 40 * u);
        Speed(p, t, cx, cy + Math.Max(gh / 2, 8 * u) + 1 * u, u, 30 * u);
    }

    private static void DrawHorseshoe(HudPainter p, RectangleF r, float u, in TachInput t)
    {
        var (cx, cy, R) = Round(r);
        const float start = 145, span = 250;
        const int n = 11;
        Face(p, cx, cy, R);
        float ring = 10 * u, segR = R - 3 * u - ring / 2;
        var seg = Circle(cx, cy, segR);
        double f = t.Rpm is { } rpm ? Frac(t, rpm) : 0;
        bool flash = AtShift(t), lit = On(p, t), glow = Glows(p);
        for (int k = 0; k < n; k++)
        {
            float a = start + span * k / n + 1.8f, w = span / (float)n - 3.6f;
            double mid = t.Min + (k + 0.5) / n * (t.Max - t.Min);
            bool on = f * n > k + 0.2;
            Color c;
            if (!on) c = mid >= t.Red ? HudPalette.Alpha(RedInk(p, t), 60) : Off(p);
            else c = flash && lit ? ShiftColor(p, t.Lights, t.Style) : SweepColor(p, t, mid);
            if (on && glow) Tach.Curve(p, p.FlatPen(HudPalette.Alpha(c, 55), ring + 3 * u), seg, a, w);
            Tach.Curve(p, p.FlatPen(c, ring), seg, a, w);
        }
        float inner = segR - ring / 2 - 3 * u;
        Tach.Curve(p, p.FlatPen(HudPalette.Alpha(p.P.LineStrong, 110), Math.Max(1, 0.8f * u)), Circle(cx, cy, inner), start, span);
        Band(p, Circle(cx, cy, inner), 2.2f * u, start, span, t);
        float gh = Gear(p, t, cx, cy - 4 * u, 36 * u, 40 * u);
        Speed(p, t, cx, cy + Math.Max(gh / 2, 8 * u) + 1 * u, u, 30 * u);
    }

    private static void DrawDots(HudPainter p, RectangleF r, float u, in TachInput t)
    {
        var (cx, cy, R) = Round(r);
        const float start = 120, span = 300;
        const int n = 24;
        Face(p, cx, cy, R);
        float ringR = R - 6 * u;
        int litCount = InputsWidget.LitLights(t.Rpm, t.Min, t.Shift, n);
        bool flash = AtShift(t), lit = On(p, t), glow = Glows(p);
        for (int k = 0; k < n; k++)
        {
            var at = Polar(cx, cy, ringR, start + span * k / (n - 1));
            double dotRpm = t.Min + (k + 1.0) / n * (t.Shift - t.Min);
            if (t.Band.Known && dotRpm >= t.Band.Lo - (t.Shift - t.Min) / n / 2 && dotRpm <= t.Band.Hi + (t.Shift - t.Min) / n / 2)
                p.G.DrawEllipse(p.Pen(BandInk(p), Math.Max(1, 1.1f * u)), Circle(at.X, at.Y, 4.4f * u));
            if (k >= litCount)
            {
                p.Dot(at.X, at.Y, 1.9f * u, Off(p));
                continue;
            }
            var c = flash && lit ? ShiftColor(p, t.Lights, t.Style) : SweepColor(p, t, dotRpm);
            if (glow) p.Dot(at.X, at.Y, 4 * u, HudPalette.Alpha(c, 50));
            p.Dot(at.X, at.Y, 2.8f * u, c);
        }
        float gh = Gear(p, t, cx, cy - 4 * u, 38 * u, 44 * u);
        Speed(p, t, cx, cy + Math.Max(gh / 2, 8 * u) + 1 * u, u, 34 * u);
    }

    private static void DrawAnalog(HudPainter p, RectangleF r, float u, in TachInput t)
    {
        var (cx, cy, R) = Round(r);
        const float start = 150, span = 240;
        bool night = p.P.Night;
        var face = night ? p.P.Bg : p.P.Heading;
        var ink = night ? p.P.Heading : HudPalette.On(face);
        p.Dot(cx, cy, R, night ? p.P.LineStrong : HudPalette.Mix(face, p.P.Bg, 0.55));
        p.Dot(cx, cy, R - 2.6f * u, face);
        if (t.Style is { Needle: RpmOptions.NeedleNone } && t.Rpm is { } fillRpm && Frac(t, fillRpm) > 0.004)
            Tach.Curve(p, p.FlatPen(SweepColor(p, t, fillRpm), 2.2f * u), Circle(cx, cy, R - 3.9f * u), start, span * (float)Frac(t, fillRpm));
        float redFrom = Angle(t, t.Red, start, span);
        if (redFrom < start + span - 0.5f) Tach.Curve(p, p.FlatPen(RedInk(p, t), 4 * u), Circle(cx, cy, R - 7 * u), redFrom, start + span - redFrom);
        Band(p, Circle(cx, cy, R - 11 * u), 2 * u, start, span, t);
        Ticks(p, cx, cy, R - 5 * u, 6 * u, 3.2f * u, start, span, t, ink, 1.6f * u, R - 17 * u, u >= 0.55f ? p.Font(8.5f * u, true) : null);
        if (u >= 0.6f) p.Text(Core.Services.CapsUnits.Rpm, p.Font(5.5f * u, true), HudPalette.Alpha(ink, 170), new RectangleF(cx - 15 * u, cy - 19 * u, 30 * u, 7 * u), HAlign.Center, VAlign.Center, false);
        bool shift = AtShift(t);
        p.Dot(cx, cy - 9 * u, 2.6f * u, shift && On(p, t) ? p.P.Danger : HudPalette.Alpha(ink, 40));
        if (t.Gear is not null)
        {
            var window = new RectangleF(cx - 8 * u, cy + 11 * u, 16 * u, 14 * u);
            p.Fill(window, p.P.Bg, Math.Min(p.Look.Corner, 2.5f * u));
            p.Display(t.Gear, 11 * u * SmallGearScale(t), t.GearInk, window, HAlign.Center, VAlign.Center);
        }
        if (t.Speed is not null && u >= 0.6f)
            p.Text(t.Speed, p.Font(7 * u, true), HudPalette.Alpha(ink, 200), new RectangleF(cx - 18 * u, cy + 27 * u, 36 * u, 9 * u), HAlign.Center, VAlign.Center, false);
        if (t.Rpm is { } rpm)
        {
            float a = Angle(t, rpm, start, span);
            var needle = night ? p.P.Accent : p.P.Defend;
            Needle(p, cx, cy, -7 * u, R - 8 * u, a, t, needle, 2.4f * u);
        }
        if (t.Style is { Needle: RpmOptions.NeedleNone }) return;
        p.Dot(cx, cy, 5 * u, HudPalette.Mix(night ? p.P.Accent : p.P.Defend, ink, 0.45));
        p.Dot(cx, cy, 2 * u, ink);
    }

    private static void DrawHalfMoon(HudPainter p, RectangleF r, float u, in TachInput t)
    {
        const float start = 180, span = 180;
        float readout = 26 * u;
        float R = Math.Min(r.Width / 2 - 3 * u, r.Height - readout - 3 * u);
        float cx = r.X + r.Width / 2, cy = r.Y + 3 * u + R;
        p.G.FillPie(p.Brush(p.Solid(p.Sunken(0.35), 200)), Circle(cx, cy, R), start, span);
        Tach.Curve(p, p.Pen(HudPalette.Alpha(p.P.LineStrong, 120), 1), Circle(cx, cy, R - 0.5f), start, span);
        p.Line(cx - R, cy, cx + R, cy, HudPalette.Alpha(p.P.LineStrong, 120), 1);
        float redFrom = Angle(t, t.Red, start, span);
        if (redFrom < start + span - 0.5f) Tach.Curve(p, p.FlatPen(HudPalette.Alpha(RedInk(p, t), 210), 1.8f * u), Circle(cx, cy, R - 1.6f * u), redFrom, start + span - redFrom);
        float ring = 4 * u, ringR = R - 3 * u - ring / 2;
        Tach.Curve(p, p.FlatPen(HudPalette.Alpha(p.P.Muted, 40), ring), Circle(cx, cy, ringR), start, span);
        Sweep(p, Circle(cx, cy, ringR), ring, start, span, t);
        Band(p, Circle(cx, cy, ringR - ring / 2 - 1.4f * u), 1.8f * u, start, span, t);
        var ink = HudPalette.Alpha(p.P.Heading, 180);
        double step = Step(t) / 4;
        float tickLen = TickScale(t), tickOuter = ringR - ring / 2 - 3 * u;
        bool tickNumbers = t.Style is not { TickLabels: false };
        if (TickEvery(t) > 0) Ticks(p, cx, cy, tickOuter, 6 * u, 0, start, span, t, ink, 1.4f * u, tickOuter - 12 * u, u >= 0.55f ? p.Font(6.5f * u, true) : null);
        for (double v = Math.Ceiling(t.Min / step) * step; TickEvery(t) < 0 && v <= t.Max + 1; v += step)
        {
            bool big = Math.Abs(v / (step * 4) - Math.Round(v / (step * 4))) < 1e-6, half = !big && Math.Abs(v / (step * 2) - Math.Round(v / (step * 2))) < 1e-6;
            float a = Angle(t, v, start, span), outer = tickOuter;
            p.G.DrawLine(p.FlatPen(big ? ink : HudPalette.Alpha(ink, half ? 130 : 90), big ? 1.4f * u : 0.8f * u), Polar(cx, cy, outer, a), Polar(cx, cy, outer - (big ? 6 : half ? 4 : 2.5f) * u * tickLen, a));
            if (!big || u < 0.55f || !tickNumbers) continue;
            int n = (int)Math.Round(v / 1000);
            if (n < 0 || n >= Numbers.Length) continue;
            var font = p.Font(6.5f * u, true);
            var at = Polar(cx, cy, outer - 12 * u - 6 * u * Math.Max(0, tickLen - 1), a);
            float h = p.LineHeight(font);
            p.Text(Numbers[n], font, ink, new RectangleF(at.X - h * 1.2f, at.Y - h / 2, h * 2.4f, h), HAlign.Center, VAlign.Center, false);
        }
        Pointer(p, cx, cy, ringR - ring / 2 - 2 * u, ringR + ring / 2 + 1.2f * u, start, span, t, p.P.Heading, 2 * u);
        if (t.Gear is not null)
        {
            float gh = p.DisplaySize("8", 28 * u * SmallGearScale(t)).Height;
            p.Display(t.Gear, 28 * u * SmallGearScale(t), t.GearInk, new RectangleF(cx - 20 * u, cy - 3 * u - gh, 40 * u, gh), HAlign.Center, VAlign.Center);
        }
        var row = new RectangleF(r.X + 4 * u, cy + 4 * u, r.Width - 8 * u, readout - 6 * u);
        Readout(p, t, row, u);
    }

    private static void Readout(HudPainter p, in TachInput t, RectangleF row, float u)
    {
        var big = p.Font(11 * u, true);
        var small = p.Font(Math.Max(5, 6 * u), true);
        float bh = p.LineHeight(big), sh = p.LineHeight(small), y = row.Y + (row.Height - bh - sh + 2 * u) / 2;
        float half = row.Width / 2 - 2 * u;
        p.Text(RpmText(t), big, p.P.Heading, new RectangleF(row.X, y, half, bh), HAlign.Left, VAlign.Center, false);
        p.Text(Core.Services.CapsUnits.Rpm, small, p.P.Faint, new RectangleF(row.X, y + bh - 2 * u, half, sh), HAlign.Left, VAlign.Center, false);
        if (t.Speed is null) return;
        p.Text(t.Speed, big, p.P.Heading, new RectangleF(row.Right - half, y, half, bh), HAlign.Right, VAlign.Center, false);
        if (t.SpeedUnit is { } su) p.Text(su, small, p.P.Faint, new RectangleF(row.Right - half, y + bh - 2 * u, half, sh), HAlign.Right, VAlign.Center, false);
    }

    private static void DrawCurved(HudPainter p, RectangleF r, float u, in TachInput t, bool readout)
    {
        float pad = 4 * u, bw = readout ? 10 * u : Math.Min(r.Height * 0.45f, 14 * u), sag = readout ? 16 * u : (r.Height - bw) * 0.55f;
        float chord = r.Width - pad * 2;
        if (sag < 1 || chord < 4) return;
        float rc = (chord * chord / 4 + sag * sag) / (2 * sag);
        float cx = r.X + r.Width / 2, cy = r.Y + 3 * u + bw / 2 + rc;
        float half = (float)(Math.Asin(Math.Min(1, chord / 2 / rc)) * 180 / Math.PI), start = 270 - half, span = half * 2;
        var ring = Circle(cx, cy, rc);
        Tach.Curve(p, p.FlatPen(HudPalette.Alpha(p.P.Muted, 40), bw), ring, start, span);
        float redFrom = Angle(t, t.Red, start, span);
        if (redFrom < start + span - 0.3f) Tach.Curve(p, p.FlatPen(HudPalette.Alpha(RedInk(p, t), 60), bw), ring, redFrom, start + span - redFrom);
        Sweep(p, ring, bw, start, span, t);
        Band(p, Circle(cx, cy, rc + bw / 2 + 1.8f * u), 2 * u, start, span, t);
        double step = TickSmall(t, Step(t));
        float tickLen = 3 * u * TickScale(t);
        for (double v = Math.Ceiling(t.Min / step) * step; TickEvery(t) != 0 && v <= t.Max + 1; v += step)
        {
            float a = Angle(t, v, start, span);
            p.G.DrawLine(p.FlatPen(HudPalette.Alpha(p.P.Heading, 140), Math.Max(1, 1.1f * u)), Polar(cx, cy, rc - bw / 2 - 1.2f * u, a), Polar(cx, cy, rc - bw / 2 - 1.2f * u - tickLen, a));
        }
        if (!readout) return;
        float top = r.Y + 3 * u + bw + 8 * u;
        Gear(p, t, cx, top + 21 * u, 40 * u, 44 * u);
        Readout(p, t, new RectangleF(r.X + 6 * u, r.Bottom - 24 * u, r.Width - 12 * u, 22 * u), u);
    }

    public static void CurvedBar(HudPainter p, RectangleF r, in TachInput t) => DrawCurved(p, r, Math.Max(0.2f, r.Height / 40f), t, false);

    private static void DrawLeds(HudPainter p, RectangleF r, float u, in TachInput t, bool center, bool readout)
    {
        var row = new RectangleF(r.X + 4 * u, r.Y + 4 * u, r.Width - 8 * u, 16 * u);
        Leds(p, row, t, center ? 16 : 15, center, u);
        if (!readout) return;
        float top = row.Bottom + 6 * u;
        float cx = r.X + r.Width / 2;
        Gear(p, t, cx, top + (r.Bottom - top) / 2 - 2 * u, 44 * u, 44 * u);
        var side = new RectangleF(r.X + 5 * u, top + (r.Bottom - top - 26 * u) / 2, r.Width - 10 * u, 26 * u);
        Readout(p, t, side, u);
    }

    public static void Leds(HudPainter p, RectangleF row, in TachInput t, int n, bool center, float u)
    {
        p.Fill(row.Inflated(2 * u, 2 * u), p.Solid(p.Sunken(0.4), 210), Math.Min(p.Look.Corner, 4 * u));
        float slot = row.Width / n, d = Math.Max(1, Math.Min(slot - 1.6f * u, row.Height - 3 * u));
        int perSide = n / 2;
        int lit = center ? CenterLit(t.Rpm, t.First, t.Shift, perSide) : InputsWidget.LitLights(t.Rpm, t.First, t.Shift, n);
        bool flash = AtShift(t), on = On(p, t), glow = Glows(p);
        float cy = row.Y + row.Height / 2;
        for (int k = 0; k < n; k++)
        {
            int rank = center ? (k < perSide ? k : n - 1 - k) : k;
            double pos = center ? (double)rank / Math.Max(1, perSide - 1) : (double)k / (n - 1);
            bool isLit = rank < lit;
            float x = row.X + slot * (k + 0.5f);
            Color c;
            if (flash) c = on ? ShiftColor(p, t.Lights, t.Style) : Off(p);
            else c = isLit ? LightColor(p, t.Lights, pos, t.Style) : Off(p);
            if (!flash && !isLit)
            {
                p.Dot(x, cy, d / 2, Off(p));
                continue;
            }
            if (glow && (!flash || on)) p.Dot(x, cy, d / 2 + 2 * u, HudPalette.Alpha(c, 55));
            p.Dot(x, cy, d / 2, c);
        }
        if (!t.Band.Known || t.Band.Hi < t.First || t.Shift <= t.First) return;
        float y = row.Bottom + 2.6f * u, h = Math.Max(1, 1.8f * u);
        double lo = Math.Clamp((t.Band.Lo - t.First) / (t.Shift - t.First), 0, 1), hi = Math.Clamp((t.Band.Hi - t.First) / (t.Shift - t.First), 0, 1);
        if (center)
        {
            float halfW = row.Width / 2;
            float a = (float)lo * halfW, b = Math.Max((float)hi * halfW, a + 5 * u);
            p.Fill(new RectangleF(row.X + a, y, b - a, h), BandInk(p));
            p.Fill(new RectangleF(row.Right - b, y, b - a, h), BandInk(p));
        }
        else
        {
            float a = (float)lo * row.Width, b = Math.Max((float)hi * row.Width, a + 5 * u);
            p.Fill(new RectangleF(row.X + a, y, b - a, h), BandInk(p));
        }
    }

    private static void DrawVertical(HudPainter p, RectangleF r, float u, in TachInput t)
    {
        var bar = new RectangleF(r.X + 5 * u, r.Y + 5 * u, 11 * u, r.Height - 10 * u);
        p.Fill(bar.Inflated(1.5f * u, 1.5f * u), p.Solid(p.Sunken(0.4), 210), Math.Min(p.Look.Corner, 3 * u));
        const int pieces = 30;
        float ph = bar.Height / pieces;
        double f = t.Rpm is { } rpm ? Frac(t, rpm) : 0;
        bool flash = AtShift(t), on = On(p, t);
        for (int k = 0; k < pieces; k++)
        {
            var piece = new RectangleF(bar.X, bar.Bottom - (k + 1) * ph + 0.4f * u, bar.Width, ph - 0.8f * u);
            double mid = t.Min + (k + 0.5) / pieces * (t.Max - t.Min);
            bool lit = f * pieces > k + 0.15;
            var c = !lit ? mid >= t.Red ? HudPalette.Alpha(RedInk(p, t), 55) : Off(p) : flash && on ? ShiftColor(p, t.Lights, t.Style) : SweepColor(p, t, mid);
            p.Fill(piece, c);
        }
        float redY = VY(bar, t, t.Red);
        if (redY > bar.Y + 0.5f) p.Fill(RectangleF.FromLTRB(bar.Right + 2 * u, bar.Y, bar.Right + 3.6f * u, redY), RedInk(p, t));
        if (t.Band.Known)
        {
            float a = VY(bar, t, t.Band.Hi), b = Math.Max(VY(bar, t, t.Band.Lo), a + 2 * u);
            p.Fill(RectangleF.FromLTRB(bar.X - 3.6f * u, a, bar.X - 2 * u, b), BandInk(p));
        }
        var font = TickFont(t, u >= 0.55f ? p.Font(6.5f * u, true) : null);
        var ink = HudPalette.Alpha(p.P.Heading, 170);
        double step = TickSmall(t, Step(t));
        float tickLen = 3 * u * Math.Min(TickScale(t), 1.2f);
        for (double v = Math.Ceiling(t.Min / step) * step; TickEvery(t) != 0 && v <= t.Max + 1; v += step)
        {
            float y = VY(bar, t, v);
            bool whole = Math.Abs(v / 1000 - Math.Round(v / 1000)) < 1e-6;
            p.Line(bar.Right + 4.5f * u, y, bar.Right + 4.5f * u + (whole ? tickLen : tickLen * 0.55f), y, ink, Math.Max(1, 1 * u));
            if (font is null || !whole) continue;
            int n = (int)Math.Round(v / 1000);
            string? label = n % 2 == 1 || n < 0 || n >= Numbers.Length ? null : Numbers[n];
            if (label is null) continue;
            float h = p.LineHeight(font);
            p.Text(label, font, ink, new RectangleF(bar.Right + 10.5f * u, y - h / 2, 12 * u, h), HAlign.Left, VAlign.Center, false);
        }
        float cx = r.X + 30 * u + (r.Width - 30 * u) / 2, cw = r.Width - 31 * u;
        float gh = Gear(p, t, cx, r.Y + r.Height * 0.4f, 32 * u, cw);
        Speed(p, t, cx, r.Y + r.Height * 0.4f + Math.Max(gh / 2, 8 * u) + 2 * u, u, cw);
    }

    private static float VY(RectangleF bar, in TachInput t, double v) => bar.Bottom - (float)Frac(t, v) * bar.Height;

    private static void DrawDigital(HudPainter p, RectangleF r, float u, in TachInput t)
    {
        var box = r.Inflated(-2 * u, -2 * u);
        bool flash = AtShift(t) && On(p, t);
        var shiftC = ShiftColor(p, t.Lights, t.Style);
        p.Fill(box, flash ? shiftC : p.Solid(p.Sunken(0.35), 200), Math.Min(p.Look.Corner, 6 * u));
        var ink = flash ? HudPalette.On(shiftC) : t.Rpm is { } now && now >= t.First ? SweepColor(p, t, now) : p.P.Heading;
        var caption = p.Font(Math.Max(5, 7 * u), true);
        float ch = p.LineHeight(caption);
        p.Text(Core.Services.CapsUnits.Rpm, caption, flash ? ink : p.P.Faint, new RectangleF(box.X + 6 * u, box.Y + 4 * u, 40 * u, ch), HAlign.Left, VAlign.Center, false);
        if (t.Speed is not null)
            p.Text(t.SpeedUnit is null ? t.Speed : PooledText.Concat(t.Speed, " ", t.SpeedUnit), caption, flash ? ink : p.P.Muted, new RectangleF(box.Right - 60 * u, box.Y + 4 * u, 54 * u, ch), HAlign.Right, VAlign.Center, false);
        float gearW = t.Gear is null ? 0 : 30 * u;
        var mid = RectangleF.FromLTRB(box.X + 5 * u, box.Y + 6 * u + ch, box.Right - 5 * u - gearW, box.Bottom - 12 * u);
        string text = RpmText(t);
        float px = 50 * u;
        var size = p.DisplaySize(text, px);
        while ((size.Width > mid.Width || size.Height > mid.Height) && px > 6)
        {
            px *= 0.9f;
            size = p.DisplaySize(text, px);
        }
        p.Display(text, px, ink, mid, HAlign.Center, VAlign.Center);
        if (t.Gear is not null)
        {
            var g = RectangleF.FromLTRB(mid.Right + 3 * u, mid.Y, box.Right - 4 * u, mid.Bottom);
            p.Line(g.X - 1.5f * u, g.Y + 4 * u, g.X - 1.5f * u, g.Bottom - 4 * u, HudPalette.Alpha(flash ? ink : p.P.LineStrong, 140), 1);
            p.Display(t.Gear, 26 * u * SmallGearScale(t), flash ? ink : t.GearInk, g, HAlign.Center, VAlign.Center);
        }
        var bar = new RectangleF(box.X + 6 * u, box.Bottom - 8 * u, box.Width - 12 * u, 3.4f * u);
        p.Fill(bar, flash ? HudPalette.Alpha(ink, 60) : Off(p));
        if (t.Rpm is { } rpm && !flash)
        {
            double f = Frac(t, rpm);
            const int pieces = 30;
            float pw = bar.Width / pieces;
            for (int k = 0; k < pieces && (k + 0.1) / pieces < f; k++)
                p.Fill(new RectangleF(bar.X + k * pw, bar.Y, Math.Min(pw, bar.Width * (float)f - k * pw) + 0.3f, bar.Height), SweepColor(p, t, t.Min + (k + 0.5) / pieces * (t.Max - t.Min)));
        }
        if (t.Band.Known)
        {
            float a = bar.X + (float)Frac(t, t.Band.Lo) * bar.Width, b = Math.Max(bar.X + (float)Frac(t, t.Band.Hi) * bar.Width, a + 2 * u);
            p.Fill(RectangleF.FromLTRB(a, bar.Bottom + 1 * u, b, bar.Bottom + 2.8f * u), flash ? ink : BandInk(p));
        }
    }

    private static void DrawArrows(HudPainter p, TachScratch s, RectangleF r, float u, in TachInput t)
    {
        float cx = r.X + (r.Width - 22 * u) / 2, cy = r.Y + r.Height / 2;
        float gh = Gear(p, t, cx, cy - (t.Speed is null ? 0 : 7 * u), 56 * u, r.Width - 24 * u);
        if (t.Speed is not null) Speed(p, t, cx, cy - 7 * u + Math.Max(gh / 2, 10 * u) + 2 * u, u, 40 * u);
        float ax = r.Right - 12 * u;
        bool shift = AtShift(t), on = On(p, t), glow = Glows(p);
        var up = shift && (!t.Limiter || on) ? ShiftColor(p, t.Lights, t.Style) : Off(p);
        var down = t.Lugging ? p.P.Warn : Off(p);
        Triangle(p, s, ax, cy - 15 * u, 9 * u, true, up, glow && up != Off(p));
        Triangle(p, s, ax, cy + 15 * u, 9 * u, false, down, glow && t.Lugging);
    }

    private static void Triangle(HudPainter p, TachScratch s, float cx, float cy, float half, bool up, Color c, bool glow)
    {
        float dir = up ? -1 : 1;
        s.Tri[0] = new PointF(cx, cy + dir * half);
        s.Tri[1] = new PointF(cx - half, cy - dir * half * 0.6f);
        s.Tri[2] = new PointF(cx + half, cy - dir * half * 0.6f);
        if (glow) p.G.DrawPolygon(p.Pen(HudPalette.Alpha(c, 60), half * 0.5f), s.Tri);
        p.G.FillPolygon(p.Brush(c), s.Tri);
    }
}
