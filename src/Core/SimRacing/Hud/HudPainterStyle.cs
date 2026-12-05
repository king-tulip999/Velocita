using System.Drawing;
using System.Drawing.Drawing2D;
using Core.Config;
using Core.Overlay;

namespace Core.SimRacing.Hud;

internal sealed partial class HudPainter
{
    private HudStyle _style = HudStyle.Plain;
    private HudAppearance _frameLook = new();
    private readonly HudAppearance _styledLook = new();
    private float _frameDensity = 0.8f, _frameTextScale = 1;
    private HudFace? _labelFace, _numberFace;
    private bool _cut, _skipOutline, _bandBelow;
    private const float CutShare = 0.75f, RoundedCorner = 14;
    private static readonly float[] OutlineX = { -1, 0, 1, -1, 1, -1, 0, 1 }, OutlineY = { -1, -1, -1, 0, 0, 1, 1, 1 };
    private static readonly string[] Chars = Enumerable.Range(0, 128).Select(i => ((char)i).ToString()).ToArray();

    public HudStyle Style => _style;

    public HashSet<string>? SeenLabels { get; set; }

    public bool TitleBelow => _style.Header == HudHeaderAt.Bottom;

    private bool OwnFill => _style.Fill && !P.Night;

    private bool ShapedInTerminal => _style.Corners is HudCorners.Rounded or HudCorners.Cut;

    private void ApplyStyle()
    {
        Look = StyledLook(_frameLook);
        _cut = _style.Corners == HudCorners.Cut;
        Density = _frameDensity * _style.SpacingFactor;
        float scale = _frameTextScale * _style.Size / 100f;
        if (Math.Abs(scale - _textScale) > 0.001f)
        {
            ClearFonts();
            _textScale = scale;
        }
    }

    private HudAppearance StyledLook(HudAppearance look)
    {
        if (_style.Corners == HudCorners.Default) return look;
        var t = _styledLook;
        t.Colors = look.Colors;
        t.Custom = look.Custom;
        t.Classic = look.Classic;
        t.Background = look.Background;
        t.FontScale = look.FontScale;
        t.Density = look.Density;
        t.ReducedMotion = look.ReducedMotion;
        t.Outline = look.Outline;
        t.Font = look.Font;
        t.Corner = _style.Corners switch { HudCorners.Square => 0, HudCorners.Rounded => (int)RoundedCorner, _ => Math.Max(look.Corner, 8) };
        look.CopyOverlayLooksTo(t);
        return t;
    }

    private HudPalette? _styledFrom, _styled;
    private HudStyle? _styledFor;

    private HudPalette StyledPalette(HudPalette basis)
    {
        if (basis.Night || !_style.HasStatusColors) return basis;
        if (ReferenceEquals(basis, _styledFrom) && ReferenceEquals(_style, _styledFor) && _styled is not null) return _styled;
        var p = basis.Copy();
        var lift = basis.Dark ? Color.White : Color.Black;
        if (_style.Good is { } good) (p.Good, p.GoodText, p.GoodSoft) = (good, HudPalette.Mix(good, lift, 0.25), HudPalette.Mix(good, basis.Surface, 0.78));
        if (_style.Warn is { } warn) (p.Warn, p.WarnText, p.WarnSoft) = (warn, HudPalette.Mix(warn, lift, 0.25), HudPalette.Mix(warn, basis.Surface, 0.78));
        if (_style.Danger is { } danger) (p.Danger, p.DangerText, p.DangerSoft) = (danger, HudPalette.Mix(danger, lift, 0.25), HudPalette.Mix(danger, basis.Surface, 0.78));
        _styledFrom = basis;
        _styledFor = _style;
        return _styled = p;
    }

    private void UseExtraFaces(string? label, string? number)
    {
        var l = label is null ? null : HudFonts.Face(label);
        var n = number is null ? null : HudFonts.Face(number);
        if (ReferenceEquals(l, _labelFace) && ReferenceEquals(n, _numberFace)) return;
        ClearFonts();
        foreach (var x in _display.Values) x.Path.Dispose();
        _display.Clear();
        _zeros.Clear();
        _labelFace = l;
        _numberFace = n;
    }

    private TextFace FaceFor(string text, TextFace face) => _numberFace is { } n && HudStyle.NumberLike(text) ? n.Text : face;

    private string Cased(string label, bool hidable)
    {
        string text = label;
        if (_style.Renames.Count > 0 && _style.Renames.TryGetValue(label, out var renamed))
        {
            if (renamed.Length == 0) return hidable ? "" : HudStyle.Upper(label);
            text = renamed;
        }
        return _style.Case switch
        {
            HudLabelCase.Hidden when hidable => "",
            HudLabelCase.Sentence or HudLabelCase.Hidden => HudStyle.Sentence(text),
            _ => HudStyle.Upper(text),
        };
    }

