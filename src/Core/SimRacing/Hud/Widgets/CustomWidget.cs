using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using Core.Config;
using Core.Overlay;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class CustomWidget : HudWidget
{
    public const string Kind = "custom";
    public const double StartW = 400, StartH = 170;

    private sealed class Slot : IDisposable
    {
        public HudWidgetConfig Config = null!;
        public HudWidget Widget = null!;
        public HudOptions Options = null!;
        public Layer? Layer;
        public long DrawnFrame = -2;
        public long Start = -1;
        public long ReplaySeen;
        public double LastValue = double.NaN;
        public bool ColorWas;

        public void Dispose()
        {
            Widget.Dispose();
            Layer?.Dispose();
        }
    }

    private sealed class Layer : IDisposable
    {
        public readonly DibSurface Surface = new();
        public readonly HudPainter Painter = new();
        public readonly ImageAttributes Fade = new();
        public readonly ColorMatrix Matrix = new();

        public void Dispose()
        {
            Painter.Dispose();
            Surface.Dispose();
            Fade.Dispose();
        }
    }

    private readonly Dictionary<string, Slot> _parts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly List<string> _gone = new();
    private readonly CustomFiller _filler = new();
    private readonly Dictionary<(HudPalette Base, int Paint, int Text), HudPalette> _palettes = new();
    private readonly PointF[] _dest = new PointF[3];
    private bool _animating;
    private long _frame;
    private CustomPages.State _pages;
    private int _shownPage;
    private List<string>? _paintFrom;
    private Color? _paint, _paint2;

    private static volatile string? _replayId;
    private static long _replayAt;

    public static void Replay(string partId)
    {
        Interlocked.Exchange(ref _replayAt, Stopwatch.GetTimestamp());
        _replayId = partId;
    }

    public static IEnumerable<HudWidgetDef> Pieces => HudCatalog.All.Where(d => d.Kind != Kind);

    public static bool CanHold(string? kind) => kind is not null && kind != Kind && HudCatalog.Find(kind) is not null;

    public static List<HudWidgetConfig> Starter() => new()
    {
        Part("el.shift", 0.03, 0.06, 0.94, 0.1),
        Part("el.gear", 0.03, 0.24, 0.3, 0.7),
        Part("el.pedals", 0.36, 0.24, 0.2, 0.7),
        Part("el.delta", 0.6, 0.24, 0.37, 0.3),
        Part("el.value", 0.6, 0.6, 0.37, 0.34, new Dictionary<string, string> { ["src"] = "lapLast", ["look"] = "number" }),
    };

    private static readonly List<HudWidgetConfig> StarterShown = Starter();

    public static HudWidgetConfig Part(string kind, double x, double y, double w, double h, IReadOnlyDictionary<string, string>? options = null)
    {
        var part = new HudWidgetConfig { Id = HudWidgetConfig.NewId(kind), Kind = kind, X = x, Y = y, W = w, H = h };
        if (options is not null && HudCatalog.Find(kind) is { } def)
            foreach (var (key, value) in options)
                if (def.Option(key) is { } option && value != option.Default) part.Options[key] = value;
        part.ClampPart();
        return part;
    }

    public static void Resize(HudWidgetConfig config, double width, double height)
    {
        double oldW = Math.Max(1, config.W), oldH = Math.Max(1, config.H);
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        double dx = width - oldW, dy = height - oldH;
        foreach (var part in config.Parts ?? new())
        {
            if (part.ResizeWith == "stretch") continue;
            string with = part.ResizeWith ?? "none";
            double x = part.X * oldW, y = part.Y * oldH, w = part.W * oldW, h = part.H * oldH;
            if (with is "right" or "br") x += dx;
            if (with is "bottom" or "br") y += dy;
            if (with == "wide") w += dx;
            w = Math.Clamp(w, 1, width);
            h = Math.Clamp(h, 1, height);
            x = Math.Clamp(x, 0, width - w);
            y = Math.Clamp(y, 0, height - h);
            part.X = x / width;
            part.Y = y / height;
            part.W = w / width;
            part.H = h / height;
        }
        config.W = width;
        config.H = height;
    }

    public static IReadOnlyList<HudWidgetConfig> PartsOf(HudWidgetConfig config) => config.Parts ?? StarterShown;

    public static RectangleF Box(HudWidgetConfig part, SizeF size) =>
        new((float)(part.X * size.Width), (float)(part.Y * size.Height), (float)(part.W * size.Width), (float)(part.H * size.Height));

    public static (double W, double H) MinFraction(HudWidgetConfig part, double widgetW, double widgetH)
    {
        var def = HudCatalog.Find(part.Kind);
        double w = Math.Min(1, Math.Max(HudWidgetConfig.MinPart, (def?.MinW ?? 40) / Math.Max(1, widgetW)));
        double h = Math.Min(1, Math.Max(HudWidgetConfig.MinPart, (def?.MinH ?? 30) / Math.Max(1, widgetH)));
        return (w, h);
    }

    public override void Dispose()
    {
        foreach (var part in _parts.Values) part.Dispose();
        _parts.Clear();
        _filler.Dispose();
    }

    private Slot? SlotOf(HudWidgetConfig part)
    {
        if (!CanHold(part.Kind) || HudCatalog.Find(part.Kind) is not { } def) return null;
        if (_parts.TryGetValue(part.Id, out var had) && string.Equals(had.Config.Kind, part.Kind, StringComparison.OrdinalIgnoreCase))
        {
            if (!ReferenceEquals(had.Config, part))
            {
                had.Config = part;
                had.Options = new HudOptions(def, part);
            }
            return had;
        }
        if (_parts.Remove(part.Id, out var old)) old.Dispose();
        var slot = new Slot { Config = part, Widget = def.Create(), Options = new HudOptions(def, part) };
        _parts[part.Id] = slot;
        return slot;
    }

    private static HudView ViewOf(HudView v, HudWidgetConfig part, HudOptions options) =>
        new() { Frame = v.Frame, Race = v.Race, Settings = v.Settings, Config = part, Options = options, Def = HudCatalog.Find(part.Kind)!, Outer = v.Config };

    private static bool Shows(HudWidgetConfig part, HudWidget widget, HudView view) =>
        !view.Def.Hides(part) || widget.HasContent(view);

    public override void Draw(HudPainter p, HudView v)
    {
        var parts = PartsOf(v.Config);
        if (parts.Count == 0)
        {
            if (!p.IsPreview) return;
            p.Panel();
            p.Text("Add parts to this widget", p.Body, p.P.Muted, p.Bounds, HAlign.Center, VAlign.Center);
            return;
        }
        _frame++;
        _animating = false;
        int count = CustomPages.Count(v.Config);
        _shownPage = count <= 1 ? 0 : p.IsPreview ? Math.Clamp(CustomPages.EditingPage(v.Config.Id), 0, count - 1)
            : _pages.Step(CustomPages.AutoPage(v.Config, v), CustomPages.FlipsOf(v.Config.Id), count);
        ReadPaint(v.Config);
        var items = p.Items;
        var regions = p.Regions;
        var overflow = p.Overflow;
        int? background = p.Background;
        var basePalette = p.P;
        p.Items = null;
        p.Regions = null;
        p.Overflow = null;
        _seen.Clear();
        try
        {
            DrawAll(p, v, parts, basePalette, background);
        }
        finally
        {
            p.Items = items;
            p.Regions = regions;
            p.Overflow = overflow;
            p.Background = background;
            p.UseWidget(v.Config);
        }
        if (_parts.Count > _seen.Count)
        {
            _gone.Clear();
            foreach (var id in _parts.Keys)
                if (!_seen.Contains(id)) _gone.Add(id);
            foreach (var id in _gone)
                if (_parts.Remove(id, out var gone)) gone.Dispose();
        }
    }

    private void DrawAll(HudPainter q, HudView v, IReadOnlyList<HudWidgetConfig> parts, HudPalette basePalette, int? background)
    {
        var size = q.Bounds.Size;
        if (v.Config.Fill is { } fill)
        {
            q.Background = background;
            _filler.Fill(q, q.Bounds, fill, null, q.PanelAlpha, MainPaint(basePalette), SecondPaint(basePalette));
        }
        else q.Panel();
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.Hidden || SlotOf(part) is not { } slot) continue;
            _seen.Add(part.Id);
            if (!CustomPages.OnPage(part, _shownPage)) continue;
            var view = ViewOf(v, part, slot.Options);
            if (!Shows(part, slot.Widget, view) || (!q.IsPreview && !PartRules.Met(part, v))) continue;
            var box = q.Snap(Box(part, size));
            if (box.Width < 2 || box.Height < 2) continue;
            bool fresh = slot.DrawnFrame != _frame - 1;
            slot.DrawnFrame = _frame;
            bool colorOn = PartRules.ColorMet(part, v);
            var motion = MotionOf(slot, part, view, fresh, colorOn, q);
            q.Background = part.Background ?? view.Def.Background ?? background;
            int alpha = q.PanelAlpha;
            var target = part.ColorOn ?? "border";
            bool toneBack = colorOn && target is "background" or "all";
            bool toneEdge = colorOn && target is "border" or "bordertext" or "all";
            bool toneText = colorOn && target is "text" or "bordertext" or "all";
            var palette = PaletteFor(basePalette, toneText ? CustomLook.Tone(basePalette, part.ColorTone, true) : null);
            var tone = CustomLook.Tone(palette, part.ColorTone);
            bool ownFill = part.Fill is not null || toneBack;
            bool layered = part.Clip is not null || part.Cropped || motion.Moves;
            if (!layered)
            {
                var state = q.G.Save();
                try
                {
                    q.G.IntersectClip(box);
                    if (part.Fill is { } partFill) _filler.Fill(q, box, partFill, null, alpha, MainPaint(palette), SecondPaint(palette));
                    if (toneBack) q.Fill(box, HudPalette.Alpha(HudPalette.Mix(q.PanelColor, tone, 0.45), Math.Max(alpha, 150)), q.Look.Corner);
                    q.Inset(box.X, box.Y, size.Width - box.Right, size.Height - box.Bottom);
                    if (ownFill) q.Background = 0;
                    PaintPart(q, slot, view, palette);
                }
                finally
                {
                    q.EndInset();
                    q.G.Restore(state);
                }
                if (toneEdge) _filler.Edge(q, box, null, tone, 2);
                continue;
            }
            float h = box.Height, wc = Math.Max(4, box.Width);
            var t0 = q.G.TransformElements;
            var layer = slot.Layer ??= new Layer();
            SizeF layout = new(wc, h);
            float px = t0.M11;
            RectangleF src = new(0, 0, wc * px, h * px), dest = new(0, 0, wc, h);
            if (part.Cropped)
            {
                layout = new SizeF((float)part.FullW, (float)part.FullH);
                float cw = (float)(part.CropW * part.FullW), ch = (float)(part.CropH * part.FullH);
                float fit = Math.Min(wc / cw, h / ch);
                px *= fit;
                src = new RectangleF((float)(part.CropX * part.FullW) * px, (float)(part.CropY * part.FullH) * px, cw * px, ch * px);
                dest = new RectangleF((wc - cw * fit) / 2, (h - ch * fit) / 2, cw * fit, ch * fit);
            }
            var l = BeginLayer(layer, q, basePalette, layout, px);
            l.Background = ownFill ? 0 : q.Background;
            PaintPart(l, slot, view, palette);
            Fills fills = new(part.Fill, toneBack ? HudPalette.Alpha(HudPalette.Mix(q.PanelColor, tone, 0.45), Math.Max(alpha, 150)) : null, alpha,
                MainPaint(palette), SecondPaint(palette), toneEdge ? tone : null);
            Blit(q, layer, box, motion, part.Clip, wc, h, src, dest, fills);
        }
    }

    private readonly record struct Fills(string? Fill, Color? Back, int Alpha, Color Main, Color Second, Color? Edge);

    private static void PaintPart(HudPainter p, Slot slot, HudView view, HudPalette palette)
    {
        p.TitleRowShown = view.Def.Option(TitleRow.Key) is null || view.Options.Bool(TitleRow.Key);
        p.UseWidget(view.Config);
        p.P = palette;
        slot.Widget.Draw(p, view);
    }

    private static HudPainter BeginLayer(Layer layer, HudPainter from, HudPalette palette, SizeF layout, float px)
    {
        px = Math.Max(0.1f, px);
        var g = layer.Surface.Ensure(new Size(Math.Max(1, (int)Math.Ceiling(layout.Width * px)), Math.Max(1, (int)Math.Ceiling(layout.Height * px))));
        var l = layer.Painter;
        l.Simulated = from.Simulated;
        l.IsPreview = from.IsPreview;
        l.CopyMotion(from);
        l.ClassicPreview = from.ClassicPreview;
        l.Begin(g, px, layout, palette, from.Look);
        return l;
    }

    private void Blit(HudPainter q, Layer layer, RectangleF box, PartMotion motion, string? clip, float wc, float h, RectangleF src, RectangleF dest, Fills? fills)
    {
        var l = layer.Painter;
        l.FinishPanels();
        l.End(layer.Surface.Dc, layer.Surface.Size);
        var g = q.G;
        var t0 = g.TransformElements;
        float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2, s = motion.Scale;
        float x0 = box.X, dx = motion.Dx * box.Width * 0.4f;
        var local = new Matrix3x2(s, 0, 0, s, cx + s * (x0 - cx) + dx, cy + s * (box.Y - cy));
        var state = g.Save();
        var interpolation = g.InterpolationMode;
        try
        {
            g.TransformElements = local * t0;
            var area = new RectangleF(0, 0, wc, h);
            if (clip is not null) g.SetClip(_filler.Path(clip, area.Size), CombineMode.Intersect);
            else g.IntersectClip(area);
            int fade = (int)Math.Round(255 * motion.Alpha);
            if (fills is { } f)
            {
                int alpha = f.Alpha * fade / 255;
                if (f.Fill is { } fill) _filler.Fill(q, area, fill, null, alpha, f.Main, f.Second);
                if (f.Back is { } back) g.FillRectangle(q.Brush(HudPalette.Alpha(back, back.A * fade / 255)), area);
            }
            _dest[0] = new PointF(dest.X, dest.Y);
            _dest[1] = new PointF(dest.Right, dest.Y);
            _dest[2] = new PointF(dest.X, dest.Bottom);
            bool exact = Math.Abs(s - 1) < 0.001f && Math.Abs(src.Width - dest.Width * t0.M11) < 0.01f;
            g.InterpolationMode = exact ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            if (fade < 255)
            {
                layer.Matrix.Matrix33 = fade / 255f;
                layer.Fade.SetColorMatrix(layer.Matrix);
                g.DrawImage(layer.Surface.Bitmap!, _dest, src, GraphicsUnit.Pixel, layer.Fade);
            }
            else g.DrawImage(layer.Surface.Bitmap!, _dest, src, GraphicsUnit.Pixel);
            g.ResetClip();
            if (clip is not null || fills?.Edge is not null)
            {
                var edge = fills?.Edge ?? HudPalette.Alpha(HudPalette.Mix(q.P.LineStrong, q.P.Muted, 0.35), Math.Min(210, Math.Max(90, fills?.Alpha ?? 160)));
                _filler.Edge(q, area, clip, HudPalette.Alpha(edge, edge.A * fade / 255), fills?.Edge is not null ? 2 : 1);
            }
        }
        finally
        {
            g.InterpolationMode = interpolation;
            g.Restore(state);
        }
    }

    private PartMotion MotionOf(Slot slot, HudWidgetConfig part, HudView view, bool fresh, bool colorOn, HudPainter p)
    {
        bool wasColor = slot.ColorWas;
        slot.ColorWas = colorOn;
        if (part.Animate is not { } animation || p.ReducedMotion || animation == "flash" && p.NoFlash) return PartMotion.Still;
        long now = Stopwatch.GetTimestamp();
        string trigger = part.AnimateOn ?? "appears";
        bool loop = trigger is "always" or "color";
        switch (trigger)
        {
            case "appears":
                if (fresh && !p.IsPreview) slot.Start = now;
                break;
            case "change":
            {
                string id = part.AnimateSource ?? (part.Options.TryGetValue("src", out var src) ? src : "position");
                var source = PartRules.SourceOf(id);
                double value = source.Get(view) is { } x && double.IsFinite(x) ? Math.Round(x, Decimals(source)) : double.NaN;
                if (!double.IsNaN(slot.LastValue) && !double.IsNaN(value) && value != slot.LastValue && !fresh) slot.Start = now;
                slot.LastValue = value;
                break;
            }
            case "color":
                if (!colorOn) return PartMotion.Still;
                if (!wasColor || slot.Start < 0) slot.Start = now;
                break;
            default:
                if (slot.Start < 0) slot.Start = now;
                break;
        }
        long replay = Interlocked.Read(ref _replayAt);
        if (p.IsPreview && _replayId == part.Id && replay > slot.ReplaySeen)
        {
            slot.ReplaySeen = replay;
            slot.Start = replay;
        }
        if (slot.Start < 0) return PartMotion.Still;
        double t = (now - slot.Start) / (double)Stopwatch.Frequency;
        var motion = CustomLook.Motion(animation, t, loop, p.Look.MotionFeel);
        if (motion.Done) slot.Start = loop ? slot.Start : -1;
        else _animating = true;
        return motion;
    }

    private static int Decimals(ValueSource s) => s.Format switch
    {
        ValueFormat.LapTime => 3,
        ValueFormat.Delta => 2,
        ValueFormat.Clock or ValueFormat.Percent or ValueFormat.Gear => 0,
        _ => s.Decimals,
    };

    private void ReadPaint(HudWidgetConfig w)
    {
        if (ReferenceEquals(_paintFrom, w.PaintColors)) return;
        _paintFrom = w.PaintColors;
        _paint = w.PaintColors is { Count: > 0 } list ? PaintColors.Parse(list[0]) : null;
        _paint2 = w.PaintColors is { Count: > 1 } more ? PaintColors.Parse(more[1]) : null;
    }

    private Color MainPaint(HudPalette pal) => pal.Night ? pal.Accent : _paint ?? pal.Accent;

    private Color SecondPaint(HudPalette pal) => pal.Night ? HudPalette.Mix(pal.Accent, pal.Bg, 0.55) : _paint2 ?? pal.Plum;

    private HudPalette PaletteFor(HudPalette basis, Color? text)
    {
        var paint = basis.Night ? null : _paint;
        if (paint is null && text is null) return basis;
        var key = (basis, paint?.ToArgb() ?? 0, text?.ToArgb() ?? 0);
        if (_palettes.TryGetValue(key, out var palette)) return palette;
        if (_palettes.Count >= 32) _palettes.Clear();
        palette = basis.Copy();
        if (paint is { } c)
        {
            var readable = basis.Dark ? HudPalette.Mix(c, basis.Heading, Luma(c) < 0.25 ? 0.45 : 0.1) : HudPalette.Mix(c, basis.Heading, Luma(c) > 0.6 ? 0.45 : 0.1);
            palette.Accent = c;
            palette.AccentText = readable;
            palette.AccentSoft = HudPalette.Mix(basis.Surface, c, 0.25);
            palette.OnAccent = HudPalette.On(c);
            palette.HighlightEdge = c;
            palette.Highlight = palette.AccentSoft;
        }
        if (text is { } t)
        {
            palette.Text = t;
            palette.Heading = t;
        }
        return _palettes[key] = palette;
    }

    private static double Luma(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

    public override bool HasContent(HudView v)
    {
        foreach (var part in PartsOf(v.Config))
        {
            if (part.Hidden || SlotOf(part) is not { } slot) continue;
            if (Shows(part, slot.Widget, ViewOf(v, part, slot.Options))) return true;
        }
        return false;
    }

    public override bool Animating => _animating;

    public override bool Click(PointF at, HudView v)
    {
        var parts = PartsOf(v.Config);
        var size = new SizeF((float)v.Config.W, (float)v.Config.H);
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            var part = parts[i];
            var box = Box(part, size);
            if (part.Hidden || !CustomPages.OnPage(part, _shownPage) || !box.Contains(at) || SlotOf(part) is not { } slot) continue;
            return slot.Widget.Click(new PointF(at.X - box.X, at.Y - box.Y), ViewOf(v, part, slot.Options));
        }
        return false;
    }
}
