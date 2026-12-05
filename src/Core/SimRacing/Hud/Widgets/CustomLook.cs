using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Core.SimRacing.Hud.Widgets;

internal readonly record struct PartMotion(float Alpha, float Scale, float Dx, bool Done)
{
    public static readonly PartMotion Still = new(1, 1, 0, true);

    public bool Moves => Alpha < 0.999f || Math.Abs(Scale - 1) > 0.001f || Math.Abs(Dx) > 0.01f;
}

internal static class CustomLook
{
    public const double PulseSeconds = 0.7, FlashSeconds = 1.2, InSeconds = 0.4;

    public static double Length(string animation, bool loop) => loop ? double.PositiveInfinity : animation switch
    {
        "pulse" => PulseSeconds * 2,
        "flash" => FlashSeconds,
        _ => InSeconds,
    };

    public static PartMotion Motion(string? animation, double t, bool loop, Core.Config.HudMotionFeel feel = Core.Config.HudMotionFeel.Smooth)
    {
        if (animation is null || t < 0) return PartMotion.Still;
        if (!loop && t >= Length(animation, false)) return PartMotion.Still;
        switch (animation)
        {
            case "pulse":
            {
                double phase = t % PulseSeconds / PulseSeconds;
                float s = 1 + 0.07f * (float)Math.Sin(phase * Math.PI);
                return new PartMotion(1, s, 0, false);
            }
            case "flash":
            {
                bool dim = (int)(t / 0.15) % 2 == 1;
                return new PartMotion(dim ? 0.2f : 1, 1, 0, false);
            }
            case "slide":
            {
                double e = HudMotion.EaseOut(t / InSeconds, feel);
                return new PartMotion((float)Math.Min(1, e * 1.4), 1, (float)(-(1 - e)), false);
            }
            case "fade":
                return new PartMotion(Math.Min(1f, HudMotion.EaseOut(t / InSeconds, feel)), 1, 0, false);
            case "grow":
            {
                double e = HudMotion.EaseOut(t / InSeconds, feel);
                return new PartMotion((float)Math.Min(1, e * 1.6), (float)(0.55 + 0.45 * e), 0, false);
            }
        }
        return PartMotion.Still;
    }

    public static void ShapePoints(string? clip, SizeF size, Span<PointF> points, out int count)
    {
        float w = size.Width, h = size.Height;
        switch (clip)
        {
            case "hexagon":
            {
                float cut = Math.Min(w / 2, h * 0.29f);
                points[0] = new(cut, 0); points[1] = new(w - cut, 0); points[2] = new(w, h / 2);
                points[3] = new(w - cut, h); points[4] = new(cut, h); points[5] = new(0, h / 2);
                count = 6;
                return;
            }
            case "slant":
            {
                float cut = Math.Min(w / 3, h * 0.36f);
                points[0] = new(cut, 0); points[1] = new(w, 0); points[2] = new(w - cut, h); points[3] = new(0, h);
                count = 4;
                return;
            }
            default:
                points[0] = new(0, 0); points[1] = new(w, 0); points[2] = new(w, h); points[3] = new(0, h);
                count = 4;
                return;
        }
    }

    public static Color Tone(HudPalette p, string? tone, bool text = false) => tone switch
    {
        "warn" => text ? p.WarnText : p.Warn,
        "good" => text ? p.GoodText : p.Good,
        "accent" => text ? p.AccentText : p.Accent,
        "plum" => p.Plum,
        "slate" => p.Slate,
        _ => text ? p.DangerText : p.Danger,
    };
}

internal sealed class CustomFiller : IDisposable
{
    private readonly Dictionary<(string Clip, float W, float H), GraphicsPath> _paths = new();
    private readonly Dictionary<(string Fill, float W, float H, int A, int B), Brush> _brushes = new();
    private readonly Dictionary<(int A, int B, float Scale), TextureBrush> _weaves = new();
    private readonly PointF[] _points = new PointF[8];

    public GraphicsPath Path(string clip, SizeF size)
    {
        var key = (clip, MathF.Round(size.Width, 1), MathF.Round(size.Height, 1));
        if (_paths.TryGetValue(key, out var path)) return path;
        if (_paths.Count >= 48) Clear(_paths);
        path = new GraphicsPath();
        if (clip == "circle") path.AddEllipse(0, 0, key.Item2, key.Item3);
        else
        {
            CustomLook.ShapePoints(clip, new SizeF(key.Item2, key.Item3), _points, out int count);
            path.AddPolygon(_points.AsSpan(0, count).ToArray());
        }
        return _paths[key] = path;
    }

