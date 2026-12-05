using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Core.Config;
using Core.Overlay;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud;

internal enum HAlign { Left, Center, Right }

internal enum VAlign { Top, Center, Bottom }

internal sealed class HudPalette
{
    public Color Bg, Surface, SurfaceAlt, Text, Heading, Muted, Faint, Line, LineStrong;
    public Color Accent, AccentText, AccentSoft, OnAccent;
    public Color Good, GoodText, GoodSoft, Warn, WarnText, WarnSoft, Danger, DangerText, DangerSoft, Slate, Plum;
    public bool Dark;
    public Color Player, PlayerText;
    public Color? Highlight, HighlightEdge;
    public Color? BadgeInk;
    public bool Night;
    public float ClassRowDepth = 1;
    public bool SoftBands;
    public Color RowTint => Player;
    public Color PickTint => Highlight ?? Accent;
    public Color Lapping = Color.FromArgb(0xF8, 0x71, 0x71), Lapped = Color.FromArgb(0x60, 0xA5, 0xFA);
    public Color Fastest = Color.FromArgb(0xB0, 0x6B, 0xFF);
    public Color Attack = Hex(0x5AA9FF), Defend = Hex(0xFF8F3D);
    public Color ThrottleInput = Hex(0x3DDC84), BrakeInput = Hex(0xFF3B4E), ClutchInput = Hex(0x4C9AFF), SteerInput = Hex(0xC9D1DE), AbsInput = Hex(0xFFB020);
    public Color InputTrack = Hex(0x1A2130), TraceBack = Hex(0x111725), InputTicks = Hex(0x3A4456), RedZone = Hex(0x4A1622);
    public Color? MapTrack, MapEdge, MapPit, MapCars;

    public static readonly Color FlagGreen = Color.FromArgb(0x1E, 0xA8, 0x4A), FlagYellow = Color.FromArgb(0xFF, 0xD0, 0x1A),
        FlagBlue = Color.FromArgb(0x1F, 0x6F, 0xEB), FlagRed = Color.FromArgb(0xE0, 0x24, 0x24), FlagWhite = Color.FromArgb(0xF2, 0xF2, 0xF2),
        FlagBlack = Color.FromArgb(0x10, 0x10, 0x10), FlagOrange = Color.FromArgb(0xF2, 0x7A, 0x1A);

    public static readonly Color MedalGold = Color.FromArgb(0xE6, 0xB4, 0x22), MedalSilver = Color.FromArgb(0xB8, 0xC0, 0xCC), MedalBronze = Color.FromArgb(0xC2, 0x76, 0x3E);

    private static int _themeAccent;

    public static Color? ThemeAccent
    {
        get => Volatile.Read(ref _themeAccent) is var argb && argb != 0 ? Color.FromArgb(argb) : null;
        set => Volatile.Write(ref _themeAccent, value?.ToArgb() ?? 0);
    }

    public static HudPalette Of(HudAppearance look) => OverlayLooks.Adjust(HudThemes.For(look), look);

    public static HudPalette Default { get; } = new HudPalette
    {
        Dark = true,
        Bg = Hex(0x0F0F0F), Surface = Hex(0x1A1A1A), SurfaceAlt = Hex(0x232323), Text = Hex(0xE2E2E2), Heading = Hex(0xF5F5F5),
        Muted = Hex(0xC4C4C4), Faint = Hex(0xA4A4A4), Line = Hex(0x323232), LineStrong = Hex(0x3A3A3A),
        Accent = Hex(0xFF3B93), AccentText = Hex(0xFF3B93), AccentSoft = Hex(0x2E0E1D), OnAccent = Color.White,
        Good = Hex(0x7FC48E), GoodText = Hex(0x9ED4A8), GoodSoft = Hex(0x24352A), Warn = Hex(0xE8B04A), WarnText = Hex(0xF2CC80), WarnSoft = Hex(0x3A3020),
        Danger = Hex(0xE5484D), DangerText = Hex(0xF07C7F), DangerSoft = Hex(0x42201F), Slate = Hex(0x7A7A7A), Plum = Hex(0xA855F7),
        Player = Hex(0x2E0E1D), PlayerText = Hex(0xFFFFFF), Highlight = Hex(0x2E0E1D), HighlightEdge = Hex(0xFF3B93), SoftBands = true,
        InputTrack = Hex(0x2A2A2A), TraceBack = Hex(0x171717), InputTicks = Hex(0x444444), RedZone = Hex(0x4A1E22), MapTrack = Hex(0x6A6A6A),
    };

    public static HudPalette Classic { get; } = new HudPalette
    {
        Dark = true,
        Bg = Hex(0x1E1E1E), Surface = Hex(0x161616), SurfaceAlt = Hex(0x303030), Text = Hex(0xE2E2E2), Heading = Hex(0xF5F5F5),
        Muted = Hex(0xC4C4C4), Faint = Hex(0xA4A4A4), Line = Hex(0x333333), LineStrong = Hex(0x3C3C3C),
        Accent = Hex(0xDB156B), AccentText = Hex(0xF5559A), AccentSoft = Hex(0x3A3A3A), OnAccent = Color.White,
        Good = Hex(0x7FC48E), GoodText = Hex(0x9ED4A8), GoodSoft = Hex(0x24352A), Warn = Hex(0xE8B04A), WarnText = Hex(0xF2CC80), WarnSoft = Hex(0x3A3020),
        Danger = Hex(0xE5484D), DangerText = Hex(0xF07C7F), DangerSoft = Hex(0x42201F), Slate = Hex(0x7A7A7A), Plum = Hex(0xA855F7),
        Player = Hex(0xDB156B), PlayerText = Hex(0xFFFFFF), Highlight = Hex(0x6A6A6A), HighlightEdge = Hex(0xDB156B), SoftBands = true,
        InputTrack = Hex(0x2A2A2A), TraceBack = Hex(0x171717), InputTicks = Hex(0x444444), RedZone = Hex(0x4A1E22),
    };

    private static Color Hex(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (int)Math.Round(a.A + (b.A - a.A) * t), (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));