    private float EffectStep => Math.Max(1, MathF.Round(_scale));

    private Color EffectInk(Color c) => HudPalette.Alpha(HudPalette.On(c), _style.Effect == HudTextEffect.Shadow ? c.A * 3 / 4 : c.A);

    private void SharpRun(string text, float size, int weight, Color color, RectangleF at, TextAlign align, TextFace face, bool crisp = false, RectangleF clip = default)
    {
        if (_style.Effect != HudTextEffect.None && color.A > 0)
        {
            var ink = EffectInk(color);
            float d = EffectStep;
            if (_style.Effect == HudTextEffect.Shadow) _sharp.Add(text, size, weight, ink, new RectangleF(at.X + d, at.Y + d, at.Width, at.Height), align, crisp, face, clip);
            else
                for (int i = 0; i < OutlineX.Length; i++)
                    _sharp.Add(text, size, weight, ink, new RectangleF(at.X + OutlineX[i] * d, at.Y + OutlineY[i] * d, at.Width, at.Height), align, crisp, face, clip);
        }
        _sharp.Add(text, size, weight, color, at, align, crisp, face, clip);
    }

    private readonly Dictionary<(Font, string), (float Before, float From)[]> _zeros = new(FontText.Instance);

    private (float Before, float From)[] ZeroOffsets(string text, Font font)
    {
        if (_zeros.TryGetValue((font, text), out var known)) return known;
        if (_zeros.Count >= 256) _zeros.Clear();
        int count = 0;
        foreach (char c in text) if (c == '0') count++;
        var offsets = new (float, float)[count];
        for (int i = 0, k = 0; i < text.Length; i++)
            if (text[i] == '0') offsets[k++] = (i == 0 ? 0 : Measure(text[..i], font), Measure(text[i..], font));
        return _zeros[(font, text)] = offsets;
    }

    private void SlashZeros(string text, Font font, Color color, float left, float right, float top, HAlign h)
    {
        if (text.IndexOf('0') < 0 || !_fontSpecs.TryGetValue(font, out var spec)) return;
        float width = Measure(text, font);
        float zw = Measure(Chars['0'], font), baseline = top + Ascent(font), digitH = spec.Size * 0.7f;
        float stroke = Math.Max(1 / _scale, spec.Size * 0.08f);
        foreach (var (before, from) in ZeroOffsets(text, font))
        {
            float start = h switch
            {
                HAlign.Right => right - from,
                HAlign.Center => left + (right - left - width) / 2 + before,
                _ => left + before,
            };
            float cx = start + zw / 2;
            float x1 = cx - zw * 0.2f, y1 = baseline - digitH * 0.14f, x2 = cx + zw * 0.2f, y2 = baseline - digitH * 0.86f;
            _sharp.Line((x1 + _inset.X) * _scale, (y1 + _inset.Y) * _scale, (x2 + _inset.X) * _scale, (y2 + _inset.Y) * _scale, stroke * _scale, color);
        }
    }

    private void SegmentText(string text, Font font, Color color, RectangleF box, HAlign h, float top)
    {
        float width = Measure(text, font);
        float left = h switch { HAlign.Center => box.X + (box.Width - width) / 2, HAlign.Right => box.Right - width, _ => box.X };
        float digitH = font.Size * 0.7f, baseline = top + Ascent(font);
        SegmentRun(text, font, left, baseline - digitH, digitH, 0, color);
    }

    private void SegmentBox(string text, RectangleF box, Color color)
    {
        float weights = 0;
        foreach (char c in text) weights += HudStyle.SegmentWeight(c);
        if (weights <= 0) return;
        SegmentRun(text, null, box.X, box.Y, box.Height, box.Width / weights, color);
    }

    private void SegmentRun(string text, Font? font, float x, float y, float h, float unit, Color color)
    {
        if (h <= 0) return;
        foreach (char c in text)
        {
            string one = c < 128 ? Chars[c] : Chars['-'];
            float cw = font is not null ? Measure(one, font) : HudStyle.SegmentWeight(c) * unit;
            SegmentChar(c, x, y, cw, h, color);
            x += cw;
        }
    }

    private readonly PointF[] _segment = new PointF[6];