    public void Fill(HudPainter p, RectangleF box, string fill, string? clip, int alpha, Color main, Color second)
    {
        if (alpha <= 0 || box.Width < 1 || box.Height < 1) return;
        var g = p.G;
        var state = g.Save();
        try
        {
            g.TranslateTransform(box.X, box.Y);
            var size = box.Size;
            var path = clip is null or "box" ? null : Path(clip, size);
            if (path is not null) g.SetClip(path, CombineMode.Intersect);
            var r = new RectangleF(0, 0, size.Width, size.Height);
            var panel = p.PanelColor;
            switch (fill)
            {
                case "gradient":
                    g.FillRectangle(Gradient("gradient", size, HudPalette.Alpha(HudPalette.Mix(panel, main, 0.55), alpha), HudPalette.Alpha(HudPalette.Mix(panel, second, 0.25), alpha)), r);
                    break;
                case "carbon":
                {
                    var t = g.TransformElements;
                    var weave = Weave(HudPalette.Alpha(p.Sunken(0.35), alpha), HudPalette.Alpha(p.Raised(0.06), alpha), t.M11);
                    g.FillRectangle(weave, r);
                    var light = p.P.Dark ? p.P.Heading : p.P.Bg;
                    g.FillRectangle(Gradient("sheen", size, HudPalette.Alpha(light, Math.Min(46, alpha / 5)), HudPalette.Alpha(light, 0)), r);
                    break;
                }
                default:
                    g.FillRectangle(p.Brush(HudPalette.Alpha(panel, alpha)), r);
                    break;
            }
        }
        finally { g.Restore(state); }
    }

    public void Edge(HudPainter p, RectangleF box, string? clip, Color color, float width)
    {
        if (clip is null or "box")
        {
            float inset = width / 2;
            p.Outline(RectangleF.FromLTRB(box.Left + inset, box.Top + inset, box.Right - inset, box.Bottom - inset), color, width, p.Look.Corner);
            return;
        }
        var g = p.G;
        var state = g.Save();
        try
        {
            float half = width / 2;
            g.TranslateTransform(box.X + half, box.Y + half);
            g.DrawPath(p.Pen(color, width), Path(clip, new SizeF(Math.Max(1, box.Width - width), Math.Max(1, box.Height - width))));
        }
        finally { g.Restore(state); }
    }

    private Brush Gradient(string kind, SizeF size, Color a, Color b)
    {
        var key = (kind, MathF.Round(size.Width, 1), MathF.Round(size.Height, 1), a.ToArgb(), b.ToArgb());
        if (_brushes.TryGetValue(key, out var brush)) return brush;
        if (_brushes.Count >= 64) Clear(_brushes);
        float w = Math.Max(1, key.Item2), h = Math.Max(1, key.Item3);
        brush = kind switch
        {
            "gradient" => new LinearGradientBrush(new PointF(0, 0), new PointF(w, h), a, b),
            _ => new LinearGradientBrush(new PointF(0, 0), new PointF(w * 0.6f, h), a, b) { WrapMode = WrapMode.TileFlipXY },
        };
        return _brushes[key] = brush;
    }

    private TextureBrush Weave(Color dark, Color light, float scale)
    {
        var key = (dark.ToArgb(), light.ToArgb(), MathF.Round(scale, 2));
        if (_weaves.TryGetValue(key, out var brush)) return brush;
        if (_weaves.Count >= 8) Clear(_weaves);
        using var tile = new Bitmap(8, 8, PixelFormat.Format32bppPArgb);
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                bool across = (x / 4 + y / 4) % 2 == 0;
                int shade = across ? y % 4 : x % 4;
                tile.SetPixel(x, y, HudPalette.Mix(dark, light, shade switch { 0 => 0.15, 1 => 0.75, 2 => 0.55, _ => 0.2 }));
            }
        brush = new TextureBrush(tile, WrapMode.Tile);
        brush.ScaleTransform(1 / Math.Max(0.1f, scale), 1 / Math.Max(0.1f, scale));
        return _weaves[key] = brush;
    }

    private static void Clear<TKey, TValue>(Dictionary<TKey, TValue> cache) where TKey : notnull where TValue : IDisposable
    {
        foreach (var v in cache.Values) v.Dispose();
        cache.Clear();
    }

    public void Dispose()
    {
        Clear(_paths);
        Clear(_brushes);
        Clear(_weaves);
    }
}