    public static Color Alpha(Color c, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), c.R, c.G, c.B);

    public static Color Deep(Color c, float lightness, float saturation = 0.9f)
    {
        float h = c.GetHue() / 360f, sat = c.GetSaturation() > 0.05f ? saturation : 0, q = lightness < 0.5f ? lightness * (1 + sat) : lightness + sat - lightness * sat, pp = 2 * lightness - q;
        static float Channel(float p, float q, float t)
        {
            t = t < 0 ? t + 1 : t > 1 ? t - 1 : t;
            return t < 1 / 6f ? p + (q - p) * 6 * t : t < 0.5f ? q : t < 2 / 3f ? p + (q - p) * (2 / 3f - t) * 6 : p;
        }
        static int Byte(float v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return Color.FromArgb(c.A, Byte(Channel(pp, q, h + 1 / 3f)), Byte(Channel(pp, q, h)), Byte(Channel(pp, q, h - 1 / 3f)));
    }

    public HudPalette Copy() => (HudPalette)MemberwiseClone();

    public HudPalette Vivid()
    {
        var v = (HudPalette)MemberwiseClone();
        static Color Pop(Color c, float light) => c.GetSaturation() < 0.15f ? c : Deep(c, light, Math.Max(c.GetSaturation(), 0.9f));
        v.Good = Pop(Good, 0.55f); v.GoodText = Pop(GoodText, 0.66f);
        v.Warn = Pop(Warn, 0.56f); v.WarnText = Pop(WarnText, 0.68f);
        v.Danger = Pop(Danger, 0.58f); v.DangerText = Pop(DangerText, 0.68f);
        v.Fastest = Pop(Fastest, 0.66f); v.Plum = Pop(Plum, 0.64f);
        v.Lapping = Pop(Lapping, 0.64f); v.Lapped = Pop(Lapped, 0.64f);
        v.Attack = Pop(Attack, 0.62f); v.Defend = Pop(Defend, 0.58f);
        v.ThrottleInput = Pop(ThrottleInput, 0.55f); v.BrakeInput = Pop(BrakeInput, 0.58f);
        v.ClutchInput = Pop(ClutchInput, 0.62f); v.AbsInput = Pop(AbsInput, 0.58f);
        return v;
    }

    public static Color On(Color bg) => 0.2126 * Lin(bg.R) + 0.7152 * Lin(bg.G) + 0.0722 * Lin(bg.B) > 0.22 ? Color.FromArgb(0x12, 0x12, 0x12) : Color.White;

    private static double Lin(int v) { double c = v / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
}

internal sealed partial class HudPainter : IDisposable
{
    private const int MaxCached = 256;
    private readonly Dictionary<int, SolidBrush> _brushes = new();
    private readonly Dictionary<(int, float), Pen> _pens = new();
    private readonly Dictionary<(float, bool), Font> _fonts = new();
    private readonly Dictionary<(Font, string), float> _widths = new(FontText.Instance);
    private readonly Dictionary<(Font, string[]), float> _widest = new(FontSamples.Instance);
    private readonly StringFormat[] _formats = new StringFormat[18];
    private readonly Dictionary<(int, float), Pen> _flatPens = new();
    private readonly Bitmap _measureBitmap = new(1, 1);
    private readonly Graphics _measure;
    private float _textScale = 1;

    public HudPainter()
    {
        _measure = Graphics.FromImage(_measureBitmap);
        _measure.TextRenderingHint = TextRenderingHint.AntiAlias;
        _measure.TextContrast = 0;
    }

    private sealed class FontText : IEqualityComparer<(Font Font, string Text)>
    {
        public static readonly FontText Instance = new();

        public bool Equals((Font Font, string Text) a, (Font Font, string Text) b) => ReferenceEquals(a.Font, b.Font) && string.Equals(a.Text, b.Text, StringComparison.Ordinal);

        public int GetHashCode((Font Font, string Text) key) => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Font), key.Text.GetHashCode());
    }

    private sealed class FontSamples : IEqualityComparer<(Font Font, string[] Samples)>
    {
        public static readonly FontSamples Instance = new();

        public bool Equals((Font Font, string[] Samples) a, (Font Font, string[] Samples) b) => ReferenceEquals(a.Font, b.Font) && ReferenceEquals(a.Samples, b.Samples);

        public int GetHashCode((Font Font, string[] Samples) key) =>
            HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Font), System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Samples));
    }

    private sealed class FontTextWidth : IEqualityComparer<(Font Font, string Text, int Width)>
    {
        public static readonly FontTextWidth Instance = new();

        public bool Equals((Font Font, string Text, int Width) a, (Font Font, string Text, int Width) b) =>
            ReferenceEquals(a.Font, b.Font) && a.Width == b.Width && string.Equals(a.Text, b.Text, StringComparison.Ordinal);

        public int GetHashCode((Font Font, string Text, int Width) key) =>
            HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Font), key.Text.GetHashCode(), key.Width);
    }

    public const int ClearTypeAlpha = 190;

    private Graphics _g = null!;

    public Graphics G
    {
        get
        {
            _paintedAnywhere = true;
            return _g;
        }
    }
    public HudPalette P { get; set; } = HudPalette.Default;
    public HudAppearance Look { get; private set; } = new();
    public RectangleF Bounds { get; private set; }
    public float Density { get; private set; } = 1;
    public bool Simulated { get; set; }
    public bool ReducedMotion => Look.ReducedMotion || _still;

    public List<(string Key, string Id, RectangleF Box)>? Items { get; set; }

    public void Item(string key, string id, RectangleF box) => Items?.Add((key, id, new RectangleF(box.X + _inset.X, box.Y + _inset.Y, box.Width, box.Height)));

    public void Arrange(HudView v, string group, RectangleF area, bool row, float gap, string[] ids, ReadOnlySpan<float> sizes, Span<RectangleF> boxes)
    {
        HudArrange.Lay(area, row, gap, v.Options.Arranged(group, ids), sizes, boxes, row && _style.Mirror, !row && TitleBelow ? Array.IndexOf(ids, "title") : -1);
        if (Items is null) return;
        for (int i = 0; i < ids.Length; i++)
            if (boxes[i].Width > 0 && boxes[i].Height > 0) Item(HudArrange.Prefix + group, ids[i], boxes[i]);
    }

    public List<(string Id, RectangleF Box)>? Regions { get; set; }

    public void Region(string id, RectangleF box) => Regions?.Add((id, new RectangleF(box.X + _inset.X, box.Y + _inset.Y, box.Width, box.Height)));

    private PointF _inset, _far;
    private SizeF _layout;
    private readonly Stack<(PointF Inset, PointF Far, RectangleF Outer, PointF Step)> _insets = new();

    public void Inset(float left, float top, float right, float bottom)
    {
        _insets.Push((_inset, _far, Bounds, new PointF(left, top)));
        if (left == 0 && top == 0 && right == 0 && bottom == 0) return;
        _g.TranslateTransform(left, top);
        _inset = new PointF(_inset.X + left, _inset.Y + top);
        _far = new PointF(_far.X + right, _far.Y + bottom);
        Bounds = new RectangleF(0, 0, Bounds.Width - left - right, Bounds.Height - top - bottom);
    }

    public RectangleF EndInset()
    {
        if (_insets.Count == 0) return Bounds;
        var (inset, far, outer, step) = _insets.Pop();
        if (step != PointF.Empty) _g.TranslateTransform(-step.X, -step.Y);
        _inset = inset;
        _far = far;
        Bounds = outer;
        return Bounds;
    }

    public SizeF? Needed { get; private set; }

    public bool Spilled { get; private set; }

    public bool DroppedParts { get; set; }

    public float MinWidth { get; private set; }

    public void NeedBelow(RectangleF area, float content) => Need(Bounds.Width, area.Y + content + Math.Max(0, Bounds.Bottom - area.Bottom));

    public float LeastHeight { get; private set; }

    public void NeedAtLeast(float height) => LeastHeight = Math.Max(LeastHeight, MathF.Ceiling(height + _inset.Y + _far.Y));

    public void NeedWidth(float width) => MinWidth = Math.Max(MinWidth, MathF.Ceiling(width + _inset.X + _far.X));

    public void Need(float width, float height)
    {
        var abs = new SizeF(MathF.Ceiling(width + _inset.X + _far.X), MathF.Ceiling(height + _inset.Y + _far.Y));
        Needed = Needed is { } had ? new SizeF(Math.Max(had.Width, abs.Width), Math.Max(had.Height, abs.Height)) : abs;
    }

    public bool IsPreview { get; set; }

    public bool FillHeight { get; set; }

    public bool PlaysEntrances { get; set; }

    public List<(string Key, string Id)>? Overflow { get; set; }

    public Font Tiny => Font(10f, false);
    public Font Label => LabelFont(10.5f);
    public Font Small => Font(11.5f, false);
    public Font SmallBold => Font(11.5f, true);
    public Font Body => Font(13.5f, false);
    public Font Bold => Font(13.5f, true);
    public Font Big => Font(20f, true);
    public Font Huge => Font(34f, true);

    public void Begin(Graphics g, float scale, SizeF layoutSize, HudPalette palette, HudAppearance look)
    {
        _g = g;
        P = palette;
        Terminal = TerminalLook && ClassicPreview != true;
        if (Terminal) P = palette = VividOf(palette);
        _basePalette = palette;
        look = Terminal ? TerminalOf(look) : look.Corner == 0 ? ClassicOf(look) : look;
        _frameLook = look;
        _frameTextScale = look.FontScale / 100f * ReadableScaleOf(look);
        _frameDensity = look.Density switch { HudDensity.Compact => 0.8f, HudDensity.Expanded => 1.25f, _ => 1f };
        ApplyStyle();
        UseFace(look.Font);
        _scale = scale > 0 ? scale : 1;
        Background = null;
        g.ResetTransform();
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.TextContrast = 0;
        g.ScaleTransform(scale, scale);
        Bounds = new RectangleF(0, 0, layoutSize.Width, layoutSize.Height);
        _layout = layoutSize;
        _inset = PointF.Empty;
        _far = PointF.Empty;
        _insets.Clear();
        Needed = null;
        DrewTitle = false;
        LeastHeight = 0;
        Spilled = false;
        DroppedParts = false;
        MinWidth = 0;
        Items?.Clear();
        _panels.Clear();
        _lastPanelBottom = _panelBottom;
        _panelBottom = 0;
        _fresh.Clear();
        _loose.Clear();
        _paintedAnywhere = false;
        _sharp.Clear();
        Regions?.Clear();
        Overflow?.Clear();
        Rolling = false;
        RuleEdge = null;
        _panelUnion = RectangleF.Empty;
    }

    private float _scale = 1;

    private HudPalette _basePalette = HudPalette.Default;

    private HudPalette? _vividFrom, _vivid;

    private HudPalette VividOf(HudPalette palette)
    {
        if (ReferenceEquals(palette, _vividFrom) && _vivid is not null) return _vivid;
        _vividFrom = palette;
        return _vivid = palette.Vivid();
    }

    private HudFace _face = HudFonts.Face(HudFonts.Saira);

    public string FaceId => _face.Id;

    public void UseFace(string? id)
    {
        var face = HudFonts.Face(id);
        if (ReferenceEquals(face, _face)) return;
        ClearFonts();
        foreach (var x in _display.Values) x.Path.Dispose();
        _display.Clear();
        _face = face;
    }

    public void UseWidget(HudWidgetConfig config)
    {
        var style = HudStyle.Of(config);
        if (!ReferenceEquals(style, _style))
        {
            _style = style;
            _caps.Clear();
            _titles.Clear();
        }
        ApplyStyle();
        P = StyledPalette(_basePalette);
        UseFace(Terminal ? HudFonts.Mono : config.Font ?? _frameLook.Font);
        UseExtraFaces(_style.LabelFont, _style.NumberFont);
    }

    public static bool TerminalLook { get; set; }

    public bool Terminal { get; private set; }

    public bool? ClassicPreview { get; set; }

    private readonly HudAppearance _classicLook = new();

    private HudAppearance ClassicOf(HudAppearance look)
    {
        var t = _classicLook;
        t.Colors = look.Colors;
        t.Custom = look.Custom;
        t.Classic = look.Classic;
        t.Background = look.Background;
        t.FontScale = look.FontScale;
        t.Density = look.Density;
        t.ReducedMotion = look.ReducedMotion;
        t.Corner = 8;
        t.Outline = look.Outline;
        t.Font = look.Font;
        look.CopyOverlayLooksTo(t);
        return t;
    }

    private readonly HudAppearance _terminalLook = new();

    private HudAppearance TerminalOf(HudAppearance look)
    {
        var t = _terminalLook;
        t.Colors = look.Colors;
        t.Custom = look.Custom;
        t.Background = look.Background;
        t.FontScale = look.FontScale;
        t.Density = look.Density;
        t.ReducedMotion = look.ReducedMotion;
        t.Corner = 0;
        t.Outline = false;
        t.Font = HudFonts.Mono;
        look.CopyOverlayLooksTo(t);
        return t;
    }

    public void Plate(RectangleF r)
    {
        r = Snap(r);
        if (r.Width <= 1 || r.Height <= 1) return;
        if (PanelAlpha > 0) FillFresh(Brush(HudPalette.Alpha(PanelColor, PanelAlpha)), r);
        PanelEdge(r);
    }

    private void PanelEdge(RectangleF r)
    {
        int edge = Math.Min(210, PanelAlpha);
        if (edge <= 0) return;
        Painted(r, 1);
        var pen = Pen(HudPalette.Alpha(HudPalette.Mix(P.LineStrong, P.Muted, 0.35), edge), 1);
        var t = _g.TransformElements;
        float l = MathF.Floor((t.M31 + r.Left * t.M11)) + 0.5f, top = MathF.Floor((t.M32 + r.Top * t.M22)) + 0.5f;
        float rt = MathF.Ceiling((t.M31 + r.Right * t.M11)) - 0.5f, b = MathF.Ceiling((t.M32 + r.Bottom * t.M22)) - 0.5f;
        _g.ResetTransform();
        _g.DrawRectangle(pen, l, top, rt - l, b - top);
        _g.TransformElements = t;
    }

    private Pen? _bandPen;
    private int _bandArgb;

    public void TerminalBand(RectangleF r, string label, Color ink, string? pattern)
    {
        r = Snap(r);
        FillFresh(Brush(HudPalette.Alpha(PanelColor, Math.Max(PanelAlpha, 220))), r);
        if (_bandPen is null || _bandArgb != ink.ToArgb())
        {
            _bandPen?.Dispose();
            _bandArgb = ink.ToArgb();
            _bandPen = new Pen(ink, 1) { DashPattern = new[] { 3f, 3f } };
        }
        var t = _g.TransformElements;
        float l = MathF.Floor(t.M31 + r.Left * t.M11) + 0.5f, top = MathF.Floor(t.M32 + r.Top * t.M22) + 0.5f;
        float rt = MathF.Ceiling(t.M31 + r.Right * t.M11) - 0.5f, b = MathF.Ceiling(t.M32 + r.Bottom * t.M22) - 0.5f;
        _g.ResetTransform();
        _g.DrawRectangle(_bandPen, l, top, rt - l, b - top);
        _g.TransformElements = t;

        var font = Font(12.5f, true);
        string text = Caps(label);
        float open = Measure("[ ", font), close = Measure(" ]", font), mid = Measure(text, font);
        float whole = open + mid + close, x = r.X + (r.Width - whole) / 2;
        Text("[ ", font, P.Muted, new RectangleF(x, r.Y, open + 1, r.Height), HAlign.Left, VAlign.Center, false);
        Text(text, font, ink, new RectangleF(x + open, r.Y, mid + 2, r.Height), HAlign.Left, VAlign.Center, false);
        Text(" ]", font, P.Muted, new RectangleF(x + open + mid, r.Y, close + 1, r.Height), HAlign.Left, VAlign.Center, false);
        if (pattern is null) return;
        var small = Font(11f, true);
        float cell = Measure(pattern, small), pad = 8;
        if (cell <= 0) return;
        int n = (int)MathF.Floor((x - r.X - 2 * pad) / cell);
        if (n < 1) return;
        string run = string.Concat(Enumerable.Repeat(pattern, n));
        var dim = HudPalette.Alpha(ink, 150);
        Text(run, small, dim, new RectangleF(r.X + pad, r.Y, n * cell + 2, r.Height), HAlign.Left, VAlign.Center, false);
        Text(run, small, dim, new RectangleF(r.Right - pad - n * cell - 2, r.Y, n * cell + 2, r.Height), HAlign.Right, VAlign.Center, false);
    }


    public int? Background { get; set; }

    public float Snap(float v) => MathF.Round(v * _scale) / _scale;

    public float PixelScale => _scale;

    public RectangleF Snap(RectangleF r)
    {
        float l = Snap(r.Left), t = Snap(r.Top), rt = Snap(r.Right), b = Snap(r.Bottom);
        return RectangleF.FromLTRB(l, t, Math.Max(rt, l + 1 / _scale), Math.Max(b, t + 1 / _scale));
    }

    private float SnapLine(float v, float width)
    {
        float w = MathF.Max(1, MathF.Round(width * _scale));
        float d = v * _scale;
        return (w % 2 == 1 ? MathF.Floor(d) + 0.5f : MathF.Round(d)) / _scale;
    }

    private readonly Dictionary<Font, Font> _boldOf = new(ReferenceEqualityComparer.Instance);

    public Font BoldOf(Font font)
    {
        if (_boldOf.TryGetValue(font, out var known)) return known;
        var bold = font;
        foreach (var (key, value) in _fonts)
            if (ReferenceEquals(value, font)) { bold = key.Item1 > 0 ? Font(key.Item1, true) : font; break; }
        return _boldOf[font] = bold;
    }

    public Font Font(float px, bool bold)
    {
        px = MathF.Round(px * 2) / 2;
        var key = (px, bold);
        if (_fonts.TryGetValue(key, out var f)) return f;
        bool heavy = bold || Look.Readable;
        f = heavy ? new Font(_face.Semibold, px * _textScale, _face.SemiboldStyle, GraphicsUnit.Pixel) : new Font(_face.Regular, px * _textScale, FontStyle.Regular, GraphicsUnit.Pixel);
        _fonts[key] = f;
        _fontSpecs[f] = (px * _textScale, heavy, _face.Text);
        return f;
    }

    private readonly Dictionary<Font, float> _lineHeights = new(ReferenceEqualityComparer.Instance), _textHeights = new(ReferenceEqualityComparer.Instance);

    public float LineHeight(Font font) => _lineHeights.TryGetValue(font, out var h) ? h : _lineHeights[font] = font.Height;

    private float TextHeight(Font font) => _textHeights.TryGetValue(font, out var h) ? h : _textHeights[font] = font.GetHeight();

    private Font LabelFont(float px)
    {
        var key = (-px, false);
        if (_fonts.TryGetValue(key, out var f)) return f;
        var face = _labelFace ?? _face;
        f = new Font(face.Semibold, px * _textScale, face.SemiboldStyle, GraphicsUnit.Pixel);
        _fonts[key] = f;
        _fontSpecs[f] = (px * _textScale, true, face.Text);
        return f;
    }

    public string LabelText(string label) => StyledLabel(label, true);

    private readonly Dictionary<string, string> _caps = new(), _titles = new();

    private string Caps(string label) => StyledLabel(label, false);

    private string StyledLabel(string label, bool hidable)
    {
        SeenLabels?.Add(label);
        var known = hidable ? _caps : _titles;
        if (known.TryGetValue(label, out var c)) return c;
        if (known.Count >= 512) known.Clear();
        return known[label] = Cased(label, hidable);
    }

    private readonly Dictionary<Font, float> _ascents = new(ReferenceEqualityComparer.Instance);

    public float Ascent(Font font)
    {
        if (_ascents.TryGetValue(font, out var a)) return a;
        var family = font.FontFamily;
        return _ascents[font] = font.Size * family.GetCellAscent(font.Style) / family.GetEmHeight(font.Style);
    }

    public SolidBrush Brush(Color c)
    {
        int argb = c.ToArgb();
        if (_brushes.TryGetValue(argb, out var b)) return b;
        if (_brushes.Count >= MaxCached) { foreach (var x in _brushes.Values) x.Dispose(); _brushes.Clear(); }
        return _brushes[argb] = new SolidBrush(c);
    }

    public Pen Pen(Color c, float width = 1)
    {
        var key = (c.ToArgb(), width);
        if (_pens.TryGetValue(key, out var p)) return p;
        if (_pens.Count >= MaxCached) { foreach (var x in _pens.Values) x.Dispose(); _pens.Clear(); }
        return _pens[key] = new Pen(c, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
    }

    public Pen FlatPen(Color c, float width)
    {
        var key = (c.ToArgb(), width);
        if (_flatPens.TryGetValue(key, out var p)) return p;
        if (_flatPens.Count >= MaxCached) { foreach (var x in _flatPens.Values) x.Dispose(); _flatPens.Clear(); }
        return _flatPens[key] = new Pen(c, width) { LineJoin = LineJoin.Miter, StartCap = LineCap.Flat, EndCap = LineCap.Flat };
    }

    private StringFormat Format(HAlign h, VAlign v, bool ellipsis)
    {
        int i = (int)h * 6 + (int)v * 2 + (ellipsis ? 1 : 0);
        if (_formats[i] is { } f) return f;
        f = (StringFormat)StringFormat.GenericTypographic.Clone();
        f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
        f.Alignment = h switch { HAlign.Center => StringAlignment.Center, HAlign.Right => StringAlignment.Far, _ => StringAlignment.Near };
        f.LineAlignment = v switch { VAlign.Center => StringAlignment.Center, VAlign.Bottom => StringAlignment.Far, _ => StringAlignment.Near };
        f.Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None;
        return _formats[i] = f;
    }

    public void Text(string text, Font font, Color color, RectangleF box, HAlign h = HAlign.Left, VAlign v = VAlign.Center, bool ellipsis = true)
    {
        if (text.Length == 0 || box.Width <= 0) return;
        if (ellipsis && Measure(text, font) > box.Width + 0.5f) text = Trimmed(text, font, box.Width);
        if (text.Length == 0) return;
        float lh = TextHeight(font);
        float top = v switch { VAlign.Center => box.Y + (box.Height - lh) / 2, VAlign.Bottom => box.Bottom - lh, _ => box.Y };
        if (top + _inset.Y < -0.5f || top + lh * 0.8f + _inset.Y > _layout.Height + 0.5f) Spilled = true;
        if (_style.Digits == HudDigits.Segment && HudStyle.Segmentable(text))
        {
            SegmentText(text, font, color, box, h, top);
            return;
        }
        if (_roll && RollOf(box.X, top, font, 0, text) is { Old: { } old } roll)
        {
            var clip = new RectangleF(box.X, top - 1, box.Width, lh + 2);
            float k = roll.K;
            TextRun(old, font, HudPalette.Alpha(color, (int)(color.A * (1 - k))), box, h, top - k * lh, lh, clip);
            TextRun(text, font, HudPalette.Alpha(color, (int)(color.A * k)), box, h, top + (1 - k) * lh, lh, clip);
            return;
        }
        TextRun(text, font, color, box, h, top, lh, null);
    }

    private void TextRun(string text, Font font, Color color, RectangleF box, HAlign h, float top, float lh, RectangleF? clip)
    {
        if (SharpText.Available && _fontSpecs.TryGetValue(font, out var spec))
        {
            float x = h == HAlign.Left ? Snap(box.X) : box.X, right = h == HAlign.Right ? Snap(box.Right) : box.Right;
            var align = h switch { HAlign.Center => TextAlign.Center, HAlign.Right => TextAlign.Right, _ => TextAlign.Left };
            var at = new RectangleF((x + _inset.X) * _scale, (Snap(top) + _inset.Y) * _scale, (right - x) * _scale, (lh + 2) * _scale);
            var cut = clip is { } c ? new RectangleF((c.X + _inset.X) * _scale, (c.Y + _inset.Y) * _scale, c.Width * _scale, c.Height * _scale) : RectangleF.Empty;
            SharpRun(text, spec.Size * _scale, spec.Bold ? SharpText.Semibold : SharpText.Regular, color, at, align, FaceFor(text, spec.Face), clip: cut);
            if (_style.Digits == HudDigits.Slashed && clip is null) SlashZeros(text, font, color, x, right, Snap(top), h);
            return;
        }
        var hint = PanelAlpha >= ClearTypeAlpha ? TextRenderingHint.ClearTypeGridFit : TextRenderingHint.AntiAlias;
        if (G.TextRenderingHint != hint) G.TextRenderingHint = hint;
        G.PixelOffsetMode = PixelOffsetMode.None;
        float left = h == HAlign.Left ? Snap(box.X) : box.X, width = box.Right - left;
        if (h == HAlign.Right) width = Snap(box.Right) - left;
        GraphicsState? state = null;
        if (clip is { } within)
        {
            state = G.Save();
            G.IntersectClip(within);
        }
        G.DrawString(text, font, Brush(color), new RectangleF(left, Snap(top), width, lh + 2), Format(h, VAlign.Top, false));
        if (state is not null) G.Restore(state);
        G.PixelOffsetMode = PixelOffsetMode.Half;
    }

    private readonly Dictionary<(Font, string, int), string> _trimmed = new(FontTextWidth.Instance);

    private string Trimmed(string text, Font font, float width)
    {
        var key = (font, text, (int)width);
        if (_trimmed.TryGetValue(key, out var done)) return done;
        if (_trimmed.Count >= 512) _trimmed.Clear();
        int lo = 0, hi = text.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (Measure(text[..mid].TrimEnd() + "…", font) <= width + 0.5f) lo = mid; else hi = mid - 1;
        }
        string fitted = lo > 0 ? text[..lo].TrimEnd() + "…" : Measure("…", font) <= width + 0.5f ? "…" : "";
        return _trimmed[key] = fitted;
    }

    public float Widest(string[] samples, Font font)
    {
        var key = (font, samples);
        if (_widest.TryGetValue(key, out var known)) return known;
        if (_widest.Count >= 64) _widest.Clear();
        float most = 0;
        foreach (var s in samples) most = Math.Max(most, Measure(s, font));
        return _widest[key] = most;
    }

    private readonly Dictionary<string, (float Last, float Now)> _cellWidths = new(StringComparer.Ordinal);

    public void SeeCell(string column, float width)
    {
        var seen = _cellWidths.GetValueOrDefault(column);
        if (width > seen.Now) _cellWidths[column] = (seen.Last, width);
    }

    public float CellWidth(string column) => _cellWidths.TryGetValue(column, out var seen) ? Math.Max(seen.Last, seen.Now) : 0;

    public float NextCellWidth(string column)
    {
        if (!_cellWidths.TryGetValue(column, out var seen)) return 0;
        if (seen.Now <= 0) return seen.Last;
        _cellWidths[column] = (seen.Now, 0);
        return seen.Now;
    }

    public float Measure(string text, Font font)
    {
        if (text.Length == 0) return 0;
        var key = (font, text);
        if (_widths.TryGetValue(key, out var w)) return w;
        if (_widths.Count >= 2048) _widths.Clear();
        if (_fontSpecs.TryGetValue(font, out var spec) && SharpText.Measure(text, spec.Size, spec.Bold ? SharpText.Semibold : SharpText.Regular, FaceFor(text, spec.Face)) is var sharp and >= 0) return _widths[key] = sharp;
        w = _measure.MeasureString(text, font, PointF.Empty, Format(HAlign.Left, VAlign.Top, false)).Width;
        return _widths[key] = w;
    }

    public void Panel() => Panel(Bounds);

    private readonly List<(RectangleF Box, Color Color)> _panels = new();

    private float _panelBottom, _lastPanelBottom;

    public void Panel(RectangleF r)
    {
        int alpha = PanelAlpha;
        float radius = Look.Corner;
        r = Snap(r);
        if (r.Width <= 1 || r.Height <= 1) return;
        float bottom = r.Bottom + _inset.Y;
        _panelBottom = Math.Max(_panelBottom, bottom);
        var absolute = new RectangleF(r.X + _inset.X, r.Y + _inset.Y, r.Width, r.Height);
        _panelUnion = _panelUnion.IsEmpty ? absolute : RectangleF.Union(_panelUnion, absolute);
        if (FillHeight && _lastPanelBottom > 0 && Math.Abs(bottom - _lastPanelBottom) < 1 && Bounds.Bottom - r.Bottom > 1)
            r = RectangleF.FromLTRB(r.Left, r.Top, r.Right, Bounds.Bottom);
        bool own = OwnFill;
        if (Terminal && !ShapedInTerminal)
        {
            if (alpha > 0) FillFresh(own ? StyleBrush(r, alpha) : Brush(HudPalette.Alpha(PanelColor, alpha)), r);
            if (_style.Border == HudBorder.Default) PanelEdge(r);
            else StyleBorder(r, 0);
            return;
        }
        bool lined = Look.Outline && _style.Border == HudBorder.Default && !_skipOutline;
        if (radius <= 0.5f && !_cut)
        {
            if (alpha > 0) FillFresh(own ? StyleBrush(r, alpha) : PanelBrush(r.Y, r.Height, alpha), r);
            if (lined) _panels.Add((new RectangleF(r.X + _inset.X, r.Y + _inset.Y, r.Width, r.Height), HudPalette.Alpha(P.LineStrong, Math.Max(60, alpha * 2 / 3))));
            PanelSheen(r, alpha, 0);
            StyleBorder(r, 0);
            return;
        }
        var shape = new SizeF(r.Width - 1, r.Height - 1);
        var path = Shape(shape, radius, _cut);
        float ox = r.X + 0.5f, oy = r.Y + 0.5f;
        G.TranslateTransform(ox, oy);
        Color? outline = lined ? HudPalette.Alpha(P.LineStrong, Math.Max(60, alpha * 2 / 3)) : null;
        if (own || !StampPanel(path, shape, _cut ? -radius : radius, alpha, outline))
        {
            if (alpha > 0) G.FillPath(own ? StyleBrush(new RectangleF(0, 0, shape.Width, shape.Height), alpha) : PanelBrush(0, shape.Height, alpha), path);
            if (outline is { } line) G.DrawPath(Pen(line, 1), path);
        }
        G.TranslateTransform(-ox, -oy);
        PanelSheen(r, alpha, radius);
        StyleBorder(r, radius);
    }

    private readonly record struct StampKey(float W, float H, float Radius, int Alpha, int Top, int Bottom, int Outline, float Scale, float X, float Y);

    private const int MaxStamps = 16;
    private readonly Dictionary<StampKey, Bitmap?> _stamps = new();

    private bool StampPanel(GraphicsPath path, SizeF shape, float radius, int alpha, Color? outline)
    {
        var t = _g.TransformElements;
        if (t.M12 != 0 || t.M21 != 0 || t.M11 != t.M22 || t.M11 <= 0) return false;
        float s = t.M11;
        int margin = (int)MathF.Ceiling(s) + 2;
        int ix = (int)MathF.Floor(t.M31) - margin, iy = (int)MathF.Floor(t.M32) - margin;
        float fx = t.M31 - ix, fy = t.M32 - iy;
        var key = new StampKey(MathF.Round(shape.Width, 1), MathF.Round(shape.Height, 1), MathF.Round(radius, 1), alpha,
            HudPalette.Alpha(PanelTop, alpha).ToArgb(), HudPalette.Alpha(PanelColor, alpha).ToArgb(), outline?.ToArgb() ?? 0, s, fx, fy);
        if (!_stamps.TryGetValue(key, out var stamp))
        {
            if (_stamps.Count >= MaxStamps) ClearStamps();
            _stamps[key] = null;
            return false;
        }
        if (stamp is null)
        {
            int w = (int)MathF.Ceiling(shape.Width * s + fx) + margin, h = (int)MathF.Ceiling(shape.Height * s + fy) + margin;
            stamp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var sg = Graphics.FromImage(stamp))
            {
                sg.SmoothingMode = _g.SmoothingMode;
                sg.PixelOffsetMode = _g.PixelOffsetMode;
                sg.CompositingQuality = _g.CompositingQuality;
                sg.TranslateTransform(fx, fy);
                sg.ScaleTransform(s, s);
                if (alpha > 0) sg.FillPath(PanelBrush(0, shape.Height, alpha), path);
                if (outline is { } line) sg.DrawPath(Pen(line, 1), path);
            }
            _stamps[key] = stamp;
        }
        var interpolation = _g.InterpolationMode;
        _g.ResetTransform();
        _g.InterpolationMode = InterpolationMode.NearestNeighbor;
        _g.DrawImage(stamp, new Rectangle(ix, iy, stamp.Width, stamp.Height), 0, 0, stamp.Width, stamp.Height, GraphicsUnit.Pixel);
        _g.InterpolationMode = interpolation;
        _g.TransformElements = t;
        return true;
    }

    private void ClearStamps()
    {
        foreach (var stamp in _stamps.Values) stamp?.Dispose();
        _stamps.Clear();
    }

    private readonly Dictionary<(float, float, int, int), LinearGradientBrush> _panelBrushes = new();

    public Color PanelTop => HudPalette.Mix(PanelColor, P.Dark ? Color.White : Color.Black, P.Dark ? 0.065 : 0.02);

    private Brush PanelBrush(float y, float height, int alpha)
    {
        var top = HudPalette.Alpha(PanelTop, alpha);
        var bottom = HudPalette.Alpha(PanelColor, alpha);
        var key = (MathF.Round(y, 1), MathF.Round(height, 1), top.ToArgb(), bottom.ToArgb());
        if (_panelBrushes.TryGetValue(key, out var brush)) return brush;
        if (_panelBrushes.Count >= 64) { foreach (var b in _panelBrushes.Values) b.Dispose(); _panelBrushes.Clear(); }
        brush = new LinearGradientBrush(new PointF(0, key.Item1 - 0.5f), new PointF(0, key.Item1 + Math.Max(1, key.Item2) + 0.5f), top, bottom) { WrapMode = WrapMode.TileFlipY };
        return _panelBrushes[key] = brush;
    }

    private void PanelSheen(RectangleF r, int alpha, float radius)
    {
        if (!P.Dark || alpha < 40 || r.Width < 24) return;
        float inset = Math.Max(radius, 6);
        var line = new RectangleF(r.X + inset, r.Y + 0.5f, r.Width - inset * 2, 1 / _scale);
        if (line.Width <= 0) return;
        var c = HudPalette.Alpha(Color.White, Math.Min(34, alpha / 7));
        float fade = Math.Min(line.Width / 3, 40);
        Gradient(new RectangleF(line.X, line.Y, fade, line.Height), HudPalette.Alpha(c, 0), c);
        Fill(new RectangleF(line.X + fade, line.Y, line.Width - fade * 2, line.Height), c);
        Gradient(new RectangleF(line.Right - fade, line.Y, fade, line.Height), c, HudPalette.Alpha(c, 0));
    }

    private const int MaxLoose = 16;
    private bool _paintedAnywhere;
    private readonly List<RectangleF> _fresh = new();
    private readonly List<RectangleF> _loose = new();

    private void Painted(RectangleF r, float reach = 0)
    {
        if (_paintedAnywhere) return;
        var placed = new RectangleF(r.X + _inset.X - reach, r.Y + _inset.Y - reach, r.Width + reach * 2, r.Height + reach * 2);
        for (int i = 0; i < _fresh.Count; i++)
            if (_fresh[i].Contains(placed)) return;
        if (_loose.Count >= MaxLoose) { _paintedAnywhere = true; return; }
        _loose.Add(placed);
    }

    private void FillFresh(Brush brush, RectangleF r)
    {
        var placed = new RectangleF(r.X + _inset.X, r.Y + _inset.Y, r.Width, r.Height);
        bool untouched = !_paintedAnywhere;
        for (int i = 0; untouched && i < _fresh.Count; i++) untouched = !_fresh[i].IntersectsWith(placed);
        for (int i = 0; untouched && i < _loose.Count; i++) untouched = !_loose[i].IntersectsWith(placed);
        if (!untouched)
        {
            _g.FillRectangle(brush, r);
            Painted(r);
            return;
        }
        _fresh.Add(placed);
        _g.CompositingMode = CompositingMode.SourceCopy;
        _g.FillRectangle(brush, r);
        _g.CompositingMode = CompositingMode.SourceOver;
    }

    public void FinishPanels()
    {
        float px = 1 / _scale;
        for (int i = 0; i < _panels.Count; i++)
        {
            var (r, c) = _panels[i];
            bool top = true, bottom = true;
            for (int j = 0; j < _panels.Count; j++)
            {
                var o = _panels[j].Box;
                if (j == i || Math.Abs(o.Left - r.Left) > px || Math.Abs(o.Right - r.Right) > px) continue;
                if (Math.Abs(o.Bottom - r.Top) <= px) top = false;
                if (Math.Abs(o.Top - r.Bottom) <= px) bottom = false;
            }
            Fill(new RectangleF(r.Left, r.Top, px, r.Height), c);
            Fill(new RectangleF(r.Right - px, r.Top, px, r.Height), c);
            if (top) Fill(new RectangleF(r.Left + px, r.Top, r.Width - px * 2, px), c);
            if (bottom) Fill(new RectangleF(r.Left + px, r.Bottom - px, r.Width - px * 2, px), c);
        }
        _panels.Clear();
    }

    public void Fill(RectangleF r, Color c, float radius = 0)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        r = Snap(r);
        Painted(r, 1);
        if (radius <= 0.5f) { _g.FillRectangle(Brush(c), r); return; }
        var path = Shape(r.Size, radius);
        _g.TranslateTransform(r.X, r.Y);
        _g.FillPath(Brush(c), path);
        _g.TranslateTransform(-r.X, -r.Y);
    }

    private readonly Dictionary<(int, int), LinearGradientBrush> _gradients = new();

    public void Gradient(RectangleF r, Color from, Color to, float radius = 0)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        if (Terminal)
        {
            if (Math.Min(from.A, to.A) < Math.Max(from.A, to.A) / 4) return;
            Fill(r, HudPalette.Mix(from, to, 0.5));
            return;
        }
        var key = (from.ToArgb(), to.ToArgb());
        if (!_gradients.TryGetValue(key, out var brush))
        {
            if (_gradients.Count >= 64) { foreach (var x in _gradients.Values) x.Dispose(); _gradients.Clear(); }
            brush = _gradients[key] = new LinearGradientBrush(new PointF(0, 0), new PointF(1, 0), from, to) { WrapMode = WrapMode.TileFlipX };
        }
        brush.ResetTransform();
        brush.ScaleTransform(r.Width, 1);
        G.TranslateTransform(r.X, r.Y);
        if (radius > 0.5f) G.FillPath(brush, Shape(r.Size, radius));
        else G.FillRectangle(brush, 0, 0, r.Width, r.Height);
        G.TranslateTransform(-r.X, -r.Y);
    }

    public void CenteredCaps(string text, Font font, Color color, RectangleF box)
    {
        if (text.Length == 0 || box.Width <= 0) return;
        if (SharpText.Available && _fontSpecs.TryGetValue(font, out var spec))
        {
            float size = spec.Size * _scale;
            int weight = spec.Bold ? SharpText.Semibold : SharpText.Regular;
            var face = FaceFor(text, spec.Face);
            if (_style.Digits != HudDigits.Segment && SharpText.Ink(text, size, weight, face) is { } ink)
            {
                float bx = (box.X + _inset.X) * _scale, by = (box.Y + _inset.Y) * _scale, bw = box.Width * _scale, bh = box.Height * _scale;
                float left = MathF.Round(bx + (bw - (ink.Right - ink.Left)) / 2 - ink.Left);
                float baseline = MathF.Round(by + (bh - (ink.Bottom - ink.Top)) / 2 - ink.Top + ink.Baseline);
                var at = new RectangleF(left, baseline - ink.Baseline, ink.Right + 4, ink.Bottom + 2);
                SharpRun(text, size, weight, color, at, TextAlign.Left, face, true);
                return;
            }
        }
        Text(text, font, color, box, HAlign.Center, VAlign.Center, false);
    }

    public void Outline(RectangleF r, Color c, float width = 1, float radius = 0)
    {
        r = RectangleF.FromLTRB(SnapLine(r.Left, width), SnapLine(r.Top, width), SnapLine(r.Right, width), SnapLine(r.Bottom, width));
        Painted(r, width + 1);
        if (radius <= 0.5f) { _g.DrawRectangle(Pen(c, width), r.X, r.Y, r.Width, r.Height); return; }
        var path = Shape(r.Size, radius);
        _g.TranslateTransform(r.X, r.Y);
        _g.DrawPath(Pen(c, width), path);
        _g.TranslateTransform(-r.X, -r.Y);
    }

    private readonly Dictionary<(float, float, float), GraphicsPath> _shapes = new();

    private GraphicsPath Shape(SizeF size, float radius, bool cut = false)
    {
        if (Terminal && !ShapedInTerminal) radius = 0;
        if (radius <= 0.5f) cut = false;
        var key = (MathF.Round(size.Width, 1), MathF.Round(size.Height, 1), MathF.Round(cut ? -radius : radius, 1));
        if (_shapes.TryGetValue(key, out var path)) return path;
        if (_shapes.Count >= MaxCached) { foreach (var s in _shapes.Values) s.Dispose(); _shapes.Clear(); }
        var box = new RectangleF(0, 0, key.Item1, key.Item2);
        float r = Math.Min(Math.Abs(key.Item3), Math.Min(key.Item1, key.Item2) / 2);
        return _shapes[key] = cut ? Chamfered(box, r * CutShare) : Rounded(box, r);
    }

    private readonly Dictionary<(float, float, float, bool, bool), GraphicsPath> _ends = new();

    public GraphicsState? ClipEnds(RectangleF r, float radius, bool top, bool bottom)
    {
        if (radius <= 0.5f || !top && !bottom || r.Width <= 0 || r.Height <= 0) return null;
        float fit = MathF.Round(Math.Min(radius, Math.Min(r.Width, r.Height) / 2), 1);
        var key = (MathF.Round(r.Width, 1), MathF.Round(r.Height, 1), _cut ? -fit : fit, top, bottom);
        if (!_ends.TryGetValue(key, out var path))
        {
            if (_ends.Count >= MaxCached) { foreach (var e in _ends.Values) e.Dispose(); _ends.Clear(); }
            float w = key.Item1, h = key.Item2, d = fit * 2, c = fit * CutShare;
            path = new GraphicsPath();
            if (top && _cut) { path.AddLine(0, c, c, 0); path.AddLine(w - c, 0, w, c); }
            else if (top) { path.AddArc(0, 0, d, d, 180, 90); path.AddArc(w - d, 0, d, d, 270, 90); }
            else { path.AddLine(0, 0, w, 0); }
            if (bottom && _cut) { path.AddLine(w, h - c, w - c, h); path.AddLine(c, h, 0, h - c); }
            else if (bottom) { path.AddArc(w - d, h - d, d, d, 0, 90); path.AddArc(0, h - d, d, d, 90, 90); }
            else { path.AddLine(w, h, 0, h); }
            path.CloseFigure();
            _ends[key] = path;
        }
        var state = _g.Save();
        _g.TranslateTransform(r.X, r.Y);
        _g.SetClip(path, CombineMode.Intersect);
        _g.TranslateTransform(-r.X, -r.Y);
        return state;
    }

    public void Unclip(GraphicsState? state)
    {
        if (state is not null) _g.Restore(state);
    }

    public void Line(float x1, float y1, float x2, float y2, Color c, float width = 1)
    {
        if (y1 == y2) y1 = y2 = SnapLine(y1, width);
        else if (x1 == x2) x1 = x2 = SnapLine(x1, width);
        Painted(RectangleF.FromLTRB(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2)), width + 1);
        _g.DrawLine(Pen(c, width), x1, y1, x2, y2);
    }

    public void Dot(float cx, float cy, float r, Color c)
    {
        Painted(new RectangleF(cx - r, cy - r, r * 2, r * 2), 1);
        _g.FillEllipse(Brush(c), cx - r, cy - r, r * 2, r * 2);
    }

    public void Bar(RectangleF r, double value, Color fill, Color? track = null)
    {
        if (Terminal)
        {
            Fill(r, track ?? HudPalette.Alpha(P.LineStrong, 110));
            float lw = (float)(Math.Clamp(value, 0, 1) * r.Width);
            if (lw > 0.5f) Fill(new RectangleF(r.X, r.Y, lw, r.Height), fill);
            return;
        }
        float radius = Corner(Math.Min(3, r.Height / 2));
        Fill(r, track ?? HudPalette.Alpha(P.LineStrong, 110), radius);
        float w = (float)(Math.Clamp(value, 0, 1) * r.Width);
        if (w <= 0.5f) return;
        var lit = new RectangleF(r.X, r.Y, w, r.Height);
        Glow(lit, fill, radius);
        LitFill(lit, fill, radius);
    }

    public void Glow(RectangleF r, Color c, float radius = 0)
    {
        if (!P.Dark || ReducedGlow || Terminal) return;
        Fill(r.Inflated(2, 2), HudPalette.Alpha(c, 26), radius + 2);
        Fill(r.Inflated(1, 1), HudPalette.Alpha(c, 46), radius + 1);
    }

    public void YouRow(RectangleF row)
    {
        if (Terminal)
        {
            Fill(row, Solid(HudPalette.Mix(PanelColor, P.Accent, 0.22), 240));
            Fill(new RectangleF(row.X, row.Y, 3, row.Height), P.Accent);
            return;
        }
        var deep = HudPalette.Deep(P.RowTint, 0.25f, 0.8f);
        var left = Solid(HudPalette.Mix(deep, P.Player, 0.45), 240);
        var right = Solid(HudPalette.Mix(deep, PanelColor, 0.3), 240);
        Gradient(Snap(row), left, right);
    }

    public bool ReducedGlow { get; set; }

    public void LitFill(RectangleF r, Color c, float radius = 0)
    {
        if (r.Width < 6 || Terminal) { Fill(r, c, radius); return; }
        Gradient(r, HudPalette.Mix(c, Color.Black, 0.32), c, radius);
    }

    public void Pill(RectangleF r, string text, Color bg, Font font, Color? fg = null)
    {
        if (Terminal)
        {
            Outline(r, bg);
            Text(text, font, P.Dark ? HudPalette.Mix(bg, Color.White, 0.25) : bg, r, HAlign.Center, VAlign.Center);
            return;
        }
        Fill(r, bg, Corner(Math.Min(4, r.Height / 2)));
        Text(text, font, fg ?? HudPalette.On(bg), r, HAlign.Center, VAlign.Center);
    }

    public Color LabelColor => P.Muted;

    public Color PanelColor => P.Surface;

    public int PanelAlpha => (int)Math.Round((Background ?? Look.Background) * 2.55);

    public float RowGap => 0;

    public Color Raised(double step) => HudPalette.Mix(PanelColor, P.Dark ? Color.White : Color.Black, step);

    public Color Sunken(double step) => HudPalette.Mix(PanelColor, P.Dark ? Color.Black : P.Text, P.Dark ? step : step * 0.35);

    public Color Solid(Color c, int floor = 70) => HudPalette.Alpha(c, Math.Max(floor, PanelAlpha));

    public void Tile(RectangleF r, Color? tint = null)
    {
        var fill = tint is { } t ? HudPalette.Mix(Raised(P.Dark ? 0.05 : 0.04), t, 0.18) : Raised(P.Dark ? 0.05 : 0.04);
        Fill(r, Solid(fill), CornerRadius(4));
    }

    public void Box(RectangleF r)
    {
        Tile(r);
        Outline(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), HudPalette.Alpha(P.LineStrong, 170), 1, CornerRadius(4));
    }

    public float BoxPad => 3 * Density;

    public void BoxedStat(RectangleF r, string label, string value, Color? valueColor = null, Font? valueFont = null)
    {
        Box(r);
        var font = valueFont ?? Bold;
        var inner = r.Inflated(-6 * Density, -BoxPad);
        float h = Math.Min(inner.Height, ValueStatHeight(font));
        ValueStat(new RectangleF(inner.X, inner.Y + (inner.Height - h) / 2, inner.Width, h), label, value, valueColor, font, HAlign.Center);
    }

    public float BoxedStatHeight(Font? valueFont = null) => ValueStatHeight(valueFont ?? Bold) + BoxPad * 2;

    public float CornerRadius(float r) => Look.Corner <= 0 || r <= 2 ? 0 : 2;

    private float Corner(float r) => Look.Corner <= 0 ? 0 : r;

    public void ValueStat(RectangleF r, string label, string value, Color? valueColor = null, Font? valueFont = null, HAlign align = HAlign.Left)
    {
        var font = valueFont ?? Big;
        float lh = LineHeight(Label) + 1;
        if (r.Height - lh < LineHeight(font) * 0.85f) font = r.Height - lh >= LineHeight(Big) * 0.85f ? Big : Bold;
        if (r.Height - lh < LineHeight(font) * 0.7f)
        {
            Text(value, font, valueColor ?? P.Heading, r, align, VAlign.Center, false);
            return;
        }
        float vh = Math.Min(LineHeight(font), r.Height - lh);
        Number(value, font, valueColor ?? P.Heading, new RectangleF(r.X, r.Y, r.Width, vh), align, VAlign.Bottom);
        Text(LabelText(label), Label, LabelColor, new RectangleF(r.X, r.Y + vh, r.Width, lh), align, VAlign.Top);
    }

    private readonly Dictionary<string, (string Number, string Unit)?> _numberParts = new(StringComparer.Ordinal);

    public void Number(string value, Font font, Color color, RectangleF box, HAlign align = HAlign.Left, VAlign valign = VAlign.Center)
    {
        if (!_numberParts.TryGetValue(value, out var parts))
        {
            if (_numberParts.Count >= 512) _numberParts.Clear();
            int cut = UnitStart(value);
            _numberParts[value] = parts = cut < 0 ? null : (value[..cut].TrimEnd(), value[cut..].Trim());
        }
        if (parts is not { } split) { Text(value, font, color, box, align, valign, false); return; }
        Number(split.Number, split.Unit, font, color, box, align, valign);
    }

    public void Number(string number, string unit, Font font, Color color, RectangleF box, HAlign align = HAlign.Left, VAlign valign = VAlign.Center)
    {
        if (unit.Length == 0) { Text(number, font, color, box, align, valign, false); return; }
        var unitFont = font.Size > Bold.Size * 1.2f ? SmallBold : Small;
        float nw = Measure(number, font), uw = Measure(unit, unitFont) + 2, total = nw + uw;
        float x = align switch { HAlign.Right => box.Right - total, HAlign.Center => box.X + (box.Width - total) / 2, _ => box.X };
        if (total > box.Width) { Text(number + " " + unit, font, color, box, align, valign, true); return; }
        Text(number, font, color, new RectangleF(x, box.Y, nw + 1, box.Height), HAlign.Left, valign, false);
        float drop = LineHeight(font) - LineHeight(unitFont);
        var ub = valign switch
        {
            VAlign.Top => new RectangleF(x + nw + 2, box.Y + drop * 0.78f, uw, LineHeight(unitFont)),
            VAlign.Bottom => new RectangleF(x + nw + 2, box.Bottom - LineHeight(unitFont) - drop * 0.22f, uw, LineHeight(unitFont)),
            _ => new RectangleF(x + nw + 2, box.Y + box.Height / 2 + LineHeight(font) / 2 - LineHeight(unitFont) - drop * 0.22f, uw, LineHeight(unitFont)),
        };
        Text(unit, unitFont, HudPalette.Mix(color, P.Muted, 0.35), ub, HAlign.Left, VAlign.Top, false);
    }

    public Font Fitting(string text, float width, float height, params Font[] fonts)
    {
        foreach (var f in fonts)
            if (Measure(text, f) <= width && LineHeight(f) <= height) return f;
        return fonts[^1];
    }

    public string Shortened(string label, Font font, float width)
    {
        if (Measure(label, font) <= width) return label;
        int paren = label.IndexOf(" (", StringComparison.Ordinal);
        return paren > 0 ? label[..paren] : label;
    }

    private static readonly string[] ValueUnits = { " " + Units.L, " " + Units.Gal, " " + Units.Kmh, " " + Units.Mph, " " + Units.KPa, " " + Units.Psi, " " + Units.S, "°C", "°F", "%", " laps", " lap" };

    internal static int UnitStart(string value)
    {
        foreach (var u in ValueUnits)
            if (value.EndsWith(u, StringComparison.Ordinal) && value.Length > u.Length && char.IsDigit(value[value.Length - u.Length - 1]))
                return value.Length - u.Length;
        return -1;
    }

    public void Divider(float x, float top, float bottom) => Line(x, top, x, bottom, HudPalette.Alpha(P.LineStrong, 110), 1);

    public float ValueStatHeight(Font? valueFont = null) => LineHeight((valueFont ?? Big)) + LineHeight(Label) + 3;

    public void Strip(RectangleF r, IReadOnlyList<(string Label, string Value, Color? Color)> items, string? key = null, IReadOnlyList<string>? ids = null, IReadOnlyList<(double Bearing, Color Color)?>? pointers = null)
    {
        if (items.Count == 0) return;
        var inner = r.Inflated(-8 * Density, 0);
        var valueFont = SmallBold;
        var labelFont = LabelFont(11.5f);
        float baseline = r.Y + (r.Height - TextHeight(valueFont)) / 2 + Ascent(valueFont);
        float valueTop = baseline - Ascent(valueFont), labelTop = baseline - Ascent(labelFont);
        float pointerRadius = Ascent(valueFont) * 0.95f, pointerWidth = pointerRadius * 1.1f + 5 * Density;
        float[] widths = new float[items.Count];
        for (int i = 0; i < items.Count; i++)
            widths[i] = (items[i].Label.Length > 0 ? Measure(Caps(items[i].Label), labelFont) + 4 : 0) + Measure(items[i].Value, valueFont)
                + (pointers is not null && i < pointers.Count && pointers[i] is not null ? pointerWidth : 0);
        var (shown, gap) = FitStrip(widths, inner.Width, 14 * Density);
        float natural = 16 * Density + 14 * Density * (items.Count - 1);
        foreach (float w in widths) natural += w + 4 * Density;
        NeedWidth(r.X + natural);
        float x = inner.X;
        for (int i = 0; i < shown; i++)
        {
            var (label, value, color) = items[i];
            float lw = label.Length > 0 ? Measure(Caps(label), labelFont) + 4 : 0;
            if (lw > 0) Text(Caps(label), labelFont, LabelColor, new RectangleF(x, labelTop, lw, TextHeight(labelFont)), HAlign.Left, VAlign.Top, false);
            if (pointers is not null && i < pointers.Count && pointers[i] is { } pointer)
            {
                ShaftArrow(x + lw + pointerRadius * 0.55f + 1, baseline - Ascent(valueFont) * 0.36f, pointerRadius * 0.55f, pointer.Bearing, pointer.Color);
                lw += pointerWidth;
            }
            float room = (i == shown - 1 ? inner.Right - x : widths[i] + gap) - lw;
            Text(value, valueFont, color ?? P.Heading, new RectangleF(x + lw, valueTop, Math.Max(0, room), TextHeight(valueFont)), HAlign.Left, VAlign.Top);
            if (key is not null && ids is not null && i < ids.Count) Item(key, ids[i], new RectangleF(x - 3, r.Y, widths[i] + 6, r.Height));
            x += widths[i] + gap;
        }
        if (key is not null && ids is not null)
            for (int i = shown; i < items.Count && i < ids.Count; i++) Overflow?.Add((key, ids[i]));
    }

    private readonly PointF[] _pointer = new PointF[4];
    private static readonly (float Along, float Across)[] PointerShape = { (0.55f, 0f), (-0.52f, 0.43f), (-0.29f, 0f), (-0.52f, -0.43f) };

    public void Pointer(float cx, float cy, float r, double bearing, Color color)
    {
        float ux = (float)Math.Sin(bearing), uy = (float)-Math.Cos(bearing);
        for (int i = 0; i < _pointer.Length; i++)
        {
            var (along, across) = PointerShape[i];
            _pointer[i] = new PointF(cx + (ux * along - uy * across) * r, cy + (uy * along + ux * across) * r);
        }
        G.FillPolygon(Brush(color), _pointer);
    }

    private readonly PointF[] _head = new PointF[3];

    public void ShaftArrow(float cx, float cy, float half, double bearing, Color color)
    {
        float ux = (float)Math.Sin(bearing), uy = (float)-Math.Cos(bearing);
        float headBack = half * 0.15f, headHalf = half * 0.62f;
        G.DrawLine(Pen(color, Math.Max(1.5f, half * 0.3f)), cx - ux * half, cy - uy * half, cx + ux * headBack, cy + uy * headBack);
        _head[0] = new PointF(cx + ux * half, cy + uy * half);
        _head[1] = new PointF(cx + ux * -headBack - uy * headHalf, cy + uy * -headBack + ux * headHalf);
        _head[2] = new PointF(cx + ux * -headBack + uy * headHalf, cy + uy * -headBack - ux * headHalf);
        G.FillPolygon(Brush(color), _head);
    }

    internal static (int Shown, float Gap) FitStrip(IReadOnlyList<float> widths, float room, float minGap)
    {
        float used = 0, sum = 0;
        int shown = 0;
        foreach (float w in widths)
        {
            float need = used + (shown > 0 ? minGap : 0) + w;
            if (need > room + 0.5f) break;
            used = need;
            sum += w;
            shown++;
        }
        return (shown, shown > 1 ? (room - sum) / (shown - 1) : 0);
    }

    public float StripHeight => LineHeight(SmallBold) + 7 * Density;

    public float PillHeight => StripHeight + 4 * Density;

    public float PieceGap => 0;

    public Color BandColor(int? opacity = null) => HudPalette.Alpha(P.Bg, (int)Math.Round((opacity ?? 70) * 2.55));

    public void Soft(RectangleF r, Color c, int alpha = 80, bool stripe = true)
    {
        Fill(r, Solid(Raised(P.Dark ? 0.04 : 0.03), 150));
        Fade(r, c, alpha);
        if (stripe) Fill(new RectangleF(r.X, r.Y, 3, r.Height), c);
    }

    public void Fade(RectangleF r, Color c, int alpha) => Fill(r, HudPalette.Alpha(c, alpha * 2 / 5));

    public void Chip(RectangleF r, Color c)
    {
        Fill(r, HudPalette.Alpha(c, 55));
        Fill(new RectangleF(r.X, r.Bottom - 2, r.Width, 2), c);
    }

    public Color TitleColor => HudPalette.Mix(P.Muted, P.Heading, 0.45);

    public float MarkSize => MathF.Round(6 * Density + 1);

    public void Mark(float x, float centerY, Color? color = null)
    {
        var c = color ?? P.Accent;
        float w = MathF.Max(2.5f, MathF.Round(3 * Density)), h = MathF.Round(MarkSize * 1.85f);
        var bar = new RectangleF(x + (MarkSize - w) / 2, centerY - h / 2, w, h);
        Fill(bar.Inflated(2.5f, 2.5f), HudPalette.Alpha(c, 34), 4);
        Fill(bar.Inflated(1.2f, 1.2f), HudPalette.Alpha(c, 70), 3);
        Fill(bar, c, w / 2);
    }

    public void TitleBar(RectangleF r, string title, string? right = null, Color? rightColor = null)
    {
        int? body = Background;
        if (_style.HeaderOpacity is { } head) Background = head;
        Panel(r);
        Background = body;
        TitleRow(r, title, right, rightColor);
    }

    public void TitleText(RectangleF r, string title, string? right = null, Color? rightColor = null)
    {
        _bandBelow = r.Y > 1 && r.Bottom >= Bounds.Bottom - 1;
        TitleRow(r, title, right, rightColor);
        _bandBelow = false;
    }

    public void Seam(RectangleF panel, float y) => Line(panel.X + 1, y, panel.Right - 1, y, HudPalette.Alpha(P.LineStrong, 160), 1);

    private void TitleRow(RectangleF r, string title, string? right, Color? rightColor)
    {
        TitleBand(r);
        DrewTitle = true;
        var inner = r.Inflated(-8 * Density, 0);
        var font = LabelFont(11f);
        if (Terminal) { TerminalTitle(r, inner, font, title, right, rightColor); return; }
        Mark(inner.X, r.Y + r.Height / 2);
        float x = inner.X + MarkSize + 6 * Density;
        string text = Caps(title);
        float room = Math.Max(0, inner.Right - x);
        float titleW = Math.Min(Measure(text, font) + 4, room * (right is null ? 1 : 0.62f));
        Text(text, font, P.Heading, new RectangleF(x, inner.Y, titleW, inner.Height), HAlign.Left, VAlign.Center);
        if (right is not null) Text(right, Small, rightColor ?? P.Muted, new RectangleF(x + titleW + 6, inner.Y, Math.Max(0, inner.Right - x - titleW - 6), inner.Height), HAlign.Right, VAlign.Center);
    }

    private void TerminalTitle(RectangleF r, RectangleF inner, Font font, string title, string? right, Color? rightColor)
    {
        string text = Caps(title);
        float open = Measure("[ ", font), close = Measure(" ]", font);
        float room = Math.Max(0, inner.Width - open - close);
        float titleW = Math.Min(Measure(text, font) + 2, room * (right is null ? 1 : 0.62f));
        float x = inner.X;
        Text("[ ", font, P.Muted, new RectangleF(x, inner.Y, open + 1, inner.Height), HAlign.Left, VAlign.Center, false);
        Text(text, font, P.AccentText, new RectangleF(x + open, inner.Y, titleW, inner.Height), HAlign.Left, VAlign.Center);
        Text(" ]", font, P.Muted, new RectangleF(x + open + titleW, inner.Y, close + 1, inner.Height), HAlign.Left, VAlign.Center, false);
        float used = open + titleW + close + 6 * Density;
        if (right is not null) Text(right, Small, rightColor ?? P.Muted, new RectangleF(x + used, inner.Y, Math.Max(0, inner.Width - used), inner.Height), HAlign.Right, VAlign.Center);
    }

    public void TitleBand(RectangleF r)
    {
        if (Terminal) { if (PanelAlpha >= 40) Line(r.X, _bandBelow ? r.Y + 0.5f : r.Bottom - 0.5f, r.Right, _bandBelow ? r.Y + 0.5f : r.Bottom - 0.5f, HudPalette.Alpha(P.LineStrong, 200), 1); return; }
        if (PanelAlpha < 40 || r.Width < 40) return;
        var state = ClipEnds(r, Look.Corner, !_bandBelow, _bandBelow);
        float w = MathF.Round(r.Width * 0.5f);
        Gradient(new RectangleF(r.X, r.Y, w, r.Height), HudPalette.Alpha(P.Accent, P.Dark ? 44 : 30), HudPalette.Alpha(P.Accent, 0));
        Unclip(state);
    }

    public bool TitleRowShown { get; set; } = true;

    public bool DrewTitle { get; private set; }

    public RectangleF HeaderBody()
    {
        float pillH = PillHeight, padH = 8 * Density;
        if (!TitleRowShown) return Bounds.Inflated(-padH, -6 * Density);
        if (TitleBelow) return new RectangleF(0, 0, Bounds.Width, Bounds.Height - pillH - 1).Inflated(-padH, -6 * Density);
        return new RectangleF(0, pillH + 1, Bounds.Width, Bounds.Height - pillH - 1).Inflated(-padH, -6 * Density);
    }

    public RectangleF Header(string title, string? right = null, Color? rightColor = null, float bodyHeight = float.NaN)
    {
        float pillH = PillHeight;
        var body = HeaderBody();
        bool below = TitleBelow;
        var panel = Bounds;
        if (!float.IsNaN(bodyHeight) && bodyHeight < body.Height)
        {
            body.Height = Math.Max(0, bodyHeight);
            panel = RectangleF.FromLTRB(Bounds.X, Bounds.Y, Bounds.Right, MathF.Ceiling(body.Bottom + 6 * Density + (below ? pillH + 1 : 0)));
        }
        float titleTop = below ? panel.Bottom - pillH : 0;
        TitledPanel(panel, TitleRowShown ? new RectangleF(0, titleTop, Bounds.Width, pillH) : RectangleF.Empty);
        if (!TitleRowShown) return body;
        _bandBelow = below;
        TitleRow(new RectangleF(0, titleTop, Bounds.Width, pillH), title, right, rightColor);
        _bandBelow = false;
        Seam(Bounds, below ? titleTop : pillH);
        return body;
    }

    public void AccentRule(float x1, float x2, float y) => Line(x1, y, x2, y, HudPalette.Alpha(P.Accent, P.Dark ? 70 : 90), 1);

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0.5f) { path.AddRectangle(r); return path; }
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private SessionInfo? _classSession;
    private HudPalette? _classPalette;
    private readonly Dictionary<int, Color> _classColors = new();

    public Color ClassColor(SessionInfo s, int classId)
    {
        if (!ReferenceEquals(s, _classSession) || !ReferenceEquals(P, _classPalette))
        {
            _classColors.Clear();
            _classSession = s;
            _classPalette = P;
            var classes = s.Drivers.Where(d => d.Races).GroupBy(d => d.ClassId)
                .OrderBy(g => g.First().ClassEstLapTime ?? double.MaxValue).ToList();
            for (int i = 0; i < classes.Count; i++)
            {
                int color = classes[i].First().ClassColor;
                _classColors[classes[i].Key] = classes.Count <= 1 ? P.Accent
                    : color == 0 ? P.Slate
                    : Color.FromArgb(255, (color >> 16) & 0xFF, (color >> 8) & 0xFF, color & 0xFF);
            }
        }
        return _classColors.TryGetValue(classId, out var c) ? c : P.Faint;
    }

    private void ClearFonts()
    {
        foreach (var f in _fonts.Values) f.Dispose();
        _fonts.Clear();
        _fontSpecs.Clear();
        _boldOf.Clear();
        _lineHeights.Clear();
        _textHeights.Clear();
        _ascents.Clear();
        _widths.Clear();
        _widest.Clear();
        _zeros.Clear();
    }

    public void Slant(RectangleF r, Color c, params float[] xy)
    {
        if (r.Width <= 0 || r.Height <= 0 || xy.Length < 6) return;
        var points = new PointF[xy.Length / 2];
        for (int i = 0; i < points.Length; i++) points[i] = new PointF(r.X + xy[i * 2] * r.Width, r.Y + xy[i * 2 + 1] * r.Height);
        G.FillPolygon(Brush(c), points);
    }

    public void Checker(RectangleF r, Color c, float cell)
    {
        r = Snap(r);
        cell = Math.Max(1, cell);
        for (int row = 0; row * cell < r.Height; row++)
            for (int col = row % 2; col * cell < r.Width; col += 2)
                G.FillRectangle(Brush(c), r.X + col * cell, r.Y + row * cell, Math.Min(cell, r.Right - r.X - col * cell), Math.Min(cell, r.Bottom - r.Y - row * cell));
    }

    private readonly Dictionary<(string, float), (GraphicsPath Path, RectangleF Box)> _display = new();

    private (GraphicsPath Path, RectangleF Box) DisplayPath(string text, float px)
    {
        px = MathF.Round(px * _textScale * 2) / 2;
        var key = (text, px);
        if (_display.TryGetValue(key, out var known)) return known;
        if (_display.Count >= MaxCached) { foreach (var x in _display.Values) x.Path.Dispose(); _display.Clear(); }
        var path = new GraphicsPath(FillMode.Winding);
        var face = _numberFace is { } numbers && HudStyle.NumberLike(text) ? numbers : _face;
        path.AddString(text, face.DisplayFamily, (int)face.DisplayStyle, px, PointF.Empty, StringFormat.GenericTypographic);
        var box = path.GetBounds();
        if (box.Width <= 0 || box.Height <= 0) box = new RectangleF(0, 0, Math.Max(1, text.Length * px * 0.5f), px * 0.7f);
        return _display[key] = (path, box);
    }

    public SizeF DisplaySize(string text, float px) => text.Length == 0 ? SizeF.Empty : DisplayPath(text, px).Box.Size;

    public void Display(string text, float px, Color c, RectangleF box, HAlign h = HAlign.Left, VAlign v = VAlign.Top)
    {
        if (text.Length == 0) return;
        var (path, bounds) = DisplayPath(text, px);
        float x = h switch { HAlign.Center => box.X + (box.Width - bounds.Width) / 2, HAlign.Right => box.Right - bounds.Width, _ => box.X } - bounds.X;
        float y = v switch { VAlign.Center => box.Y + (box.Height - bounds.Height) / 2, VAlign.Bottom => box.Bottom - bounds.Height, _ => box.Y } - bounds.Y;
        if (_style.Digits == HudDigits.Segment && HudStyle.Segmentable(text))
        {
            SegmentBox(text, new RectangleF(x + bounds.X, y + bounds.Y, bounds.Width, bounds.Height), c);
            return;
        }
        if (_roll && RollOf(box.X, box.Y, null, px, text) is { Old: { } old } roll)
        {
            float k = roll.K, tall = bounds.Height + 4;
            var state = G.Save();
            G.IntersectClip(new RectangleF(box.X, y + bounds.Y - 2, box.Width, tall));
            var (oldPath, oldBounds) = DisplayPath(old, px);
            float ox = h switch { HAlign.Center => box.X + (box.Width - oldBounds.Width) / 2, HAlign.Right => box.Right - oldBounds.Width, _ => box.X } - oldBounds.X;
            float oy = y + bounds.Y - oldBounds.Y - k * tall;
            G.TranslateTransform(ox, oy);
            G.FillPath(Brush(HudPalette.Alpha(c, (int)(c.A * (1 - k)))), oldPath);
            G.TranslateTransform(-ox, -oy);
            float ny = y + (1 - k) * tall;
            G.TranslateTransform(x, ny);
            G.FillPath(Brush(HudPalette.Alpha(c, (int)(c.A * k))), path);
            G.TranslateTransform(-x, -ny);
            G.Restore(state);
            return;
        }
        if (_style.Effect != HudTextEffect.None) PathEffect(path, x, y, c);
        G.TranslateTransform(x, y);
        G.FillPath(Brush(c), path);
        G.TranslateTransform(-x, -y);
    }

    private sealed class RollState
    {
        public string Text = "";
        public string? Old;
        public long At, Since;
    }

    private const int RollMs = 320, SteadyMs = 450, MaxRolls = 256;
    private readonly Dictionary<(int X, int Y, Font? Font, float Px), RollState> _rolls = new();
    private bool _still, _roll;

    public bool Rolling { get; private set; }

    public void UseMotion(HudWidgetConfig config)
    {
        _still = config.Still;
        _roll = config.Roll;
    }

    public void CopyMotion(HudPainter from)
    {
        _still = from._still;
        _roll = from._roll;
    }

    private static bool HasDigit(string text)
    {
        foreach (char ch in text)
            if (ch is >= '0' and <= '9') return true;
        return false;
    }

    private (string? Old, float K) RollOf(float x, float y, Font? font, float px, string text)
    {
        if (ReducedMotion || !HasDigit(text)) return (null, 1);
        var key = ((int)MathF.Round(x + _inset.X), (int)MathF.Round(y + _inset.Y), font, px);
        long now = Environment.TickCount64;
        if (!_rolls.TryGetValue(key, out var r))
        {
            if (_rolls.Count >= MaxRolls) _rolls.Clear();
            _rolls[key] = new RollState { Text = text, Since = now };
            return (null, 1);
        }
        if (!string.Equals(r.Text, text, StringComparison.Ordinal))
        {
            r.Old = now - r.Since >= SteadyMs ? r.Text : null;
            r.At = now;
            r.Text = text;
            r.Since = now;
        }
        if (r.Old is null) return (null, 1);
        double t = (now - r.At) / (double)RollMs;
        if (t >= 1)
        {
            r.Old = null;
            return (null, 1);
        }
        Rolling = true;
        return (r.Old, Math.Min(1f, HudMotion.EaseOut(t, Look.MotionFeel)));
    }

    private readonly Dictionary<(HudPalette Basis, int Text, int Surface), HudPalette> _ruled = new();

    public HudPalette Ruled(HudPalette basis, Color? text, Color? surface)
    {
        var key = (basis, text?.ToArgb() ?? 0, surface?.ToArgb() ?? 0);
        if (_ruled.TryGetValue(key, out var known)) return known;
        if (_ruled.Count >= 16) _ruled.Clear();
        var ruled = basis.Copy();
        if (text is { } t)
        {
            ruled.Text = t;
            ruled.Heading = t;
        }
        if (surface is { } back) ruled.Surface = back;
        return _ruled[key] = ruled;
    }

    public Color? RuleEdge { get; set; }

    private RectangleF _panelUnion;

    public RectangleF PanelBox() => _panelUnion.Width > 1 && _panelUnion.Height > 1
        ? new RectangleF(_panelUnion.X - _inset.X, _panelUnion.Y - _inset.Y, _panelUnion.Width, _panelUnion.Height)
        : Bounds;

    public void RuleBorder()
    {
        if (RuleEdge is not { } c) return;
        var r = PanelBox();
        float w = 2;
        Outline(new RectangleF(r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w), c, w, Look.Corner);
        RuleEdge = null;
    }

    private static readonly ImageAttributes Faded = FadedAttributes();
    private readonly PointF[] _corners = new PointF[3];

    private static ImageAttributes FadedAttributes()
    {
        var attributes = new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix { Matrix33 = 150 / 255f });
        return attributes;
    }

    public void Picture(Image image, RectangleF box, bool faded = false)
    {
        if (box.Width <= 1 || box.Height <= 1 || image.Width <= 0 || image.Height <= 0) return;
        float scale = Math.Min(box.Width / image.Width, box.Height / image.Height);
        var at = new RectangleF(box.X + (box.Width - image.Width * scale) / 2, box.Y + (box.Height - image.Height * scale) / 2, image.Width * scale, image.Height * scale);
        var quality = G.InterpolationMode;
        G.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (faded)
        {
            _corners[0] = new PointF(at.Left, at.Top);
            _corners[1] = new PointF(at.Right, at.Top);
            _corners[2] = new PointF(at.Left, at.Bottom);
            G.DrawImage(image, _corners, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, Faded);
        }
        else G.DrawImage(image, at);
        G.InterpolationMode = quality;
    }

    public void Dispose()
    {
        ClearFonts();
        ClearStamps();
        foreach (var x in _display.Values) x.Path.Dispose();
        foreach (var b in _brushes.Values) b.Dispose();
        foreach (var p in _pens.Values) p.Dispose();
        foreach (var p in _flatPens.Values) p.Dispose();
        foreach (var f in _formats) f?.Dispose();
        foreach (var s in _shapes.Values) s.Dispose();
        foreach (var e in _ends.Values) e.Dispose();
        foreach (var g in _gradients.Values) g.Dispose();
        DisposeStyle();
        _measure.Dispose();
        _measureBitmap.Dispose();
        _sharp.Dispose();
    }

    public void ReleaseText() => _sharp.Dispose();

    private readonly SharpText _sharp = new();
    private readonly Dictionary<Font, (float Size, bool Bold, TextFace Face)> _fontSpecs = new(ReferenceEqualityComparer.Instance);

    public void End(IntPtr dc, Size size)
    {
        _g.Flush(FlushIntention.Sync);
        _sharp.Render(dc, size);
    }
}

internal static class HudRect
{
    public static RectangleF Inflated(this RectangleF r, float dx, float dy) => RectangleF.FromLTRB(r.Left - dx, r.Top - dy, r.Right + dx, r.Bottom + dy);

    public static RectangleF Top(this RectangleF r, float h, out RectangleF rest)
    {
        h = Math.Min(h, r.Height);
        rest = new RectangleF(r.X, r.Y + h, r.Width, r.Height - h);
        return new RectangleF(r.X, r.Y, r.Width, h);
    }

    public static RectangleF Left(this RectangleF r, float w, out RectangleF rest)
    {
        w = Math.Min(w, r.Width);
        rest = new RectangleF(r.X + w, r.Y, r.Width - w, r.Height);
        return new RectangleF(r.X, r.Y, w, r.Height);
    }

    public static RectangleF Right(this RectangleF r, float w, out RectangleF rest)
    {
        w = Math.Min(w, r.Width);
        rest = new RectangleF(r.X, r.Y, r.Width - w, r.Height);
        return new RectangleF(r.Right - w, r.Y, w, r.Height);
    }
}