    private void SegmentChar(char c, float x, float y, float cw, float h, Color color)
    {
        float t = Math.Max(1.2f / _scale, h * 0.14f);
        if (c is '.' or ',')
        {
            SegmentDot(x + (cw - t) / 2, y + h - t, t, color);
            return;
        }
        if (c == ':')
        {
            SegmentDot(x + (cw - t) / 2, y + h * 0.3f - t / 2, t, color);
            SegmentDot(x + (cw - t) / 2, y + h * 0.7f - t / 2, t, color);
            return;
        }
        int mask = HudStyle.Segments(c);
        if (mask == 0 && c is not ('0' or '+')) return;
        float w = Math.Min(cw * 0.78f, h * 0.58f), sx = x + (cw - w) / 2;
        float l = sx + t / 2, r = sx + w - t / 2, top = y + t / 2, mid = y + h / 2, bottom = y + h - t / 2;
        bool digit = c is >= '0' and <= '9';
        var ghost = HudPalette.Alpha(color, color.A * 7 / 100);
        for (int s = 0; s < 7; s++)
        {
            bool lit = (mask & (1 << s)) != 0;
            if (!lit && !digit) continue;
            switch (s)
            {
                case 0: Horizontal(l, r, top, t); break;
                case 1: Vertical(r, top, mid, t); break;
                case 2: Vertical(r, mid, bottom, t); break;
                case 3: Horizontal(l, r, bottom, t); break;
                case 4: Vertical(l, mid, bottom, t); break;
                case 5: Vertical(l, top, mid, t); break;
                default: Horizontal(l, r, mid, t); break;
            }
            FillSegment(lit ? color : ghost, lit);
        }
        if (c == '+')
        {
            float cx = sx + w / 2, half = Math.Min(w / 2, h / 2) - t;
            Vertical(cx, mid - half, mid + half, t);
            FillSegment(color, true);
        }
    }

    private void Horizontal(float x1, float x2, float yc, float t)
    {
        float e = t * 0.12f, half = t / 2;
        _segment[0] = new PointF(x1 + e, yc);
        _segment[1] = new PointF(x1 + e + half, yc - half);
        _segment[2] = new PointF(x2 - e - half, yc - half);
        _segment[3] = new PointF(x2 - e, yc);
        _segment[4] = new PointF(x2 - e - half, yc + half);
        _segment[5] = new PointF(x1 + e + half, yc + half);
    }

    private void Vertical(float xc, float y1, float y2, float t)
    {
        float e = t * 0.12f, half = t / 2;
        _segment[0] = new PointF(xc, y1 + e);
        _segment[1] = new PointF(xc + half, y1 + e + half);
        _segment[2] = new PointF(xc + half, y2 - e - half);
        _segment[3] = new PointF(xc, y2 - e);
        _segment[4] = new PointF(xc - half, y2 - e - half);
        _segment[5] = new PointF(xc - half, y1 + e + half);
    }

    private void FillSegment(Color color, bool lit)
    {
        if (lit && _style.Effect != HudTextEffect.None)
        {
            var ink = EffectInk(color);
            float d = EffectStep / _scale;
            if (_style.Effect == HudTextEffect.Outline) G.DrawPolygon(Pen(ink, d * 2), _segment);
            else
            {
                G.TranslateTransform(d, d);
                G.FillPolygon(Brush(ink), _segment);
                G.TranslateTransform(-d, -d);
            }
        }
        G.FillPolygon(Brush(color), _segment);
    }

    private void SegmentDot(float x, float y, float t, Color color)
    {
        var dot = new RectangleF(x, y, t, t);
        if (_style.Effect == HudTextEffect.Shadow) Fill(new RectangleF(x + EffectStep / _scale, y + EffectStep / _scale, t, t), EffectInk(color));
        else if (_style.Effect == HudTextEffect.Outline) Fill(dot.Inflated(EffectStep / _scale, EffectStep / _scale), EffectInk(color));
        Fill(dot, color);
    }

    private void PathEffect(GraphicsPath path, float x, float y, Color c)
    {
        var ink = EffectInk(c);
        float d = EffectStep / _scale;
        if (_style.Effect == HudTextEffect.Shadow)
        {
            G.TranslateTransform(x + d, y + d);
            G.FillPath(Brush(ink), path);
            G.TranslateTransform(-x - d, -y - d);
            return;
        }
        G.TranslateTransform(x, y);
        G.DrawPath(Pen(ink, d * 2), path);
        G.TranslateTransform(-x, -y);
    }

    private readonly Dictionary<(float, float, float, float, int, int, int), LinearGradientBrush> _styleBrushes = new();

    private Brush StyleBrush(RectangleF r, int alpha)
    {
        var from = HudPalette.Alpha(_style.From ?? PanelTop, alpha);
        var to = HudPalette.Alpha(_style.To ?? HudPalette.Mix(PanelColor, P.Accent, 0.3), alpha);
        var key = (MathF.Round(r.X, 1), MathF.Round(r.Y, 1), MathF.Round(r.Width, 1), MathF.Round(r.Height, 1), _style.Angle, from.ToArgb(), to.ToArgb());
        if (_styleBrushes.TryGetValue(key, out var brush)) return brush;
        if (_styleBrushes.Count >= 32) DisposeStyle();
        var area = new RectangleF(key.Item1 - 0.5f, key.Item2 - 0.5f, Math.Max(1, key.Item3 + 1), Math.Max(1, key.Item4 + 1));
        brush = new LinearGradientBrush(area, from, to, _style.Angle, true) { WrapMode = WrapMode.TileFlipXY };
        return _styleBrushes[key] = brush;
    }

