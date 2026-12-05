using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class StreamCoverWidget : HudWidget
{
    public const string Wordmark = "wordmark", Hatched = "hatched", Card = "card", Scan = "scan", Picture = "picture";
    public const long MaxPictureBytes = 40L * 1024 * 1024;
    private const int MaxPictureSide = 2560;
    private const double ScanPeriod = 5;
    public const double W = 420, H = 220;
    private const string Word = "VELOCITA";

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Wordmark,
            new HudChoice(Wordmark, "Wordmark", "The Velocita wordmark with session info under it"),
            new HudChoice(Hatched, "Hatched", "A hatched cover with a lock, the session and a clock"),
            new HudChoice(Card, "Driver card", "Your number, license, iRating and best lap"),
            new HudChoice(Scan, "Scan lines", "The wordmark behind faint scan lines, with a slow bright line rolling down"),
            new HudChoice(Picture, "Your picture", "A picture you pick, filling the cover")),
        HudOption.File("picture", "Picture", "Pictures (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif", "Stays on this PC; the cover reads it from where it is"),
        HudOption.Bool("countdown", "Race start countdown", false, "Time until the race session starts, from the session lengths left before it. Hidden once the race session is on."),
        HudOption.Bool("info", "Session tiles", true, "Session, time left and track temperature along the bottom"),
        HudOption.Bool("live", "Live tag", true),
        HudOption.Bool("clock", "Clock", true),
        HudOption.Bool("lock", "Lock", true),
        HudOption.Bool("license", "License and iRating", true),
        HudOption.Bool("stats", "Best lap, laps and incidents", true),
        HudOption.Bool("footer", "Garage footer", true, "“In the garage” with the session and time left"),
    };

    private static readonly string[] Letters = { "V", "E", "L", "O", "C", "I", "T", "A" };
    private static readonly string[] WordmarkParts = { "wordmark", "info" };
    private static readonly string[] SessionCells = { "session", "left", "track" };
    private static readonly string[] HatchedParts = { "lock", "title", "session" };
    private static readonly string[] CardParts = { "driver", "stats", "footer" };
    private static readonly string[] CardDriver = { "number", "details" };
    private static readonly string[] CardStats = { "best", "laps", "incidents" };

    public override bool HasContent(HudView v) => v.Frame.Status == SimStatus.Connected && v.Frame.IsInGarage;

    public static bool Moves(HudOptions o) => o.Choice("style") == Scan;

    private Bitmap? _picture;
    private string _pictureFor = "";
    private bool _pictureFailed;

    public override void Dispose()
    {
        _picture?.Dispose();
        _picture = null;
    }

    private Bitmap? PictureOf(string path)
    {
        if (path == _pictureFor) return _picture;
        _pictureFor = path;
        _picture?.Dispose();
        _picture = null;
        _pictureFailed = false;
        if (path.Length == 0) return null;
        try
        {
            var file = new System.IO.FileInfo(path);
            if (!file.Exists || file.Length > MaxPictureBytes) { _pictureFailed = true; return null; }
            using var stream = file.OpenRead();
            using var image = Image.FromStream(stream, false, true);
            float scale = Math.Min(1f, MaxPictureSide / (float)Math.Max(image.Width, image.Height));
            _picture = new Bitmap(image, Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
        }
        catch (Exception ex) when (ex is System.IO.IOException or ArgumentException or UnauthorizedAccessException or OutOfMemoryException or NotSupportedException)
        {
            _pictureFailed = true;
        }
        return _picture;
    }

    internal static double? ToRaceStart(IReadOnlyList<SessionEntry> sessions, int current, double? remain)
    {
        int at = -1;
        for (int i = 0; i < sessions.Count; i++) if (sessions[i].Number == current) { at = i; break; }
        if (at < 0 || sessions[at].Kind == SessionKind.Race || remain is not { } left || !double.IsFinite(left) || left < 0) return null;
        double total = left;
        for (int i = at + 1; i < sessions.Count; i++)
        {
            if (sessions[i].Kind == SessionKind.Race) return total;
            if (sessions[i].TimeSeconds is not (> 0 and < 86400)) return null;
            total += sessions[i].TimeSeconds!.Value;
        }
        return null;
    }

    private const double SampleStart = 512;

    private static string? StartText(HudPainter p, HudView v)
    {
        var f = v.Frame;
        double? left = ToRaceStart(f.Session.Sessions, f.SessionNum, f.SessionTimeRemain);
        if (left is null && p.IsPreview && f.Simulated) left = SampleStart;
        return left is { } l ? RaceFormat.Clock(l) : null;
    }

    private const string StartLabel = "RACE STARTS IN ABOUT";

    private static float CountdownStrip(HudPainter p, HudView v, RectangleF b)
    {
        if (!v.Options.Bool("countdown") || StartText(p, v) is not { } time) return 0;
        float d = p.Density;
        var font = p.Font(15f, true);
        float h = p.LineHeight(font) + 10 * d;
        var strip = new RectangleF(b.X, b.Y, b.Width, h);
        p.Fill(strip, HudPalette.Alpha(p.P.Accent, p.P.Dark ? 46 : 60));
        p.Fill(new RectangleF(b.X, strip.Bottom - d, b.Width, d), HudPalette.Alpha(p.P.Accent, 140));
        float lw = p.Measure(StartLabel, p.Label) + 2, tw = p.Measure(time, font) + 2, gap = 10 * d;
        float x = b.X + (b.Width - lw - gap - tw) / 2;
        if (lw + gap + tw > b.Width - 12 * d) { x = b.X + (b.Width - tw) / 2; lw = -gap; }
        else p.Text(StartLabel, p.Label, p.P.Muted, new RectangleF(x, strip.Y, lw, h), HAlign.Left, VAlign.Center, false);
        p.Number(time, font, p.P.Heading, new RectangleF(x + lw + gap, strip.Y, tw, h), HAlign.Left, VAlign.Center);
        return h;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v)) return;
        if (!v.Frame.IsInGarage && !p.IsPreview && !v.Frame.Simulated)
        {
            p.Panel();
            p.Text("Shows on iRacing's garage screen", p.Small, p.P.Faint, p.Bounds.Inflated(-10 * p.Density, 0), HAlign.Center, VAlign.Center);
            return;
        }
        var b = p.Bounds;
        float radius = p.Look.Corner > 0 ? Math.Min(p.Look.Corner, 8) : 0;
        p.Fill(b, p.P.Surface, radius);
        var clip = p.ClipEnds(b, radius, true, true);
        string style = v.Options.Choice("style");
        if (style == Picture) DrawPicture(p, v, b);
        float strip = CountdownStrip(p, v, b);
        p.Inset(0, strip, 0, 0);
        b = p.Bounds;
        switch (style)
        {
            case Hatched: DrawHatched(p, v, b); break;
            case Card: DrawCard(p, v, b); break;
            case Picture: PictureInfo(p, v, b); break;
            case Scan:
                DrawWordmark(p, v, b);
                ScanLines(p, v, b);
                break;
            default: DrawWordmark(p, v, b); break;
        }
        p.EndInset();
        p.Unclip(clip);
    }

    private const double BreathPeriod = 2.6;

    private static float Breath(HudPainter p, HudView v) =>
        p.IsPreview && v.Frame.Simulated && !p.ReducedMotion ? 0.35f + 0.65f * (float)(0.5 + 0.5 * Math.Cos(2 * Math.PI * (v.Now % BreathPeriod) / BreathPeriod)) : 1f;

    private static Color Breathe(Color c, float k) => LapsWidget.Fade(c, k);

    private static string TimeLeft(HudView v) => Strips.TimeLeft(v) ?? Strips.LapsLeft(v) ?? RaceFormat.Missing;

    private static string TimeLeftLabel(HudView v) => Strips.TimeLeft(v) is null && Strips.LapsLeft(v) is not null ? "Laps left" : "Time left";

    private static string Clock(HudView v)
    {
        var f = v.Frame;
        if (f.RawValue("SessionTimeOfDay") is { } seconds && double.IsFinite(seconds) && seconds >= 0)
            return RaceFormat.TimeOfDay(DateTime.Today.AddSeconds(seconds % 86400), v.Settings.Clock24h);
        return RaceFormat.TimeOfDay(DateTime.Now, v.Settings.Clock24h);
    }

    private static string FootSession(HudView v)
    {
        string? time = Strips.TimeLeft(v);
        if (time is not null && v.Frame.SessionTimeRemain is not null) return PooledText.Concat(v.Race.SessionLabel, " · ", PooledText.Concat(time, " left"));
        if (Strips.LapsLeft(v) is { } laps) return PooledText.Concat(v.Race.SessionLabel, " · ", PooledText.Concat(laps, " laps left"));
        return v.Race.SessionLabel;
    }

    private static void SessionTiles(HudPainter p, HudView v, RectangleF r)
    {
        float gap = 6 * p.Density;
        Span<RectangleF> cells = stackalloc RectangleF[3];
        p.Arrange(v, "cover.wordmark.info", r, true, gap, SessionCells, stackalloc float[] { 0, 0, 0 }, cells);
        var font = p.Font(19f, true);
        CarPanelKit.Stat(p, cells[0], v.Race.SessionLabel, "Session", null, font, true, HAlign.Center);
        CarPanelKit.Stat(p, cells[1], TimeLeft(v), TimeLeftLabel(v), null, font, true, HAlign.Center);
        CarPanelKit.Stat(p, cells[2], RaceFormat.Temp(v.Frame.TrackTemp, v.TempUnits), "Track", null, font, true, HAlign.Center);
    }

    private static void DrawWordmark(HudPainter p, HudView v, RectangleF b)
    {
        float d = p.Density, pad = 10 * d;
        float tileH = CarPanelKit.StatHeight(p, p.Font(19f, true)) + 4 * d;
        bool info = v.Options.Bool("info");
        p.Need(b.Width, 130 * d + (info ? tileH + pad : 0));
        bool showStrip = info && b.Height - tileH - pad >= 70 * d;
        float stripH = tileH + pad;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "cover.wordmark", b, false, 0, WordmarkParts, stackalloc float[] { 0, showStrip ? stripH : -1 }, parts);
        if (showStrip)
        {
            var strip = new RectangleF(parts[1].X, parts[1].Y, parts[1].Width, stripH);
            bool below = strip.Y > b.Y;
            SessionTiles(p, v, RectangleF.FromLTRB(strip.X + pad, below ? strip.Y : strip.Y + pad, strip.Right - pad, below ? strip.Bottom - pad : strip.Bottom));
        }

        var top = parts[0];
        float labelH = p.LineHeight(p.Label), ruleH = 3 * d, gapY = 10 * d;
        bool extras = true;
        float px = Math.Min((top.Height - labelH - ruleH - gapY * 2) * 0.9f, b.Width / 8.5f);
        if (px < 24 * d) { extras = false; px = Math.Min(top.Height * 0.9f, b.Width / 8.5f); }
        if (px < 10) return;
        float tracking = px * 0.32f, width = 0, inkH = 0;
        foreach (var letter in Letters)
        {
            var size = p.DisplaySize(letter, px);
            width += size.Width;
            inkH = Math.Max(inkH, size.Height);
        }
        width += tracking * (Letters.Length - 1);
        float block = extras ? inkH + gapY + ruleH + gapY + labelH : inkH;
        float y = top.Y + (top.Height - block) / 2, x = b.X + (b.Width - width) / 2;
        float breath = Breath(p, v);
        var letterInk = breath >= 0.999f ? p.P.Heading : HudPalette.Mix(p.P.Heading, p.P.Accent, 0.3 * (1 - breath));
        foreach (var letter in Letters)
        {
            var size = p.DisplaySize(letter, px);
            p.Display(letter, px, letterInk, new RectangleF(x, y, size.Width, inkH), HAlign.Left, VAlign.Bottom);
            x += size.Width + tracking;
        }
        if (!extras) return;
        float ruleW = 130 * d, rx = b.X + (b.Width - ruleW) / 2, ry = y + inkH + gapY;
        float k = Breath(p, v);
        var accent = Breathe(p.P.Accent, k);
        if (p.P.Dark && !p.ReducedGlow)
        {
            var glow = HudPalette.Alpha(p.P.Accent, (int)(60 * k));
            p.Gradient(new RectangleF(rx, ry - 2 * d, ruleW / 2, ruleH + 4 * d), HudPalette.Alpha(p.P.Accent, 0), glow);
            p.Gradient(new RectangleF(rx + ruleW / 2, ry - 2 * d, ruleW / 2, ruleH + 4 * d), glow, HudPalette.Alpha(p.P.Accent, 0));
        }
        p.Gradient(new RectangleF(rx, ry, ruleW / 2, ruleH), HudPalette.Alpha(p.P.Accent, 0), accent);
        p.Gradient(new RectangleF(rx + ruleW / 2, ry, ruleW / 2, ruleH), accent, HudPalette.Alpha(p.P.Accent, 0));
        p.Text(p.LabelText("Setup hidden"), p.Label, p.P.Muted, new RectangleF(b.X, y + inkH + gapY * 2 + ruleH, b.Width, labelH), HAlign.Center, VAlign.Center);
    }

    private void DrawPicture(HudPainter p, HudView v, RectangleF b)
    {
        var image = PictureOf(v.Options.Value("picture"));
        if (image is null) return;
        float scale = Math.Max(b.Width / image.Width, b.Height / image.Height);
        float sw = b.Width / scale, sh = b.Height / scale;
        var source = new RectangleF((image.Width - sw) / 2, (image.Height - sh) / 2, sw, sh);
        var quality = p.G.InterpolationMode;
        p.G.InterpolationMode = InterpolationMode.HighQualityBicubic;
        p.G.DrawImage(image, b, source, GraphicsUnit.Pixel);
        p.G.InterpolationMode = quality;
    }

    private static readonly string[] PictureParts = { "picture", "info" };

    private void PictureInfo(HudPainter p, HudView v, RectangleF b)
    {
        float d = p.Density, pad = 10 * d;
        float tileH = CarPanelKit.StatHeight(p, p.Font(19f, true)) + 4 * d;
        bool info = v.Options.Bool("info") && b.Height - tileH - pad >= 50 * d;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "cover.picture", b, false, 0, PictureParts, stackalloc float[] { 0, info ? tileH + pad : -1 }, parts);
        if (_picture is null)
        {
            var box = parts[0].Inflated(-8 * d, -8 * d);
            p.Outline(box, HudPalette.Alpha(p.P.Text, (int)(50 + 90 * (1 - Breath(p, v)))), d, p.CornerRadius(6));
            string text = _pictureFailed ? "Couldn't open the picture" : "Pick a picture in this widget's settings";
            p.Text(text, p.Small, p.P.Muted, box.Inflated(-8 * d, 0), HAlign.Center, VAlign.Center);
        }
        if (!info) return;
        var strip = parts[1];
        p.Fill(strip, HudPalette.Alpha(HudPalette.Mix(p.P.Bg, Color.Black, 0.5), 190));
        SessionTiles(p, v, strip.Inflated(-pad, -pad / 2));
    }

    private static void ScanLines(HudPainter p, HudView v, RectangleF b)
    {
        float d = p.Density, step = Math.Max(2, MathF.Round(3 * d));
        var line = HudPalette.Alpha(Color.Black, p.P.Dark ? 70 : 30);
        var brush = p.Brush(line);
        float thick = Math.Max(1, step / 3);
        for (float y = b.Y; y < b.Bottom; y += step) p.G.FillRectangle(brush, b.X, y, b.Width, thick);
        if (p.ReducedMotion) return;
        double phase = v.Now / ScanPeriod % 1;
        if (phase < 0) phase += 1;
        float band = 26 * d, top = b.Y - band + (float)phase * (b.Height + band * 2);
        for (int i = 0; i < 6; i++)
        {
            float t = i / 5f, h = band / 6;
            int alpha = (int)((p.P.Dark ? 26 : 18) * (1 - MathF.Abs(t - 0.5f) * 2) + 4);
            p.G.FillRectangle(p.Brush(HudPalette.Alpha(p.P.Heading, alpha)), b.X, top + i * h, b.Width, h);
        }
        p.G.FillRectangle(p.Brush(HudPalette.Alpha(p.P.Heading, p.P.Dark ? 40 : 28)), b.X, top + band / 2, b.Width, Math.Max(1, d));
    }

    private static void DrawHatched(HudPainter p, HudView v, RectangleF b)
    {
        float d = p.Density;
        var band = HudPalette.Alpha(p.P.Text, p.P.Dark ? 12 : 16);
        var state = p.G.Save();
        p.G.SetClip(b, CombineMode.Intersect);
        float step = 28 * d, width = 14 * d * 0.7071f;
        var pen = p.Pen(band, width);
        for (float x = b.X - b.Height; x < b.Right + step; x += step) p.G.DrawLine(pen, x, b.Bottom, x + b.Height, b.Y);
        p.G.Restore(state);

        float pad = 12 * d;
        var chipFont = p.Font(11.5f, true);
        string live = p.LabelText("Live");
        float ch = p.LineHeight(chipFont) + 6 * d, dotR = 3 * d;
        float cw = p.Measure(live, chipFont) + 20 * d + dotR * 2;
        bool showLive = v.Options.Bool("live"), showClock = v.Options.Bool("clock");
        if (showLive)
        {
            var chip = new RectangleF(b.X + pad, b.Y + pad, cw, ch);
            float k = Breath(p, v);
            p.Fill(chip, k >= 0.999f ? p.P.Accent : HudPalette.Mix(p.Solid(p.P.Surface, 255), p.P.Accent, 0.55 + 0.45 * k), p.CornerRadius(5));
            p.Dot(chip.X + 10 * d, chip.Y + ch / 2, dotR, Breathe(p.P.OnAccent, k));
            p.Text(live, chipFont, p.P.OnAccent, new RectangleF(chip.X + 10 * d + dotR + 5 * d, chip.Y, cw - 15 * d - dotR, ch), HAlign.Left, VAlign.Center, false);
        }
        if (showClock)
        {
            string clock = Clock(v);
            var clockFont = p.Font(14f, true);
            float clockW = p.Measure(clock, clockFont) + 14 * d;
            var clockBox = new RectangleF(b.Right - pad - clockW, b.Y + pad, clockW, ch);
            p.Fill(clockBox, HudPalette.Alpha(p.P.Bg, 150), p.CornerRadius(4));
            p.Text(clock, clockFont, p.P.Heading, clockBox, HAlign.Center, VAlign.Center, false);
        }
        if (!showLive && !showClock) ch = 0;

        const float px = 28f;
        float titleH = p.DisplaySize("Sh", px).Height + 12 * d, subH = p.LineHeight(p.Small) + 8 * d;
        float room = b.Height - pad * 2 - ch * 2;
        float badge = Math.Clamp(room - titleH - subH - 10 * d, 0, 64 * d);
        p.Need(b.Width, pad * 2 + ch * 2 + 40 * d + titleH + subH + 10 * d);
        bool lockShown = v.Options.Bool("lock") && badge >= 28 * d;
        float lockH = lockShown ? badge + 10 * d : -1;
        float block = (lockShown ? lockH : 0) + titleH + subH;
        var area = new RectangleF(b.X + pad, Math.Max(b.Y + (b.Height - block) / 2, b.Y + pad + ch + 4 * d), b.Width - pad * 2, block);
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "cover.hatched", area, false, 0, HatchedParts, stackalloc float[] { lockH, titleH, subH }, parts);
        if (lockShown)
        {
            bool below = parts[0].Y > parts[1].Y;
            float cx = b.X + b.Width / 2, cy = (below ? parts[0].Bottom - badge / 2 : parts[0].Y + badge / 2), r = badge / 2;
            if (p.P.Dark && !p.ReducedGlow) p.Dot(cx, cy, r + 6 * d, HudPalette.Alpha(p.P.Accent, 40));
            p.Dot(cx, cy, r, HudPalette.Alpha(Color.Black, 150));
            p.Outline(new RectangleF(cx - r + 1.5f * d, cy - r + 1.5f * d, r * 2 - 3 * d, r * 2 - 3 * d), p.P.Accent, 3 * d, r);
            Lock(p, cx, cy, badge * 0.5f, Color.White);
        }
        string sub = FootSession(v);
        var subFont = p.Small;
        float tw = Math.Min(area.Width, Math.Max(p.DisplaySize("Setup hidden", px).Width, p.Measure(sub, subFont)) + 44 * d);
        float tx = b.X + (b.Width - tw) / 2;
        var plate = HudPalette.Alpha(HudPalette.Mix(p.P.Bg, Color.Black, 0.55), 220);
        bool joined = Math.Abs(parts[1].Bottom - parts[2].Y) < 1 || Math.Abs(parts[2].Bottom - parts[1].Y) < 1;
        float radius = p.CornerRadius(8) > 0 ? 8 * d : 0;
        if (joined) p.Fill(new RectangleF(tx, Math.Min(parts[1].Y, parts[2].Y), tw, titleH + subH), plate, radius);
        else
        {
            p.Fill(new RectangleF(tx, parts[1].Y, tw, titleH), plate, radius);
            p.Fill(new RectangleF(tx, parts[2].Y, tw, subH), plate, radius);
        }
        bool titleFirst = parts[1].Y < parts[2].Y;
        p.Display("Setup hidden", px, p.P.Heading, new RectangleF(tx, parts[1].Y + (titleFirst ? 8 * d : 4 * d), tw, titleH - 12 * d), HAlign.Center, VAlign.Center);
        p.Text(sub, subFont, p.P.Muted, new RectangleF(tx + 6 * d, parts[2].Y + (titleFirst ? 0 : 4 * d), tw - 12 * d, subH - 4 * d), HAlign.Center, VAlign.Center);
    }

    private static void Lock(HudPainter p, float cx, float cy, float size, Color c)
    {
        float stroke = Math.Max(1.5f, size * 0.09f);
        float bodyW = size * 0.66f, bodyH = size * 0.5f;
        var body = new RectangleF(cx - bodyW / 2, cy - bodyH / 2 + size * 0.16f, bodyW, bodyH);
        float shackleW = bodyW * 0.62f, shackleH = size * 0.42f;
        float sx = cx - shackleW / 2;
        p.G.DrawArc(p.Pen(c, stroke), sx, body.Y - shackleH, shackleW, shackleW, 180, 180);
        p.Line(sx, body.Y - shackleH + shackleW / 2, sx, body.Y, c, stroke);
        p.Line(sx + shackleW, body.Y - shackleH + shackleW / 2, sx + shackleW, body.Y, c, stroke);
        p.Fill(body, c, p.CornerRadius(4) > 0 ? 2 : 0);
        float hole = Math.Max(2, size * 0.1f);
        p.Dot(cx, body.Y + bodyH * 0.45f, hole / 2 + 0.5f, p.P.Bg);
    }

    private static void DrawCard(HudPainter p, HudView v, RectangleF b)
    {
        float d = p.Density, pad = 6 * d, gap = 6 * d;
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        var driver = f.Session.Player;
        var inner = b.Inflated(-pad, -pad);
        bool statsOn = v.Options.Bool("stats"), footOn = v.Options.Bool("footer");
        float tileH = statsOn ? CarPanelKit.StatHeight(p, p.Font(19f, true)) + 4 * d : 0, footH = p.LineHeight(p.SmallBold) + 14 * d;
        p.Need(b.Width, pad * 2 + 86 * d + (statsOn ? gap + tileH : 0) + (footOn ? gap + footH : 0));
        float headMin = 54 * d;
        bool showFoot = footOn && inner.Height - (statsOn ? tileH + gap : 0) - footH + pad >= headMin;
        bool showTiles = statsOn && inner.Height - (showFoot ? footH - pad : 0) - tileH - gap >= headMin;
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "cover.card", RectangleF.FromLTRB(b.X, inner.Y, b.Right, b.Bottom), false, gap, CardParts, stackalloc float[] { 0, showTiles ? tileH : -1, showFoot ? footH : -1 }, parts);
        var foot = new RectangleF(b.X, parts[2].Y, b.Width, footH);
        var tiles = new RectangleF(inner.X, parts[1].Y, inner.Width, tileH);
        var head = new RectangleF(inner.X, parts[0].Y, inner.Width, parts[0].Height);

        var classColor = driver is { } dc ? p.ClassColor(f.Session, dc.ClassId) : p.P.Accent;
        float numW = Math.Min(Math.Max(86 * d, head.Height * 0.9f), head.Width * 0.3f);
        Span<RectangleF> sides = stackalloc RectangleF[2];
        p.Arrange(v, "cover.card.driver", head, true, gap, CardDriver, stackalloc float[] { numW, 0 }, sides);
        var numBox = new RectangleF(sides[0].X, head.Y, numW, head.Height);
        p.Gradient(numBox, HudPalette.Mix(classColor, Color.White, 0.15), HudPalette.Mix(classColor, Color.Black, 0.3), p.CornerRadius(8) > 0 ? 8 * d : 0);
        var ink = HudPalette.On(classColor);
        string number = driver is { CarNumber.Length: > 0 } dn ? dn.CarNumber : RaceFormat.Missing;
        string cls = driver?.ClassLabel ?? "";
        float labelH = cls.Length > 0 && f.Session.NumCarClasses > 1 ? p.LineHeight(p.Label) : 0;
        float numPx = Math.Min((numBox.Height - labelH - 10 * d) * 0.95f, 40 * d);
        if (numPx > 8)
        {
            var size = p.DisplaySize(number, numPx);
            if (size.Width > numBox.Width - 10 * d) numPx *= (numBox.Width - 10 * d) / size.Width;
            size = p.DisplaySize(number, numPx);
            float blockH = size.Height + (labelH > 0 ? 4 * d + labelH : 0);
            float ny = numBox.Y + (numBox.Height - blockH) / 2;
            p.Display(number, numPx, ink, new RectangleF(numBox.X, ny, numBox.Width, size.Height), HAlign.Center, VAlign.Top);
            if (labelH > 0) p.Text(p.LabelText(cls), p.Label, HudPalette.Alpha(ink, 220), new RectangleF(numBox.X, ny + size.Height + 4 * d, numBox.Width, labelH), HAlign.Center, VAlign.Center);
        }

        var card = new RectangleF(sides[1].X, head.Y, sides[1].Width, head.Height);
        var text = card.Inflated(-4 * d, -4 * d);
        float badgeH = v.Options.Bool("license") ? p.LineHeight(p.Tiny) + 8 * d : 0, carH = p.LineHeight(p.Small);
        var nameFont = p.Fitting("Ag", 9999, text.Height - badgeH - carH - 4 * d, p.Font(22f, true), p.Big, p.Bold, p.SmallBold);
        float nameH = p.LineHeight(nameFont);
        float stack = nameH + badgeH + carH + 4 * d;
        float y = text.Y + Math.Max(0, (text.Height - stack) / 2);
        string name = driver is { } dname ? RaceFormat.Name(dname.Name.Length > 0 ? dname.Name : dname.TeamName, "full") : RaceFormat.Missing;
        p.Text(name, nameFont, p.P.Heading, new RectangleF(text.X, y, text.Width, nameH), HAlign.Left, VAlign.Center);
        y += nameH + 2 * d;
        if (driver is { } dl && v.Options.Bool("license") && y + badgeH <= text.Bottom + 1)
        {
            HudTable.Badge(p, new RectangleF(text.X, y, text.Width, badgeH), dl.License, dl.IRating, "both", false);
            y += badgeH + 2 * d;
        }
        if (y + carH <= text.Bottom + 1)
        {
            string car = driver is { CarName.Length: > 0 } dcar ? dcar.CarName : "";
            string track = f.Session.TrackDisplayName;
            string line = car.Length > 0 && track.Length > 0 ? PooledText.Concat(car, " · ", track) : car.Length > 0 ? car : track;
            p.Text(line, p.Small, p.P.Muted, new RectangleF(text.X, y, text.Width, carH), HAlign.Left, VAlign.Center);
        }

        if (showTiles)
        {
            Span<RectangleF> cells = stackalloc RectangleF[3];
            p.Arrange(v, "cover.card.stats", tiles, true, 6 * d, CardStats, stackalloc float[] { 0, 0, 0 }, cells);
            var statFont = p.Font(19f, true);
            double? best = (uint)me < TelemetryFrame.MaxCars && f.CarBestLap[me] > 0 ? f.CarBestLap[me] : f.LapBest is > 0 ? f.LapBest : null;
            CarPanelKit.Stat(p, cells[0], RaceFormat.LapTime(best), "Best lap", best is null ? p.P.Muted : p.P.Fastest, statFont, true, HAlign.Center);
            string laps = f.LapCompleted is { } lc && lc >= 0 ? PooledText.Number("", lc) : RaceFormat.Missing;
            CarPanelKit.Stat(p, cells[1], laps, "Laps", null, statFont, true, HAlign.Center);
            string inc = f.Incidents is { } i ? PooledText.Number("", i, "x") : RaceFormat.Missing;
            CarPanelKit.Stat(p, cells[2], inc, "Incidents", null, statFont, true, HAlign.Center);
        }

        if (!showFoot) return;
        p.Fill(foot, HudPalette.Alpha(p.P.Warn, (int)((p.P.Dark ? 45 : 60) * (0.4f + 0.6f * Breath(p, v)))));
        var footText = foot.Inflated(-12 * d, 0);
        p.Text("In the garage", p.SmallBold, p.P.WarnText, footText, HAlign.Left, VAlign.Center);
        p.Text(FootSession(v), p.SmallBold, p.P.WarnText, footText, HAlign.Right, VAlign.Center);
    }
}
