using System.Drawing;
using Core.SimRacing.Race;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class ControlsWidget : HudWidget
{
    public const string Big = "big", Strip = "strip", Knob = "knob", Knobs = "knobs", Toast = "toast";
    public const double W = 380, H = 105;
    private const double SampleAge = 1, LitSeconds = 4, SampleStep = 4;
    private const int KnobTicks = 21;

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Strip,
            new HudChoice(Big, "Big number", "The changed control alone, in big digits"),
            new HudChoice(Strip, "Control strip", "Every in-car control in one row, the changed one lit"),
            new HudChoice(Knob, "Knob", "Drawn like a rotary knob with the old value"),
            new HudChoice(Knobs, "Knob drawings", "Every control drawn as a rotary knob like on the wheel, the changed one lit"),
            new HudChoice(Toast, "Toast", "A small popup with the old and new value that fades out")),
        TitleRow,
        HudOption.Number("hold", "Show for", 3, 1, 10, 0.5, Units.S, "How long it stays after a change"),
        HudOption.Bool("stay", "Stay on screen", false, "Keep the controls shown whenever the car has them"),
        HudOption.Bool("sinceStart", "Change since the start", true, "The small line under each control"),
        HudOption.Bool("stepTag", "Change tag", true, "The step in the title row"),
        HudOption.Bool("before", "Value before the change", true),
        HudOption.Bool("scale", "Scale", true),
        HudOption.Bool("history", "Recent changes", true),
        HudOption.Bool("footer", "Changes this lap", true),
        HudOption.Bool("arrows", "Change arrows", false, "An up or down arrow on the value you just changed"),
    };

    private ControlLog? _sample;
    private int? _sampleLap;
    private readonly List<ControlItem> _shown = new();

    public override bool HasContent(HudView v)
    {
        var log = v.Race.Controls;
        if (log.ShownAfterChange(v.Now, v.Options.Number("hold"))) return true;
        return v.Options.Choice("style") is Strip or Knobs && v.Options.Bool("stay") && log.PresentCount > 0;
    }

    private (ControlLog Log, ControlItem? Changed, double Age, bool Live) Pick(HudPainter p, HudView v)
    {
        var log = v.Race.Controls;
        if (log.ShownAfterChange(v.Now, v.Options.Number("hold"))) return (log, log.LastChanged, v.Now - log.LastChangeAt, true);
        bool sample = p.IsPreview || v.Frame.Simulated;
        if (!sample) return (log, null, double.PositiveInfinity, true);
        var s = Sample(v, p.ReducedMotion);
        double age = p.ReducedMotion ? SampleAge : SampleAge + v.Now % SampleStep;
        return (s, s.LastChanged, age, false);
    }

    private long _sampleStep = -1;

    private ControlLog Sample(HudView v, bool still)
    {
        var f = v.Frame;
        int lap = f.Lap is > 6 and var l ? l : 14;
        long step = still ? 0 : (long)Math.Floor(v.Now / SampleStep);
        if (_sample is not null && _sampleLap == lap && _sampleStep == step) return _sample;
        var s = new ControlLog();
        double bias = f.BrakeBias ?? 54.5, tc = f.TractionControl ?? 4, abs = f.Abs ?? 6, map = f.EngineMap ?? 1;
        s.Set(ControlLog.BrakeBiasKey, bias - 0.5, false, 0, lap - 5);
        s.Set(ControlLog.TractionKey, tc + 1, false, 0, lap - 5);
        s.Set(ControlLog.AbsKey, abs + 1, false, 0, lap - 5);
        s.Set(ControlLog.MapKey, map, false, 0, lap - 5);
        s.Set(ControlLog.AbsKey, abs, true, 1, lap - 5);
        s.Set(ControlLog.TractionKey, tc, true, 2, lap - 2);
        int pick = (int)(step % 6);
        int sign = pick < 3 ? 1 : -1;
        if (pick % 3 == 0) s.Set(ControlLog.BrakeBiasKey, bias, true, 4, lap);
        else s.Set(ControlLog.BrakeBiasKey, bias, true, 3, lap);
        if (!still)
        {
            if (pick % 3 == 0) s.Set(ControlLog.BrakeBiasKey, bias + 0.25 * sign, true, 5, lap);
            else if (pick % 3 == 1) s.Set(ControlLog.TractionKey, tc + sign, true, 5, lap);
            else s.Set(ControlLog.AbsKey, abs + sign, true, 5, lap);
        }
        _sample = s;
        _sampleStep = step;
        _sampleLap = lap;
        return s;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        string style = v.Options.Choice("style");
        if (DrawWaiting(p, v, "Car controls")) return;
        if (style == Strip)
        {
            DrawStrip(p, v);
            return;
        }
        if (style == Knobs)
        {
            DrawKnobs(p, v);
            return;
        }
        var (log, changed, age, _) = Pick(p, v);
        if (changed is null)
        {
            var area = p.Header("Car controls");
            p.Text("Shows when you change a control", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        if (style == Toast) DrawToast(p, v, changed, age);
        else if (p.Bounds.Height < 96 * p.Density) Compact(p, changed);
        else if (style == Knob) DrawKnob(p, v, log, changed, age);
        else DrawBig(p, v, log, changed, age);
    }

    private static string Arrow(double step) => step > 0 ? "▲" : "▼";

    private static string StepText(ControlItem item) => item.Step is { } s ? PooledText.Concat(Arrow(s), " ", ControlLog.FormatStep(s)) : "";

    private static string SinceStart(ControlItem item)
    {
        double d = item.Value - item.Start;
        return Math.Abs(d) > 1e-4 ? PooledText.Concat(Arrow(d), " ", ControlLog.FormatStep(d)) : PooledText.Concat("start ", ControlLog.Format(item.Start));
    }

    private static bool Lit(HudPainter p, double age) => !p.ReducedMotion ? age < LitSeconds : age < 1;

    private static void StepPill(HudPainter p, ControlItem item)
    {
        string step = StepText(item);
        if (step.Length > 0) CarPanelKit.Pill(p, step, p.P.Accent, p.P.AccentText);
        else CarPanelKit.Pill(p, "No change", p.P.LineStrong, p.P.Muted);
    }

    private static string ChangesText(ControlLog log, int? lap, bool live)
    {
        int changes = log.ChangesOnLap(lap);
        return changes > 0 ? PooledText.Concat(RaceFormat.Count(changes, "change"), " this lap") : live ? "No changes this lap" : "";
    }

    private static void Foot(HudPainter p, RectangleF r, string left, string right)
    {
        float d = p.Density;
        float rw = right.Length > 0 && p.Measure(right, p.Small) + 2 < r.Width * 0.6f ? p.Measure(right, p.Small) + 2 : 0;
        if (rw > 0) p.Text(right, p.Small, p.P.Faint, new RectangleF(r.Right - rw, r.Y, rw, r.Height), HAlign.Right, VAlign.Center, false);
        p.Text(left, p.Small, p.P.Muted, new RectangleF(r.X, r.Y, Math.Max(0, r.Width - rw - 10 * d), r.Height), HAlign.Left, VAlign.Center);
    }

    private static readonly string[] StripParts = { "controls", "summary" };

    private void DrawStrip(HudPainter p, HudView v)
    {
        float d = p.Density;
        var (log, changed, age, live) = Pick(p, v);
        int? lap = v.Frame.Lap ?? changed?.ChangedLap;
        var labelFont = p.Font(10.5f, true);
        const float px = 24f;
        float valueH = p.DisplaySize("0", px).Height;
        RectangleF area;
        if (p.TitleRowShown && p.Bounds.Height < p.PillHeight + 14 * d + p.LineHeight(labelFont) + valueH)
        {
            p.Panel();
            area = p.Bounds.Inflated(-6 * d, -6 * d);
        }
        else area = p.Header("Car controls", lap is { } l ? PooledText.Number("Lap ", l) : null);
        if (changed is null && !(v.Options.Bool("stay") && log.PresentCount > 0))
        {
            p.Text("Shows when you change a control", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        var subFont = p.Font(11f, false);
        bool since = v.Options.Bool("sinceStart"), footer = v.Options.Bool("footer");
        float tileH = 7 * d + p.LineHeight(labelFont) + 3 * d + valueH + (since ? 4 * d + p.LineHeight(subFont) + 5 * d : 6 * d);
        float footH = p.LineHeight(p.Small) + 4 * d;
        float footRoom = footer ? 6 * d + footH : 0;
        p.NeedBelow(area, tileH + footRoom);
        bool subLine = area.Height >= tileH - 1;
        float baseH = tileH;
        if (!subLine) tileH = area.Height;
        else if (area.Height - footRoom > tileH) tileH = Math.Min(area.Height - footRoom, baseH * 1.5f);
        _shown.Clear();
        foreach (var item in log.Items) if (item.Present) _shown.Add(item);
        if (_shown.Count == 0) return;
        float gap = 5 * d, minW = 58 * d, maxW = 140 * d;
        int fit = Math.Max(1, (int)((area.Width + gap) / (minW + gap)));
        int n = Math.Min(fit, _shown.Count);
        if (changed is not null)
        {
            int at = _shown.IndexOf(changed);
            if (at >= n) { _shown.RemoveAt(at); _shown.Insert(n - 1, changed); }
        }
        float tw = Math.Min(maxW, (area.Width - gap * (n - 1)) / n);
        p.NeedWidth(area.X + Math.Min(_shown.Count, 6) * (minW + gap) + 4 * d);
        var order = v.Options.Arranged("controls.strip", StripParts);
        bool footFirst = order[0] == 1;
        bool footShown = (footer || n < _shown.Count) && (footFirst ? area.Y + footH <= area.Bottom + 1 : area.Y + tileH + 6 * d + footH <= area.Bottom + 1);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "controls.strip", area, false, 6 * d, StripParts, stackalloc float[] { tileH, footShown ? footH : -1 }, parts);
        bool lit = changed is not null && Lit(p, age), arrows = v.Options.Bool("arrows");
        float x = area.X;
        for (int i = 0; i < n; i++)
        {
            var item = _shown[i];
            var r = new RectangleF(x, parts[0].Y, tw, tileH);
            bool on = lit && ReferenceEquals(item, changed);
            if (on)
            {
                p.Glow(r, p.P.Accent, p.CornerRadius(6));
                p.Fill(r, p.P.Accent, p.CornerRadius(6));
            }
            else p.Tile(r);
            var fg = on ? p.P.OnAccent : p.P.Heading;
            var muted = on ? HudPalette.Alpha(p.P.OnAccent, 225) : p.P.Muted;
            bool label = subLine || tileH >= p.LineHeight(labelFont) + 3 * d + valueH + 4 * d;
            float block = subLine ? baseH - 12 * d : label ? p.LineHeight(labelFont) + 3 * d + valueH : valueH;
            float y = r.Y + Math.Max(1, (tileH - block) / 2);
            if (label)
            {
                p.Text(p.LabelText(item.Label), labelFont, muted, new RectangleF(r.X + 3 * d, y, r.Width - 6 * d, p.LineHeight(labelFont)), HAlign.Center, VAlign.Top);
                y += p.LineHeight(labelFont) + 3 * d;
            }
            float vpx = px;
            string value = ControlLog.Format(item.Value);
            float vw = p.DisplaySize(value, vpx).Width;
            if (vw > r.Width - 8 * d && vw > 0) vpx *= (r.Width - 8 * d) / vw;
            p.Display(value, vpx, fg, new RectangleF(r.X, y, r.Width, valueH), HAlign.Center, VAlign.Bottom);
            if (arrows && ReferenceEquals(item, changed))
            {
                float half = Math.Min(vw, r.Width - 8 * d) / 2, size = 7 * d;
                if (r.X + r.Width / 2 + half + 3 * d + size <= r.Right - 2 * d)
                    ChangeArrow(p, r.X + r.Width / 2 + half + 3 * d + size / 2, y + valueH / 2, size, item.Step, fg);
            }
            y += valueH + 4 * d;
            if (subLine && since)
                p.Text(SinceStart(item), subFont, on ? fg : p.P.Faint, new RectangleF(r.X + 2 * d, y, r.Width - 4 * d, p.LineHeight(subFont)), HAlign.Center, VAlign.Top);
            x += tw + gap;
        }
        if (!footShown) return;
        var foot = new RectangleF(area.X + 4 * d, parts[1].Y, area.Width - 8 * d, footH);
        if (n < _shown.Count)
        {
            float fx = foot.X, limit = foot.Right;
            for (int i = n; i < _shown.Count && fx < limit; i++)
            {
                var item = _shown[i];
                string label = i > n ? PooledText.Concat(" · ", item.Label, " ") : PooledText.Concat(item.Label, " ");
                float lw = p.Measure(label, p.Small), vw = p.Measure(ControlLog.Format(item.Value), p.SmallBold) + 1;
                if (fx + lw + vw > limit) break;
                p.Text(label, p.Small, p.P.Muted, new RectangleF(fx, foot.Y, lw + 1, foot.Height), HAlign.Left, VAlign.Center, false);
                p.Text(ControlLog.Format(item.Value), p.SmallBold, p.P.Heading, new RectangleF(fx + lw, foot.Y, vw, foot.Height), HAlign.Left, VAlign.Center, false);
                fx += lw + vw;
            }
            return;
        }
        Foot(p, foot, ChangesText(log, v.Frame.Lap ?? changed?.ChangedLap, live && changed is null || changed is not null), subLine && since ? "Small text = change since the start" : "");
    }

    private static void Compact(HudPainter p, ControlItem item)
    {
        float d = p.Density;
        p.Panel();
        var r = p.Bounds.Inflated(-10 * d, -4 * d);
        var big = p.Font(20f, true);
        string value = ControlLog.Format(item.Value), step = StepText(item);
        float lw = p.Measure(item.Label, p.Bold) + 8 * d, vw = p.Measure(value, big) + 8 * d, sw = p.Measure(step, p.SmallBold) + 2;
        if (step.Length > 0 && lw + vw + sw > r.Width)
        {
            step = item.Step is { } s ? Arrow(s) : "";
            sw = p.Measure(step, p.SmallBold) + 2;
        }
        float total = lw + vw + sw, x = r.X + Math.Max(0, (r.Width - total) / 2);
        p.Text(item.Label, p.Bold, p.P.Muted, new RectangleF(x, r.Y, Math.Min(lw, r.Width), r.Height), HAlign.Left, VAlign.Center);
        x += lw;
        if (x + vw - 8 * d > r.Right) return;
        p.Text(value, big, p.P.Heading, new RectangleF(x, r.Y, vw, r.Height), HAlign.Left, VAlign.Center, false);
        x += vw;
        if (step.Length > 0 && x + sw <= r.Right + 1) p.Text(step, p.SmallBold, p.P.AccentText, new RectangleF(x, r.Y, sw, r.Height), HAlign.Left, VAlign.Center, false);
    }

    private static readonly string[] BigParts = { "value", "scale", "summary" };
    private static readonly string[] KnobParts = { "knob", "history" };

    private static (double Lo, double Hi) Range(ControlLog log, ControlItem item)
    {
        double lo = Math.Min(item.Start, Math.Min(item.Value, item.Previous ?? item.Value));
        double hi = Math.Max(item.Start, Math.Max(item.Value, item.Previous ?? item.Value));
        double unit = log.SmallestStep(item);
        if (unit <= 0) unit = Math.Abs(item.Step ?? 0) > 0 ? Math.Abs(item.Step!.Value) : 1;
        double margin = Math.Max((hi - lo) * 0.5, unit * 4);
        return (lo - margin, hi + margin);
    }

    private void DrawBig(HudPainter p, HudView v, ControlLog log, ControlItem item, double age)
    {
        float d = p.Density;
        var area = p.Header(item.Name);
        if (v.Options.Bool("stepTag")) StepPill(p, item);
        const float px = 56f, side = 26f;
        bool showScale = v.Options.Bool("scale");
        float heroH = p.DisplaySize("0", px).Height;
        float scaleH = showScale ? 14 * d + p.LineHeight(p.Tiny) : 0, footH = v.Options.Bool("footer") ? p.LineHeight(p.Small) + 4 * d : 0;
        float valueH = 4 * d + heroH + 8 * d;
        p.NeedBelow(area, valueH + scaleH + footH);
        bool footShown = footH > 0 && area.Bottom - footH >= area.Y + valueH;
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "controls.big", area, false, 0, BigParts, stackalloc float[] { valueH, showScale ? 0 : -1, footShown ? footH : -1 }, parts);
        var top = new RectangleF(area.X + 4 * d, parts[0].Y + 4 * d, area.Width - 8 * d, heroH);
        bool unit = item.Key == ControlLog.BrakeBiasKey;
        string hero = ControlLog.Format(item.Value);
        CarPanelKit.Hero(p, top, hero, unit ? "%" : "", "", Lit(p, age) ? p.P.AccentText : p.P.Heading, px, HAlign.Left);
        if (v.Options.Bool("arrows"))
        {
            float hw = p.DisplaySize(hero, px).Width + (unit ? p.Measure("%", p.Font(Math.Clamp(px * 0.4f, 11f, 22f), false)) + 3 * d : 0), size = 14 * d;
            ChangeArrow(p, top.X + hw + 8 * d + size / 2, top.Y + heroH / 2, size, item.Step, Lit(p, age) ? p.P.AccentText : p.P.Heading);
        }
        float sideH = CarPanelKit.HeroHeight(p, side);
        if (area.Width >= 230 * d && v.Options.Bool("before"))
            CarPanelKit.Hero(p, new RectangleF(top.X + top.Width * 0.45f, top.Bottom - sideH, top.Width * 0.55f, sideH),
                item.Previous is { } was ? ControlLog.Format(was) : RaceFormat.Missing, "", "Before the change", HudPalette.Mix(p.P.Heading, p.P.Muted, 0.35), side, HAlign.Right);
        var scale = new RectangleF(area.X + 4 * d, parts[1].Y, area.Width - 8 * d, Math.Min(scaleH, parts[1].Height));
        if (showScale && scaleH <= parts[1].Height + 1) Scale(p, log, item, scale);
        if (!footShown) return;
        Foot(p, new RectangleF(area.X + 4 * d, parts[2].Y, area.Width - 8 * d, footH), ChangesText(log, item.ChangedLap, false), showScale ? "Grey mark = where you started" : "");
    }

    private static void Scale(HudPainter p, ControlLog log, ControlItem item, RectangleF r)
    {
        float d = p.Density;
        var (lo, hi) = Range(log, item);
        float lineY = r.Y + 6 * d;
        float X(double value) => r.X + (float)Math.Clamp((value - lo) / (hi - lo), 0, 1) * r.Width;
        p.Fill(new RectangleF(r.X, lineY - 1.5f * d, r.Width, 3 * d), HudPalette.Alpha(p.P.Text, 26), p.CornerRadius(3));
        p.Fill(new RectangleF(X(item.Start) - d, lineY - 7 * d, 2 * d, 14 * d), p.P.Muted);
        float nx = X(item.Value);
        var cursor = new RectangleF(nx - 3 * d, lineY - 9 * d, 6 * d, 18 * d);
        p.Glow(cursor, p.P.Accent, 3 * d);
        p.Fill(cursor, p.P.Accent, p.Look.Corner > 0 ? 3 * d : 0);
        var tiny = p.Tiny;
        float lh = p.LineHeight(tiny), ty = lineY + 9 * d;
        string a = ControlLog.Format(lo), b = ControlLog.Format(hi);
        p.Text(a, tiny, p.P.Faint, new RectangleF(r.X, ty, r.Width / 2, lh), HAlign.Left, VAlign.Top, false);
        p.Text(b, tiny, p.P.Faint, new RectangleF(r.X + r.Width / 2, ty, r.Width / 2, lh), HAlign.Right, VAlign.Top, false);
    }

    private void DrawKnob(HudPainter p, HudView v, ControlLog log, ControlItem item, double age)
    {
        float d = p.Density;
        var area = p.Header(item.Name);
        if (v.Options.Bool("stepTag")) StepPill(p, item);
        bool history = v.Options.Bool("history");
        float rowH = p.LineHeight(p.Small) + 10 * d;
        float knob = 128 * d;
        p.NeedBelow(area, history ? Math.Max(knob, p.LineHeight(p.Label) + 6 * d + rowH * 3) : knob);
        knob = Math.Min(knob, area.Height);
        bool rows = history && area.Width - knob - 10 * d >= 130 * d;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        if (rows) p.Arrange(v, "controls.knob", area, true, 10 * d, KnobParts, stackalloc float[] { Math.Max(knob, float.Epsilon), 0 }, parts);
        var box = rows ? new RectangleF(parts[0].X, area.Y + (area.Height - knob) / 2, knob, knob) : new RectangleF(area.X + (area.Width - knob) / 2, area.Y, knob, knob);
        KnobFace(p, log, item, box, age, v.Options.Bool("arrows"));
        if (!rows) return;
        var list = parts[1];
        float lh = p.LineHeight(p.Label);
        int count = Math.Min(log.HistoryCount, Math.Max(0, (int)((list.Height - lh - 6 * d) / rowH)));
        float block = lh + 6 * d + count * rowH;
        float y = list.Y + Math.Max(0, (list.Height - block) / 2);
        p.Text(p.LabelText("Recent changes"), p.Label, p.P.Muted, new RectangleF(list.X, y, list.Width, lh), HAlign.Left, VAlign.Center);
        y += lh + 6 * d;
        float lapW = 34 * d;
        bool fresh = Lit(p, age);
        for (int i = 0; i < count; i++)
        {
            var c = log.History(i);
            var r = new RectangleF(list.X, y, list.Width, rowH);
            bool on = i == 0 && fresh;
            if (on) p.Fill(r, HudPalette.Alpha(p.P.Accent, p.P.Dark ? 80 : 60));
            else if (i > 0) p.Line(r.X, MathF.Round(r.Y) + 0.5f, r.Right, MathF.Round(r.Y) + 0.5f, p.P.Line);
            p.Text(c.Lap is { } lap ? PooledText.Number("L", lap) : RaceFormat.Missing, p.Small, on ? p.P.Text : p.P.Faint, new RectangleF(r.X + 8 * d, r.Y, lapW, rowH), HAlign.Left, VAlign.Center, false);
            string from = PooledText.Concat(c.Item.Label, " ", PooledText.Concat(ControlLog.Format(c.From), " → "));
            float fw = p.Measure(from, p.Small);
            float tx = r.X + 8 * d + lapW;
            p.Text(from, p.Small, p.P.Text, new RectangleF(tx, r.Y, Math.Min(fw + 1, r.Right - tx), rowH), HAlign.Left, VAlign.Center);
            if (tx + fw < r.Right - 8 * d)
                p.Text(ControlLog.Format(c.To), p.SmallBold, p.P.Heading, new RectangleF(tx + fw, r.Y, r.Right - tx - fw, rowH), HAlign.Left, VAlign.Center);
            y += rowH;
        }
    }

    private void KnobFace(HudPainter p, ControlLog log, ControlItem item, RectangleF box, double age, bool arrows)
    {
        float d = p.Density;
        float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
        float outer = Math.Min(box.Width, box.Height) / 2 - 3 * d, face = outer * 0.7f;
        if (outer < 20 * d) return;
        var (lo, hi) = Range(log, item);
        double f = Math.Clamp((item.Value - lo) / (hi - lo), 0, 1);
        double at = 135 + 270 * f;
        var dark = HudPalette.Alpha(p.P.Text, 46);
        for (int i = 0; i < KnobTicks; i++)
        {
            double deg = 135 + 270.0 * i / (KnobTicks - 1);
            double a = deg * Math.PI / 180;
            float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
            bool major = i % 5 == 0;
            float r0 = outer * 0.84f, r1 = major ? outer : outer * 0.95f;
            bool on = deg <= at + 0.5;
            if (on && p.P.Dark && !p.ReducedGlow) p.Line(cx + ca * r0, cy + sa * r0, cx + ca * r1, cy + sa * r1, HudPalette.Alpha(p.P.Accent, 60), (major ? 4 : 3) * d + 4 * d);
            p.Line(cx + ca * r0, cy + sa * r0, cx + ca * r1, cy + sa * r1, on ? p.P.Accent : dark, (major ? 4 : 3) * d);
        }
        p.Dot(cx, cy, face, p.Solid(p.Sunken(0.4), 240));
        p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Text, 30), d), cx - face, cy - face, face * 2, face * 2);
        double pa = at * Math.PI / 180;
        float pc = (float)Math.Cos(pa), ps = (float)Math.Sin(pa);
        p.Line(cx + pc * face * 0.78f, cy + ps * face * 0.78f, cx + pc * face * 0.96f, cy + ps * face * 0.96f, p.P.Heading, 3 * d);
        string value = ControlLog.Format(item.Value);
        float px = Math.Min(30f, face * 0.62f / d);
        float wide = p.DisplaySize(value, px).Width, room = face * 1.4f;
        if (wide > room && wide > 0) px = Math.Max(10f, px * room / wide);
        var tiny = p.Label;
        float lh = p.LineHeight(tiny), vh = p.DisplaySize("0", px).Height;
        bool was = face >= 30 * d;
        float top = cy - (vh + (was ? 3 * d + lh : 0)) / 2;
        p.Display(value, px, Lit(p, age) ? p.P.Heading : p.P.Text, new RectangleF(cx - face, top, face * 2, vh), HAlign.Center, VAlign.Top);
        if (arrows)
        {
            float size = Math.Max(5 * d, Math.Min(10 * d, vh * 0.4f)), ax = cx + Math.Min(wide, room) / 2 + 5 * d + size / 2;
            if (ax + size / 2 <= cx + face) ChangeArrow(p, ax, top + vh / 2, size, item.Step, p.P.AccentText);
        }
        if (was)
            p.Text(p.LabelText(item.Previous is { } prev ? PooledText.Concat("was ", ControlLog.Format(prev)) : "Unchanged"), tiny, p.P.Muted, new RectangleF(cx - face, top + vh + 3 * d, face * 2, lh), HAlign.Center, VAlign.Top, false);
    }
}