    private void DisposeStyle()
    {
        foreach (var b in _styleBrushes.Values) b.Dispose();
        _styleBrushes.Clear();
    }

    private void StyleBorder(RectangleF r, float radius)
    {
        var kind = _style.Border;
        if (kind is HudBorder.Default or HudBorder.None) return;
        var main = !P.Night && _style.BorderColor is { } own ? own
            : kind == HudBorder.Thin ? HudPalette.Mix(P.LineStrong, P.Muted, 0.35) : P.Accent;
        switch (kind)
        {
            case HudBorder.Thin:
                Edge(r, radius, HudPalette.Alpha(main, 230), 1, 0);
                break;
            case HudBorder.Thick:
                Edge(r, radius, main, 2, 0);
                break;
            case HudBorder.Glow:
                Edge(r, radius, HudPalette.Alpha(main, 18), 2, 5);
                Edge(r, radius, HudPalette.Alpha(main, 45), 2, 3);
                Edge(r, radius, HudPalette.Alpha(main, 95), 2, 1);
                Edge(r, radius, HudPalette.Alpha(main, 235), 1, 0);
                break;
            default:
                Stripe(r, radius, main);
                break;
        }
    }

    private void Edge(RectangleF r, float radius, Color c, float width, float inset)
    {
        float i = inset + width / 2;
        var box = RectangleF.FromLTRB(r.Left + i, r.Top + i, r.Right - i, r.Bottom - i);
        if (box.Width <= 2 || box.Height <= 2) return;
        if (radius <= 0.5f && !_cut)
        {
            Outline(box, c, width);
            return;
        }
        var path = Shape(box.Size, Math.Max(1, radius - i), _cut);
        G.TranslateTransform(box.X, box.Y);
        G.DrawPath(Pen(c, width), path);
        G.TranslateTransform(-box.X, -box.Y);
    }

    private void Stripe(RectangleF r, float radius, Color c)
    {
        var stripe = new RectangleF(r.X, r.Y, MathF.Max(3, MathF.Round(4 * Density)), r.Height);
        if (radius <= 0.5f && !_cut)
        {
            Fill(stripe, c);
            return;
        }
        var state = G.Save();
        G.TranslateTransform(r.X + 0.5f, r.Y + 0.5f);
        G.SetClip(Shape(new SizeF(r.Width - 1, r.Height - 1), radius, _cut), CombineMode.Intersect);
        G.TranslateTransform(-r.X - 0.5f, -r.Y - 0.5f);
        Fill(stripe, c);
        G.Restore(state);
    }

    public void TitledPanel(RectangleF panel, RectangleF title)
    {
        if (title.Height > 0 && _style.HeaderOpacity is not null) SplitPanel(panel, title);
        else Panel(panel);
    }

    private void SplitPanel(RectangleF panel, RectangleF title)
    {
        bool below = title.Y > panel.Top + 1;
        var head = below ? RectangleF.FromLTRB(panel.Left, title.Top, panel.Right, panel.Bottom) : RectangleF.FromLTRB(panel.Left, panel.Top, panel.Right, title.Bottom);
        var body = below ? RectangleF.FromLTRB(panel.Left, panel.Top, panel.Right, title.Top) : RectangleF.FromLTRB(panel.Left, title.Bottom, panel.Right, panel.Bottom);
        var state = G.Save();
        G.SetClip(Snap(body), CombineMode.Intersect);
        Panel(panel);
        G.Restore(state);
        int? was = Background;
        Background = _style.HeaderOpacity;
        _skipOutline = true;
        state = G.Save();
        G.SetClip(Snap(head), CombineMode.Intersect);
        Panel(panel);
        G.Restore(state);
        _skipOutline = false;
        Background = was;
    }

    private static GraphicsPath Chamfered(RectangleF r, float c)
    {
        var path = new GraphicsPath();
        path.AddPolygon(new[]
        {
            new PointF(r.X + c, r.Y), new PointF(r.Right - c, r.Y), new PointF(r.Right, r.Y + c), new PointF(r.Right, r.Bottom - c),
            new PointF(r.Right - c, r.Bottom), new PointF(r.X + c, r.Bottom), new PointF(r.X, r.Bottom - c), new PointF(r.X, r.Y + c),
        });
        return path;
    }
}
