using System.Drawing;
using System.Globalization;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class LedBoardWidget : HudWidget
{
    private static readonly Color Housing = Color.FromArgb(0x0D, 0x0E, 0x13), HousingEdge = Color.FromArgb(0x23, 0x25, 0x2D), Recess = Color.FromArgb(0x06, 0x07, 0x0A),
        Unlit = Color.FromArgb(0x1B, 0x1D, 0x20);

    public const string FromRace = "race", NoChange = "none", Pop = "pop", Wipe = "wipe", Dissolve = "dissolve";
    public const string DotsLook = "dots", SegmentLook = "segment", FlipLook = "flip";
    public const string Round = "round", Square = "square", Diamond = "diamond";
    private const double FlipSeconds = 0.12, FlipStagger = 0.012;
    private const double ChangeSeconds = 0.25, PopGlowSeconds = 0.4, PopFlashSeconds = 0.18, PlaceFlashSeconds = 0.8;
    private const int Levels = 16;
    private const int Cells = LedBoard.Size * LedBoard.Size;

    private readonly LedDot[] _dots = new LedDot[Cells];
    private readonly float[] _levels = new float[Cells];
    private readonly LedDot[] _now = new LedDot[Cells], _before = new LedDot[Cells], _word = new LedDot[Cells];
    private string _shown = "", _previous = "", _nowMaskFor = "\0", _beforeMaskFor = "\0", _wordFor = "\0";
    private bool _maskFramed;
    private int _maskTop = -1, _maskHeight = -1, _wordTop = -1;
    private static readonly string[] BoardParts = { "number", "word" };
    private double _changedAt = double.NegativeInfinity;
    private readonly string?[] _variantsSeen = new string?[LedFlags.All.Count];
    private LedFlag? _touchedFlag;
    private string? _changeSeen;

    public static IReadOnlyList<HudOption> Options { get; } = BuildOptions();

    private static IReadOnlyList<HudOption> BuildOptions()
    {
        var list = new List<HudOption>
        {
            HudOption.Choice("show", "Shows", "gear",
                new HudChoice("gear", "Gear"), new HudChoice("flag", "Flag", "Blank until a flag is out"), new HudChoice("lap", "Lap"), new HudChoice("pos", "Position"), new HudChoice("left", "Laps left")),
            HudOption.Choice("look", "Look", DotsLook,
                new HudChoice(DotsLook, "Dots", "Glowing dots, like a trackside board"),
                new HudChoice(SegmentLook, "Seven segment", "The number in seven-segment bars"),
                new HudChoice(FlipLook, "Flip dots", "Discs that flip over when the number changes")),
            HudOption.Choice("dotShape", "Dot shape", Round, new HudChoice(Round, "Round"), new HudChoice(Square, "Square"), new HudChoice(Diamond, "Diamond")),
            HudOption.Choice("frame", "Frame color", "yellow",
                new HudChoice("yellow", "Yellow"), new HudChoice("white", "White"), new HudChoice("custom", "Custom"),
                new HudChoice("off", "Off", "The number fills the board")),
            HudOption.Bool("word", "Word under the number", true, "Gear, lap, pos or left in small dots"),
            HudOption.Color("frameColor", "Frame color", "Until one is picked, the overlay's accent color"),
            HudOption.Choice("change", "When the number changes", Pop,
                new HudChoice(Pop, "Pop", "The new number lands with a glow and a quick flash"),
                new HudChoice(Wipe, "Wipe", "A bright column sweeps the new number in"),
                new HudChoice(Dissolve, "Dissolve", "The dots swap over at random"),
                new HudChoice(NoChange, "No animation")),
            HudOption.Bool("rev", "Rev lights", true, "The gear turns amber, then red near the shift point, and the frame (or a strip along the bottom with no frame) fills with RPM"),
            HudOption.Bool("limiter", "Limiter flash", true, "On the rev limiter the gear flashes red"),
            HudOption.Bool("placeColors", "Places gained and lost", true, "Green and rolling up when you gain a place, red and rolling down when you lose one"),
            HudOption.Bool("lastLaps", "Last laps", true, "The last 3 laps pulse; the final lap turns the frame white, or the number yellow with no frame"),
            HudOption.Bool("animate", "Animated flags", true, "Off: each flag stays still"),
        };
        var preview = new List<HudChoice> { new(FromRace, "The flag that's out") };
        foreach (var kind in LedFlags.All)
        {
            preview.Add(new HudChoice(kind.Key, kind.Name));
            list.Add(HudOption.Choice(kind.Key, kind.Name, kind.Variants[0].Id, kind.Variants.ToArray()));
        }
        list.Add(HudOption.Choice("previewFlag", "Preview", FromRace, preview.ToArray()) with { Help = "Only this preview; in a race the board shows the flag that's out" });
        return list;
    }

    public override bool HasContent(HudView v)
    {
        string show = v.Options.Choice("show");
        return Lights(show, v.Frame.Flags, show == "flag" ? "" : Text(v, show), v.Frame.SessionKind == SessionKind.Race);
    }

    internal static bool Lights(string show, RaceFlags flags, string text, bool race = true) =>
        show == "flag" ? LedFlags.Of(LedBoard.FlagOf(HudFlags.BannerKind(flags, race))) is not null : text.Length > 0;

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v)) return;
        var o = v.Options;
        string show = o.Choice("show");
        _look = o.Choice("look");
        _shape = o.Choice("dotShape");
        _numberArea = false;
        if (show == "flag")
        {
            var flag = PreviewFlag(p, o) ?? LedBoard.FlagOf(HudFlags.BannerKind(v.Frame.Flags, v.Frame.SessionKind == SessionKind.Race));
            if (LedFlags.Of(flag) is { } kind)
            {
                double t = o.Bool("animate") && !p.ReducedMotion ? v.Now : 0;
                LedFlags.Draw(_dots, _levels, flag, o.Choice(kind.Key), t);
            }
            else Blank();
            Paint(p, HudPalette.FlagYellow);
            return;
        }
        string frame = o.Choice("frame");
        var frameColor = frame switch { "white" => HudPalette.FlagWhite, "custom" => o.ColorOf("frameColor") ?? p.P.Accent, _ => HudPalette.FlagYellow };
        Numbers(p, v, show, frame != "off");
        Paint(p, frameColor);
        if (!_hasWord) return;
        var (box, pitch) = Geometry(p);
        p.Item(HudArrange.Prefix + "ledboard.board", "number", new RectangleF(box.X, box.Y + _maskTop * pitch, box.Width, _maskHeight * pitch));
        p.Item(HudArrange.Prefix + "ledboard.board", "word", new RectangleF(box.X, box.Y + _wordTop * pitch, box.Width, LedBoard.WordRows * pitch));
    }

    private LedFlag? PreviewFlag(HudPainter p, HudOptions o)
    {
        if (!p.IsPreview) return null;
        for (int i = 0; i < LedFlags.All.Count; i++)
        {
            var kind = LedFlags.All[i];
            string variant = o.Choice(kind.Key);
            if (_variantsSeen[i] is { } seen && seen != variant) _touchedFlag = kind.Flag;
            _variantsSeen[i] = variant;
        }
        string pick = o.Choice("previewFlag");
        foreach (var kind in LedFlags.All)
            if (kind.Key == pick) return kind.Flag;
        return _touchedFlag;
    }

    private void Blank()
    {
        Array.Clear(_dots);
        Array.Clear(_levels);
    }

    private bool _hasWord;

    private static string WordOf(string show) => show switch { "gear" => "GEAR", "lap" => "LAP", "pos" => "POS", "left" => "LEFT", _ => "" };

    private static LedDot WordColor(string show) => show switch { "gear" => LedDot.Green, "left" => LedDot.Accent, _ => LedDot.Yellow };

    private void Layout(HudPainter p, HudView v, string show, bool framed, bool strip)
    {
        int lo = framed ? 4 : 1, hi = framed ? 26 : strip ? 28 : 29;
        string word = WordOf(show);
        var (box, pitch) = Geometry(p);
        _hasWord = word.Length > 0 && v.Options.Bool("word") && box.Width >= 90 * p.Density;
        int top = lo, height = hi - lo, wordTop = -1;
        if (_hasWord)
        {
            int numberRows = hi - lo - LedBoard.WordRows - 2;
            var area = new RectangleF(box.X, box.Y + lo * pitch, box.Width, (hi - lo) * pitch);
            Span<RectangleF> boxes = stackalloc RectangleF[2];
            HudArrange.Lay(area, false, 2 * pitch, v.Options.Arranged("ledboard.board", BoardParts), stackalloc float[] { numberRows * pitch, LedBoard.WordRows * pitch }, boxes);
            top = lo + (int)Math.Round((boxes[0].Y - area.Y) / pitch);
            wordTop = lo + (int)Math.Round((boxes[1].Y - area.Y) / pitch);
            height = numberRows;
        }
        if (top != _maskTop || height != _maskHeight) { _maskTop = top; _maskHeight = height; _nowMaskFor = _beforeMaskFor = "\0"; }
        string key = _hasWord ? word : "";
        if (key != _wordFor || wordTop != _wordTop)
        {
            _wordFor = key;
            _wordTop = wordTop;
            if (key.Length > 0) LedBoard.Word(_word, key, wordTop, p.P.Night ? LedDot.Accent : WordColor(show));
            else Array.Clear(_word);
        }
    }

    private void Numbers(HudPainter p, HudView v, string show, bool framed)
    {
        var o = v.Options;
        var f = v.Frame;
        double now = v.Now;
        var s = f.Session;
        double shift = s.ShiftRpm ?? s.ShiftLightFirstRpm ?? 0;
        double first = s.ShiftLightFirstRpm is { } fl && fl < shift ? fl : s.IdleRpm ?? 0;
        double limit = s.BlinkRpm ?? s.RedlineRpm ?? 0;
        bool sample = p.IsPreview && f.Simulated;
        string text = sample ? SampleText(show, now) : Text(v, show);
        double? rpm = sample ? SampleRpm(now, first, shift, limit) : f.Rpm;
        if (text != _shown)
        {
            _previous = _shown;
            _shown = text;
            _changedAt = _previous.Length == 0 ? double.NegativeInfinity : now;
        }
        string chosen = o.Choice("change");
        if (p.IsPreview && _changeSeen is not null && _changeSeen != chosen && _shown.Length > 0)
        {
            _previous = Replayed(_shown);
            _changedAt = now;
        }
        _changeSeen = chosen;
        if (_maskFramed != framed) { _maskFramed = framed; _nowMaskFor = _beforeMaskFor = "\0"; }
        bool gearRev = show == "gear" && o.Bool("rev") && shift > first;
        bool strip = !framed && gearRev;
        Layout(p, v, show, framed, strip);
        int x0 = framed ? 4 : 1, x1 = framed ? 26 : 29;
        if (_nowMaskFor != _shown) { LedBoard.Digits(_now, _shown, x0, x1, _maskTop, _maskHeight); _nowMaskFor = _shown; }
        if (_beforeMaskFor != _previous) { LedBoard.Digits(_before, _previous, x0, x1, _maskTop, _maskHeight); _beforeMaskFor = _previous; }

        bool still = p.ReducedMotion;
        double since = still ? double.PositiveInfinity : now - _changedAt;
        double progress = Math.Clamp(since / ChangeSeconds, 0, 1);
        string change = _look == DotsLook ? o.Choice("change") : NoChange;
        _since = since;
        _numberArea = true;
        _numX0 = x0;
        _numX1 = x1;
        bool gear = show == "gear";
        bool rev = gearRev;
        double fill = rev ? LedBoard.RevFill(rpm, first, shift) : 0;
        bool limiter = gear && o.Bool("limiter") && LedBoard.OnLimiter(rpm, limit);
        bool place = show == "pos" && o.Bool("placeColors") && since < PlaceFlashSeconds && Number(_previous) is { } was && Number(_shown) is { } isNow && was != isNow;
        bool gained = place && Number(_shown) < Number(_previous);
        int? left = show == "left" && o.Bool("lastLaps") ? Number(_shown) : null;
        bool finalLap = left == 1;
        bool steady = p.NoFlash;
        bool flashOn = !steady && (long)Math.Floor(now * 12) % 2 == 0;
        bool limiterBlink = limiter && !steady && (long)Math.Floor(now * 10) % 2 == 1;
        double lastPulse = left is <= 3 && !steady ? 0.55 + 0.45 * LedFlags.Ease(LedFlags.Tri(now / 0.8)) : 1;
        int span = _maskHeight + 2;
        int roll = place && progress < 1 ? (int)Math.Round(LedFlags.Ease(progress) * span) * (gained ? 1 : -1) : 0;
        bool segAnim = _look == SegmentLook && o.Choice("change") != NoChange && progress < 1;
        _segFade = segAnim ? (float)(0.25 + 0.75 * LedFlags.Ease(progress)) : 1;
        _segPop = _look == SegmentLook && o.Choice("change") != NoChange && since < PopGlowSeconds ? (float)(1 - since / PopGlowSeconds) : 0;
        _segShift = _look == SegmentLook && place && progress < 1 ? (float)((1 - LedFlags.Ease(progress)) * 0.3) * (gained ? 1 : -1) : 0;

        _numberLevel = limiterBlink ? 0 : left is <= 3 ? (float)lastPulse : 1;
        LedDot tint = show == "pos" ? LedDot.Yellow : LedDot.White;
        if (limiter) tint = LedDot.Red;
        else if (rev && fill >= 1) tint = flashOn ? LedDot.Red : LedDot.Blue;
        else if (rev && fill >= 0.85) tint = LedDot.Red;
        else if (rev && fill >= 0.6) tint = LedDot.Yellow;
        else if (place) tint = gained ? LedDot.Green : LedDot.Red;
        else if (!framed && finalLap) tint = LedDot.Yellow;
        else if (!framed && change == Pop && since < PopFlashSeconds) tint = LedDot.Yellow;

        for (int y = 0; y < LedBoard.Size; y++)
            for (int x = 0; x < LedBoard.Size; x++)
            {
                int i = y * LedBoard.Size + x;
                if (framed && LedBoard.IsFrame(x, y))
                {
                    var (c, k) = FrameDot(x, y, now, since, limiter, rev, fill, flashOn, place, gained, finalLap, change);
                    _dots[i] = c;
                    _levels[i] = (float)k;
                    continue;
                }
                if (strip && y == LedBoard.Size - 1)
                {
                    double at = (x + 0.5) / LedBoard.Size;
                    bool on = limiter || fill >= 1 ? flashOn || still : at <= fill;
                    _dots[i] = !on ? LedDot.Off : limiter ? LedDot.Red : fill >= 1 ? LedDot.Red : at < 0.4 ? LedDot.Green : at < 0.7 ? LedDot.Yellow : LedDot.Red;
                    _levels[i] = on ? 1 : 0;
                    continue;
                }
                if (_word[i] != LedDot.Off)
                {
                    _dots[i] = _word[i];
                    _levels[i] = 1f;
                    continue;
                }
                double level;
                if (roll != 0) level = Lit(_before, x, y + Math.Sign(roll) * Math.Abs(roll)) || Lit(_now, x, y + Math.Sign(roll) * (Math.Abs(roll) - span)) ? 1 : 0;
                else level = DigitLevel(x, y, change, progress, since, framed);
                if (limiterBlink) level = 0;
                else if (level > 0 && left is <= 3) level *= lastPulse;
                _dots[i] = level > 0 ? tint : LedDot.Off;
                _levels[i] = (float)level;
            }
        _tint = tint;
    }

    private static (LedDot, double) FrameDot(int x, int y, double now, double since, bool limiter, bool rev, double fill, bool flashOn,
        bool place, bool gained, bool finalLap, string change)
    {
        if (limiter) return (LedDot.Red, 1);
        if (rev && fill > 0)
        {
            if (fill >= 1) return (flashOn ? LedDot.Red : LedDot.Blue, 1);
            double at = LedBoard.BothSides(x, y);
            if (at > fill) return (LedDot.Off, 0);
            return (at < 0.6 ? LedDot.Green : at < 0.85 ? LedDot.Yellow : LedDot.Red, 1);
        }
        if (place) return (gained ? LedDot.Green : LedDot.Red, (long)Math.Floor(since * 8) % 2 == 0 ? 1 : 0.25);
        if (finalLap) return (LedDot.White, 0.45 + 0.55 * LedFlags.Ease(LedFlags.Tri(now / 0.7)));
        if (change == Pop && since < PopFlashSeconds) return (LedDot.White, 1);
        return (LedDot.Frame, 1);
    }

    private double DigitLevel(int x, int y, string change, double progress, double since, bool framed)
    {
        bool lit = Lit(_now, x, y);
        if (progress >= 1 || change == NoChange)
        {
            if (lit) return 1;
            return change == Pop && since < PopGlowSeconds && Near(x, y) ? 0.55 * (1 - since / PopGlowSeconds) : 0;
        }
        switch (change)
        {
            case Wipe:
                double edgeX = framed ? 3 + progress * 24 : progress * 30;
                if (Math.Abs(x - edgeX) < 0.8) return 1;
                return (x < edgeX ? lit : Lit(_before, x, y)) ? 1 : 0;
            case Dissolve:
                return (LedFlags.Hash(x, y, 3) < progress ? lit : Lit(_before, x, y)) ? 1 : 0;
            default:
                if (lit) return 1;
                return Near(x, y) ? 0.55 * (1 - since / PopGlowSeconds) : 0;
        }
    }

    private static string Replayed(string shown) => Number(shown) is { } n ? (n > 1 ? n - 1 : n + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : "";

    private bool Near(int x, int y)
    {
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
                if (Lit(_now, x + i, y + j)) return true;
        return false;
    }

    private static bool Lit(LedDot[] mask, int x, int y) =>
        (uint)x < LedBoard.Size && (uint)y < LedBoard.Size && mask[y * LedBoard.Size + x] == LedDot.White;

    private static readonly string[] SampleGears = { "1", "2", "3", "4", "5", "6", "5", "4", "3", "2" },
        SamplePlaces = { "5", "4", "4", "3", "4", "4", "2", "3" }, SampleLeft = { "5", "4", "3", "2", "1" },
        SampleLaps = { "8", "9", "10", "11", "12", "13" };

    private const double GearStep = 0.9, PlaceStep = 1.2, LapStep = 1.4, LimiterEvery = 4;

    private static string SampleText(string show, double now) => show switch
    {
        "pos" => SamplePlaces[(int)(now / PlaceStep) % SamplePlaces.Length],
        "left" => SampleLeft[(int)(now / LapStep) % SampleLeft.Length],
        "lap" => SampleLaps[(int)(now / LapStep) % SampleLaps.Length],
        _ => SampleGears[(int)(now / GearStep) % SampleGears.Length],
    };

    private static double? SampleRpm(double now, double first, double shift, double limit)
    {
        if (shift <= first) return null;
        long step = (long)(now / GearStep);
        double phase = now / GearStep - step;
        if (limit > shift && step % LimiterEvery == LimiterEvery - 1 && phase > 0.55) return limit + 50;
        return first + (shift - first) * Math.Min(1.04, phase * 1.12);
    }

    private static int? Number(string text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    internal static string Text(HudView v, string show)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        int? n = show switch
        {
            "lap" => f.Lap is > 0 and var lap ? lap : null,
            "pos" => (uint)me < TelemetryFrame.MaxCars && f.CarPosition[me] > 0 ? f.CarPosition[me] : null,
            "left" => v.Race.LapsToGo(f) is { } togo ? (int)Math.Ceiling(togo) : null,
            _ => null,
        };
        if (show == "gear") return f.Gear is { } g ? InputsWidget.GearText(g) : "";
        return n is >= 0 and < 1000 ? n.Value.ToString(CultureInfo.InvariantCulture) : "";
    }

    private static (RectangleF Box, float Pitch) Geometry(HudPainter p)
    {
        var b = p.Bounds;
        float side = Math.Min(b.Width, b.Height);
        var outer = new RectangleF(b.X + (b.Width - side) / 2, b.Y + (b.Height - side) / 2, side, side);
        float bezel = side < 100 ? 0.05f : 0.07f;
        var recess = outer.Inflated(-side * bezel, -side * bezel);
        float inset = recess.Width * (side < 100 ? 0.025f : 0.04f);
        var box = recess.Inflated(-inset, -inset);
        return (box, box.Width / LedBoard.Size);
    }

    private static Color Neon(Color c) => c.GetSaturation() < 0.2f ? HudPalette.Mix(c, Color.White, 0.4) : HudPalette.Deep(c, 0.58f, 1f);

    private void Paint(HudPainter p, Color frame)
    {
        var b = p.Bounds;
        float side = Math.Min(b.Width, b.Height);
        var outer = new RectangleF(b.X + (b.Width - side) / 2, b.Y + (b.Height - side) / 2, side, side);
        float rim = MathF.Max(1, MathF.Round(side * 0.012f));
        float bezel = side < 100 ? 0.05f : 0.07f;
        p.Fill(outer, HousingEdge, side * 0.09f);
        p.Fill(outer.Inflated(-rim, -rim), Housing, side * 0.09f - rim);
        var recess = outer.Inflated(-side * bezel, -side * bezel);
        p.Fill(recess, Recess, side * 0.04f);
        var (box, pitch) = Geometry(p);
        bool fine = pitch * p.PixelScale < 3.2f;
        bool drawn = _numberArea && _look == SegmentLook;
        bool flip = _look == FlipLook;
        float r = pitch * (fine ? 0.46f : 0.36f);
        if (fine) p.Fill(box, HudPalette.Mix(Recess, Unlit, 0.55));
        for (int y = 0; y < LedBoard.Size; y++)
            for (int x = 0; x < LedBoard.Size; x++)
            {
                int i = y * LedBoard.Size + x;
                var full = _dots[i] switch
                {
                    LedDot.White => p.P.Night ? p.P.Text : HudPalette.FlagWhite,
                    LedDot.Yellow => HudPalette.FlagYellow,
                    LedDot.Green => HudPalette.FlagGreen,
                    LedDot.Blue => HudPalette.FlagBlue,
                    LedDot.Red => HudPalette.FlagRed,
                    LedDot.Orange => HudPalette.FlagOrange,
                    LedDot.Frame => frame,
                    LedDot.Accent => p.P.AccentText,
                    _ => Unlit,
                };
                if (_word[i] != LedDot.Off && _dots[i] == _word[i]) full = HudPalette.Mix(full, Color.White, 0.3);
                if (full != Unlit) full = Neon(full);
                float level = full == Unlit ? 0 : MathF.Round(_levels[i] * Levels) / Levels;
                float cx = box.X + (x + 0.5f) * pitch, cy = box.Y + (y + 0.5f) * pitch;
                if (drawn && InNumber(x, y)) continue;
                if (flip)
                {
                    FlipDisc(p, x, y, cx, cy, r * 1.22f, level > 0 ? full : Unlit, fine);
                    continue;
                }
                if (level <= 0)
                {
                    if (!fine) DotShape(p, cx, cy, r, Unlit);
                    continue;
                }
                if (fine)
                {
                    var c = level >= 1 ? full : HudPalette.Mix(Unlit, full, level);
                    float x0 = p.Snap(box.X + x * pitch), y0 = p.Snap(box.Y + y * pitch);
                    p.Fill(RectangleF.FromLTRB(x0, y0, p.Snap(box.X + (x + 1) * pitch), p.Snap(box.Y + (y + 1) * pitch)), c);
                    continue;
                }
                if (level > 0.5f) DotShape(p, cx, cy, r * 2.1f, HudPalette.Alpha(full, (int)(45 * (level - 0.5f) * 2)));
                if (level > 0.5f) DotShape(p, cx, cy, r * 1.45f, HudPalette.Alpha(full, (int)(130 * (level - 0.5f) * 2)));
                DotShape(p, cx, cy, r, level >= 1 ? full : HudPalette.Mix(Unlit, full, level));
            }
        if (drawn) DrawNumber(p, box, pitch);
    }

    private string _look = DotsLook, _shape = Round;
    private bool _numberArea;
    private int _numX0, _numX1;
    private float _numberLevel = 1, _segFade = 1, _segPop, _segShift;
    private double _since = double.PositiveInfinity;
    private LedDot _tint = LedDot.White;
    private readonly PointF[] _poly = new PointF[6], _quad = new PointF[4];

    private bool InNumber(int x, int y) => x >= _numX0 && x < _numX1 && y >= _maskTop && y < _maskTop + _maskHeight;

    private void DotShape(HudPainter p, float cx, float cy, float r, Color c)
    {
        switch (_shape)
        {
            case Square:
                p.G.FillRectangle(p.Brush(c), cx - r * 0.9f, cy - r * 0.9f, r * 1.8f, r * 1.8f);
                break;
            case Diamond:
                _quad[0] = new PointF(cx, cy - r * 1.2f);
                _quad[1] = new PointF(cx + r * 1.2f, cy);
                _quad[2] = new PointF(cx, cy + r * 1.2f);
                _quad[3] = new PointF(cx - r * 1.2f, cy);
                p.G.FillPolygon(p.Brush(c), _quad);
                break;
            default:
                p.Dot(cx, cy, r, c);
                break;
        }
    }

    internal static float FlipTurn(double since, int column)
    {
        double t = (since - column * FlipStagger) / FlipSeconds;
        return t <= 0 ? 0 : t >= 1 ? 1 : (float)t;
    }

    private void FlipDisc(HudPainter p, int x, int y, float cx, float cy, float r, Color face, bool fine)
    {
        var back = HudPalette.Mix(Recess, Unlit, 0.6);
        bool digit = _numberArea && InNumber(x, y);
        float width = 1;
        if (digit && Lit(_now, x, y) != Lit(_before, x, y) && _since < FlipSeconds + LedBoard.Size * FlipStagger)
        {
            float t = FlipTurn(_since, x);
            width = MathF.Abs(MathF.Cos(t * MathF.PI));
            if (t < 0.5f) face = Lit(_before, x, y) ? face == Unlit ? Neon(Tinted(_tint)) : face : Unlit;
        }
        if (fine)
        {
            p.G.FillRectangle(p.Brush(face == Unlit ? back : face), cx - r * width * 0.8f, cy - r * 0.8f, r * width * 1.6f, r * 1.6f);
            return;
        }
        DotShape(p, cx, cy, r * 1.08f, HudPalette.Mix(Recess, Color.Black, 0.3));
        if (width < 0.06f) return;
        var c = face == Unlit ? back : face;
        if (_shape == Round) p.G.FillEllipse(p.Brush(c), cx - r * width, cy - r, r * 2 * width, r * 2);
        else p.G.FillRectangle(p.Brush(c), cx - r * 0.9f * width, cy - r * 0.9f, r * 1.8f * width, r * 1.8f);
    }

    private Color Tinted(LedDot dot) => dot switch
    {
        LedDot.Yellow => HudPalette.FlagYellow,
        LedDot.Green => HudPalette.FlagGreen,
        LedDot.Blue => HudPalette.FlagBlue,
        LedDot.Red => HudPalette.FlagRed,
        LedDot.Orange => HudPalette.FlagOrange,
        _ => HudPalette.FlagWhite,
    };

    private void DrawNumber(HudPainter p, RectangleF box, float pitch)
    {
        if (_shown.Length == 0) return;
        var area = RectangleF.FromLTRB(box.X + _numX0 * pitch, box.Y + _maskTop * pitch, box.X + _numX1 * pitch, box.Y + (_maskTop + _maskHeight) * pitch);
        int n = _shown.Length;
        float gap = area.Width * 0.06f;
        float digitW = Math.Min((area.Width - gap * (n - 1)) / n, area.Height * 0.56f);
        float dx = area.X + (area.Width - digitW * n - gap * (n - 1)) / 2;
        var lit = Neon(Tinted(_tint));
        if (p.P.Night && _tint == LedDot.White) lit = Neon(p.P.Text);
        for (int i = 0; i < n; i++, dx += digitW + gap) Segments(p, new RectangleF(dx, area.Y + area.Height * (0.04f + _segShift), digitW, area.Height * 0.92f), _shown[i], lit);
    }

    private void Segments(HudPainter p, RectangleF r, char c, Color lit)
    {
        string on = LedBoard.SevenSegments(c);
        float t = Math.Max(1.5f, r.Width * 0.17f), h = t / 2, mid = r.Y + r.Height / 2, sk = r.Width * 0.06f;
        var off = HudPalette.Mix(Unlit, Recess, 0.2);
        float level = _numberLevel * _segFade;
        var color = level >= 1 ? lit : HudPalette.Mix(off, lit, level);
        if (_segPop > 0 && level > 0) color = HudPalette.Mix(color, Color.White, 0.5 * _segPop);
        int glow = 70 + (int)(110 * _segPop);
        for (int k = 0; k < 7; k++)
        {
            char seg = (char)('a' + k);
            bool horizontal = seg is 'a' or 'g' or 'd';
            float x0, y0, x1, y1;
            switch (seg)
            {
                case 'a': x0 = r.X + h; x1 = r.Right - h; y0 = y1 = r.Y + h; break;
                case 'g': x0 = r.X + h; x1 = r.Right - h; y0 = y1 = mid; break;
                case 'd': x0 = r.X + h; x1 = r.Right - h; y0 = y1 = r.Bottom - h; break;
                case 'f': x0 = x1 = r.X + h; y0 = r.Y + h; y1 = mid; break;
                case 'b': x0 = x1 = r.Right - h; y0 = r.Y + h; y1 = mid; break;
                case 'e': x0 = x1 = r.X + h; y0 = mid; y1 = r.Bottom - h; break;
                default: x0 = x1 = r.Right - h; y0 = mid; y1 = r.Bottom - h; break;
            }
            float inset = t * 0.12f;
            if (horizontal)
            {
                x0 += inset; x1 -= inset;
                _poly[0] = new PointF(x0, y0); _poly[1] = new PointF(x0 + h, y0 - h); _poly[2] = new PointF(x1 - h, y0 - h);
                _poly[3] = new PointF(x1, y0); _poly[4] = new PointF(x1 - h, y0 + h); _poly[5] = new PointF(x0 + h, y0 + h);
            }
            else
            {
                y0 += inset; y1 -= inset;
                _poly[0] = new PointF(x0, y0); _poly[1] = new PointF(x0 + h, y0 + h); _poly[2] = new PointF(x0 + h, y1 - h);
                _poly[3] = new PointF(x0, y1); _poly[4] = new PointF(x0 - h, y1 - h); _poly[5] = new PointF(x0 - h, y0 + h);
            }
            for (int j = 0; j < 6; j++) _poly[j] = new PointF(_poly[j].X + sk * (mid - _poly[j].Y) / (r.Height / 2), _poly[j].Y);
            bool isOn = on.Contains(seg) && level > 0;
            if (isOn && !p.ReducedGlow) p.G.DrawPolygon(p.Pen(HudPalette.Alpha(color, glow), t * (0.5f + 0.6f * _segPop)), _poly);
            p.G.FillPolygon(p.Brush(isOn ? color : off), _poly);
        }
    }
}
