using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class ControlsWidget
{
    private static readonly string[] KnobsParts = { "knobs", "summary" };
    private static readonly string[] ToastParts = { "name", "change" };
    private const double ToastFadeSeconds = 0.6;
    private readonly PointF[] _arrow = new PointF[3];

    private void ChangeArrow(HudPainter p, float cx, float cy, float size, double? step, Color c)
    {
        if (step is not { } s || Math.Abs(s) < 1e-6) return;
        float k = s > 0 ? -1 : 1, h = size * 0.85f;
        _arrow[0] = new PointF(cx - size / 2, cy - k * h / 2);
        _arrow[1] = new PointF(cx + size / 2, cy - k * h / 2);
        _arrow[2] = new PointF(cx, cy + k * h / 2);
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPolygon(p.Brush(c), _arrow);
        g.SmoothingMode = old;
    }

    private void DrawKnobs(HudPainter p, HudView v)
    {
        float d = p.Density;
        var (log, changed, age, live) = Pick(p, v);
        int? lap = v.Frame.Lap ?? changed?.ChangedLap;
        var labelFont = p.Font(10.5f, true);
        float labelH = p.LineHeight(labelFont);
        RectangleF area;
        if (p.TitleRowShown && p.Bounds.Height < p.PillHeight + 14 * d + 40 * d + labelH)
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
        bool footer = v.Options.Bool("footer");
        float footH = p.LineHeight(p.Small) + 4 * d, natural = 74 * d, gap = 8 * d, minKnob = 46 * d;
        p.NeedBelow(area, natural + 4 * d + labelH + (footer ? 6 * d + footH : 0));
        _shown.Clear();
        foreach (var item in log.Items) if (item.Present) _shown.Add(item);
        if (_shown.Count == 0) return;
        int fit = Math.Max(1, (int)((area.Width + gap) / (minKnob + gap)));
        int n = Math.Min(fit, _shown.Count);
        if (changed is not null)
        {
            int at = _shown.IndexOf(changed);
            if (at >= n) { _shown.RemoveAt(at); _shown.Insert(n - 1, changed); }
        }
        p.NeedWidth(area.X + Math.Min(_shown.Count, 6) * (natural + gap) + 4 * d);
        bool footShown = footer && area.Height >= minKnob + 4 * d + labelH + 6 * d + footH;
        float rowH = footShown ? area.Height - 6 * d - footH : area.Height;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "controls.knobs", area, false, 6 * d, KnobsParts, stackalloc float[] { rowH, footShown ? footH : -1 }, parts);
        var row = parts[0];
        float cell = (row.Width - gap * (n - 1)) / n;
        float knob = Math.Max(16 * d, Math.Min(Math.Min(cell, row.Height - 4 * d - labelH), 96 * d));
        float block = knob + 4 * d + labelH;
        float top = row.Y + Math.Max(0, (row.Height - block) / 2);
        bool lit = changed is not null && Lit(p, age), arrows = v.Options.Bool("arrows");
        for (int i = 0; i < n; i++)
        {
            var item = _shown[i];
            float cx = row.X + i * (cell + gap) + cell / 2;
            bool on = lit && ReferenceEquals(item, changed);
            KnobDrawing(p, log, item, cx, top + knob / 2, knob / 2, on, arrows && ReferenceEquals(item, changed));
            p.Text(p.LabelText(item.Label), labelFont, on ? p.P.AccentText : p.P.Muted, new RectangleF(cx - cell / 2, top + knob + 4 * d, cell, labelH), HAlign.Center, VAlign.Top);
        }
        if (!footShown) return;
        Foot(p, new RectangleF(area.X + 4 * d, parts[1].Y, area.Width - 8 * d, footH), ChangesText(log, lap, live && changed is null || changed is not null), n < _shown.Count ? PooledText.Number("+", _shown.Count - n, " more") : "");
    }

    private void KnobDrawing(HudPainter p, ControlLog log, ControlItem item, float cx, float cy, float radius, bool on, bool arrow)
    {
        float d = p.Density;
        var (lo, hi) = Range(log, item);
        double f = Math.Clamp((item.Value - lo) / (hi - lo), 0, 1);
        float stroke = Math.Max(2.5f * d, radius * 0.13f), rr = radius - stroke / 2 - d;
        if (rr < 6 * d) return;
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var hue = on ? p.P.Accent : HudPalette.Mix(p.P.Heading, p.P.Muted, 0.35);
        g.DrawArc(p.Pen(HudPalette.Alpha(p.P.Text, 40), stroke), cx - rr, cy - rr, rr * 2, rr * 2, 135, 270);
        float sweep = (float)(270 * f);
        if (sweep > 0.5f)
        {
            if (on && p.P.Dark && !p.ReducedGlow) g.DrawArc(p.Pen(HudPalette.Alpha(p.P.Accent, 60), stroke + 5 * d), cx - rr, cy - rr, rr * 2, rr * 2, 135, sweep);
            g.DrawArc(p.Pen(hue, stroke), cx - rr, cy - rr, rr * 2, rr * 2, 135, sweep);
        }
        float face = rr - stroke / 2 - 2 * d;
        if (face > 4 * d)
        {
            p.Dot(cx, cy, face, p.Solid(p.Sunken(0.4), 240));
            g.DrawEllipse(p.Pen(on ? HudPalette.Alpha(p.P.Accent, 150) : HudPalette.Alpha(p.P.Text, 30), d), cx - face, cy - face, face * 2, face * 2);
            double pa = (135 + 270 * f) * Math.PI / 180;
            float pc = (float)Math.Cos(pa), ps = (float)Math.Sin(pa);
            p.Line(cx + pc * face * 0.72f, cy + ps * face * 0.72f, cx + pc * face * 0.95f, cy + ps * face * 0.95f, on ? p.P.Accent : p.P.Heading, 2.5f * d);
        }
        g.SmoothingMode = old;
        if (face < 10 * d) return;
        string value = ControlLog.Format(item.Value);
        float px = Math.Min(22f, face * 0.6f / d), room = face * 1.25f;
        float wide = p.DisplaySize(value, px).Width;
        if (wide > room && wide > 0) px = Math.Max(9f, px * room / wide);
        wide = p.DisplaySize(value, px).Width;
        float vh = p.DisplaySize("0", px).Height;
        p.Display(value, px, on ? p.P.Heading : p.P.Text, new RectangleF(cx - face, cy - vh / 2, face * 2, vh), HAlign.Center, VAlign.Center);
        if (!arrow) return;
        float size = Math.Max(5 * d, Math.Min(9 * d, vh * 0.45f));
        ChangeArrow(p, cx, cy + vh / 2 + 3 * d + size / 2, size, item.Step, on ? p.P.AccentText : p.P.Heading);
    }

    private void DrawToast(HudPainter p, HudView v, ControlItem item, double age)
    {
        float d = p.Density;
        var nameFont = p.Font(11f, true);
        var oldFont = p.Font(15f, true);
        const float px = 26f;
        float nameH = p.LineHeight(nameFont), valueH = p.DisplaySize("0", px).Height, pad = 9 * d, stripe = 4 * d;
        float natural = MathF.Ceiling(pad * 2 + nameH + 4 * d + valueH);
        p.Need(p.Bounds.Width, natural);
        p.NeedWidth(200 * d);
        double hold = v.Options.Number("hold");
        float a = p.ReducedMotion ? 1 : (float)Math.Clamp((hold - age) / ToastFadeSeconds, 0, 1);
        if (a <= 0) return;
        var box = new RectangleF(0, 0, p.Bounds.Width, Math.Min(p.Bounds.Height, natural));
        p.Fill(box, LapsWidget.Fade(p.Solid(p.Raised(p.P.Dark ? 0.05 : 0.03), 235), a), p.CornerRadius(8));
        p.Outline(box.Inflated(-0.5f, -0.5f), LapsWidget.Fade(HudPalette.Alpha(p.P.Accent, 120), a), 1, p.CornerRadius(8));
        var clip = p.ClipEnds(box, p.CornerRadius(8), true, false);
        p.Fill(new RectangleF(box.X, box.Y, stripe, box.Height), LapsWidget.Fade(p.P.Accent, a));
        p.Unclip(clip);
        var inner = RectangleF.FromLTRB(box.X + stripe + pad, box.Y + pad - 2 * d, box.Right - pad, box.Bottom - pad + 2 * d);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "controls.toast", inner, false, 4 * d, ToastParts, stackalloc float[] { nameH, 0 }, parts);
        string step = StepText(item);
        float sw = step.Length > 0 ? p.Measure(step, nameFont) + 2 : 0;
        if (sw > parts[0].Width * 0.45f) sw = 0;
        p.Text(p.LabelText(item.Name), nameFont, LapsWidget.Fade(p.P.Muted, a), new RectangleF(parts[0].X, parts[0].Y, parts[0].Width - sw - 6 * d, nameH), HAlign.Left, VAlign.Center);
        if (sw > 0) p.Text(step, nameFont, LapsWidget.Fade(p.P.AccentText, a), new RectangleF(parts[0].Right - sw, parts[0].Y, sw, nameH), HAlign.Right, VAlign.Center, false);
        var line = parts[1];
        float x = line.X, cy = line.Y + Math.Min(line.Height, valueH) / 2;
        if (item.Previous is { } was)
        {
            string from = PooledText.Concat(ControlLog.Format(was), "  →");
            float fw = p.Measure(from, oldFont) + 2;
            if (fw < line.Width * 0.5f)
            {
                p.Text(from, oldFont, LapsWidget.Fade(p.P.Muted, a), new RectangleF(x, cy - p.LineHeight(oldFont) / 2, fw, p.LineHeight(oldFont)), HAlign.Left, VAlign.Center, false);
                x += fw + 8 * d;
            }
        }
        string value = ControlLog.Format(item.Value);
        float vw = p.DisplaySize(value, px).Width;
        if (x + vw > line.Right) return;
        var ink = Lit(p, age) ? p.P.Heading : p.P.Text;
        p.Display(value, px, LapsWidget.Fade(ink, a), new RectangleF(x, cy - valueH / 2, vw + 2, valueH), HAlign.Left, VAlign.Center);
        float size = 12 * d;
        if (v.Options.Bool("arrows") && x + vw + 8 * d + size <= line.Right)
            ChangeArrow(p, x + vw + 8 * d + size / 2, cy, size, item.Step, LapsWidget.Fade(p.P.AccentText, a));
    }
}
