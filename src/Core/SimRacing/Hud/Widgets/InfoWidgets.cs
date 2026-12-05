using System.Drawing;
using System.Globalization;
using Core.Config;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class WeatherWidget : HudWidget
{
    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        TitleRow,
        HudOption.Choice("look", "Style", PanelLook, new HudChoice(PanelLook, "Panel", "The sky, a compass with the wind and what it means, a row per value and the track's surface"), new HudChoice(StripLook, "Strip", "The sky, temperatures, humidity and wind side by side"),
            new HudChoice(ChipsLook, "Chip row", "Temperatures, wind, humidity and the track's surface as one row of chips")),
        HudOption.Columns("rows", "Rows", "track,air,humidity,rain,rubber",
            new HudChoice("track", "Track temperature"), new HudChoice("air", "Air temperature"), new HudChoice("wind", "Wind"), new HudChoice("humidity", "Humidity"),
            new HudChoice("rain", "Rain"), new HudChoice("fog", "Fog"), new HudChoice("rubber", "Rubber", "From the session information"), new HudChoice("trend", "Track temperature change (10 min)"),
            new HudChoice(RainTrendRow, "Rain trend", "Whether the rain got heavier or eased over the last 10 minutes. iRacing doesn't publish a forecast or a chance of rain"),
            new HudChoice(TrackGraphRow, "Track temperature graph", "The track temperature since the session started, as a small line")),
        HudOption.Bool("sky", "Sky", true, "The sky's icon and name with the track's state and rain"),
        HudOption.Bool("wetBar", "Track surface bar", true),
        HudOption.Bool("wetLevel", "Wetness as a level", true, "Adds 0/6 (dry) to 6/6 (extremely wet) after the track's state. iRacing reports these steps only, not a percentage."),
        HudOption.Choice("temp", "Temperatures in", "units", new HudChoice("units", "Overlay units"), new HudChoice("c", "°C"), new HudChoice("f", "°F"), new HudChoice("both", "°C and °F")),
        HudOption.Bool("wind", "Wind", true, "A compass with an arrow showing where the wind blows and a word for it: red Headwind, amber Crosswind, green Tailwind"),
        HudOption.Bool("turn", "Arrow turns with the car", true, "On: up = straight ahead. Off: up = north."),
        HudOption.Bool("north", "North marker", true),
        HudOption.Bool("windWord", "Wind word", true, "Headwind, crosswind or tailwind under the compass"),
        HudOption.Bool("carried", "Rubber carried over", true, "Adds “carried over” to the rubber row when it comes from the session before"),
        HudOption.Bool("trendArrow", "Track temperature trend", false, "An arrow beside the track temperature: up while it heats up, down while it cools, flat when steady. Shows after 5 minutes on track."),
        HudOption.Choice(IconsKey, "Icons", IconsFilled, new HudChoice(IconsFilled, "Filled"), new HudChoice(IconsLine, "Line")),
    };

    private readonly (string Label, string Value)[] _cells = new (string, string)[3];
    private readonly WindDial _dial = new();
    private static readonly string[] StripParts = { "values", "wind" }, StripColumnParts = { "sky", "body" }, StripValueParts = { "air", "track", "humidity" };

    private double? _air, _track, _humidity, _windSpeed;
    private const double DriftPeriod = 9;

    private void Drift(HudPainter p, HudView v)
    {
        var f = v.Frame;
        _air = f.AirTemp;
        _track = f.TrackTemp;
        _humidity = f.Humidity;
        _windSpeed = f.WindSpeed;
        if (!p.IsPreview || !f.Simulated || p.ReducedMotion) return;
        double phase = 2 * Math.PI * (v.Now % DriftPeriod) / DriftPeriod;
        _air += 1.6 * Math.Sin(phase);
        _track += 2.6 * Math.Sin(phase + 0.8);
        _humidity = _humidity is { } h ? Math.Clamp(h + 0.04 * Math.Sin(phase + 2.1), 0, 1) : null;
        _windSpeed = _windSpeed is { } w ? Math.Max(0, w + 2 * Math.Sin(phase + 1.4)) : null;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Weather")) return;
        var f = v.Frame;
        float d = p.Density;
        string temp = v.Options.Choice("temp");
        bool fahrenheit = temp == "f" || temp == "units" && v.TempUnits == HudUnits.Imperial;
        string Temp(double? c) => temp == "both" && c is { } x && double.IsFinite(x)
            ? $"{x:0}° / {x * 9 / 5 + 32:0}°"
            : RaceFormat.Temp(c, fahrenheit ? HudUnits.Imperial : HudUnits.Metric);
        Drift(p, v);
        switch (v.Options.Choice("look"))
        {
            case ChipsLook: DrawChips(p, v, Temp); return;
            case StripLook: break;
            default: DrawPanel(p, v, Temp); return;
        }
        var bounds = p.Bounds;
        _cells[0] = ("Air", Temp(_air));
        _cells[1] = ("Track", Temp(_track));
        _cells[2] = ("Humidity", _humidity is { } h ? PooledText.Number("", h * 100, "0", CultureInfo.CurrentCulture, "%") : RaceFormat.Missing);
        var font = p.Big;
        float cellPad = 12 * d;
        _trendRoom = TrendRoom(p, v);
        bool wind = v.Options.Bool("wind");
        float valuesW = 0;
        for (int i = 0; i < 3; i++) valuesW += CellWidth(p, i, font, cellPad);
        float rowH = Math.Min(bounds.Height, 64 * d);
        float windW = wind ? WindWidth(p, rowH - 12 * d) : 0;
        bool skyOn = v.Options.Bool("sky");
        float skyW = skyOn ? SkyWidth(p, v, true) : 0;
        float bandH = Math.Max(p.PillHeight + 8 * d, 40 * d);
        var body = bounds;
        bool row = skyOn && bounds.Width >= skyW + valuesW + windW + 20 * d;
        bool band = skyOn && !row && bounds.Height >= bandH + 48 * d;
        float stripH = MathF.Ceiling((band ? bandH : 0) + 64 * d);
        bounds = new RectangleF(bounds.X, bounds.Y, bounds.Width, Math.Min(bounds.Height, stripH));
        p.Panel(bounds);
        p.Need(bounds.Width, bounds.Height);
        {
            Span<RectangleF> parts = stackalloc RectangleF[2];
            Span<float> sizes = stackalloc float[2];
            sizes[0] = row ? skyW : band ? bandH : -1;
            p.Arrange(v, "weather.strip.column", bounds, row, p.PieceGap, StripColumnParts, sizes, parts);
            body = parts[1];
            if (row || band)
            {
                var hr = parts[0];
                Sky(p, v, hr, row);
                if (row) p.Divider(hr.X <= body.X ? hr.Right : hr.X, bounds.Y + 10 * d, bounds.Bottom - 10 * d);
                else p.Seam(bounds, hr.Y <= body.Y ? hr.Bottom : hr.Y);
            }
        }
        var area = body.Inflated(-4 * d, -6 * d);
        float need = 0;
        int shown = 0;
        var order = v.Options.Arranged("weather.strip.values", StripValueParts);
        for (int n = 0; n < order.Count; n++)
        {
            float cell = CellWidth(p, order[n], font, cellPad);
            if (need + cell > area.Width) break;
            need += cell;
            shown = n + 1;
        }
        Span<float> cellSizes = stackalloc float[3];
        for (int n = 0; n < order.Count; n++) cellSizes[order[n]] = n < shown ? CellWidth(p, order[n], font, cellPad) : -1;
        if (wind && area.Width - need >= windW)
        {
            Span<RectangleF> boxes = stackalloc RectangleF[2];
            Span<float> sizes = stackalloc float[2];
            sizes[1] = Math.Max(windW, Math.Min(area.Width * 0.42f, area.Width - need));
            p.Arrange(v, "weather.strip", area, true, 0, StripParts, sizes, boxes);
            Wind(p, v, boxes[1]);
            area = boxes[0];
        }
        if (shown == 0) return;
        float spare = Math.Max(0, area.Width - need) / shown;
        for (int i = 0; i < 3; i++) if (cellSizes[i] > 0) cellSizes[i] += spare;
        Span<RectangleF> cellBoxes = stackalloc RectangleF[3];
        p.Arrange(v, "weather.strip.values", area, true, 0, StripValueParts, cellSizes, cellBoxes);
        float vh = p.LineHeight(font), lh = p.LineHeight(p.Label);
        float top = area.Y + (area.Height - vh - lh) / 2;
        for (int i = 0; i < cellBoxes.Length; i++)
        {
            var box = cellBoxes[i];
            if (cellSizes[i] < 0 || box.Width <= 0) continue;
            float x = box.X;
            if (x > area.X + 0.5f) p.Divider(x, top - 2 * d, top + lh + vh + 2 * d);
            var cell = new RectangleF(x + cellPad, top, box.Width - cellPad * 1.5f, lh + vh);
            p.Number(_cells[i].Value, font, p.P.Heading, new RectangleF(cell.X, cell.Y, cell.Width, vh), HAlign.Left, VAlign.Center);
            if (i == 1 && TrendRoom(p, v) > 0) TrendArrow(p, cell.X + Math.Min(p.Measure(_cells[i].Value, font) + 5 * d, cell.Width - 10 * d), cell.Y + vh / 2, 10 * d, v.Race.Weather.TrackPerWindow);
            p.Text(p.LabelText(_cells[i].Label), p.Label, p.LabelColor, new RectangleF(cell.X, cell.Y + vh, cell.Width, lh), HAlign.Left, VAlign.Top, false);
        }
    }

    private float CellWidth(HudPainter p, int i, Font font, float pad) =>
        Math.Max(p.Measure(_cells[i].Value, font) + (i == 1 ? _trendRoom : 0), p.Measure(p.LabelText(_cells[i].Label), p.Label)) + pad * 2;

    private float _trendRoom;

    private static float DialSize(HudPainter p, float height) => Math.Clamp(height, 30 * p.Density, 56 * p.Density);

    private static float WindWidth(HudPainter p, float height)
    {
        float d = p.Density;
        float text = Math.Max(p.Measure("88 " + Units.Kmh, p.Big), p.Measure(p.LabelText(WindDial.Crosswind), p.Label)) + 4;
        return 10 * d + DialSize(p, height) + 10 * d + text + 8 * d;
    }

    private static float SkyWidth(HudPainter p, HudView v, bool stacked)
    {
        float d = p.Density;
        string sky = v.Frame.Session.Skies;
        float text = Math.Max(p.Measure(sky.Length > 0 ? SentenceCase(sky) : RaceFormat.Missing, p.Bold), p.Measure(StateCaps(p, v), p.Label));
        return 12 * d + 34 * d + 10 * d + Math.Min(text, 150 * d) + 14 * d;
    }

    private static string StateCaps(HudPainter p, HudView v)
    {
        var f = v.Frame;
        string wet = f.TrackWetness is >= 1 ? RaceFormat.Wetness(f.TrackWetness) : "";
        string level = v.Options.Bool("wetLevel") && f.TrackWetness is >= 1 ? PooledText.Concat(" ", RaceFormat.WetLevel(f.TrackWetness)) : "";
        string rain = f.Precipitation is > 0.005 and var r ? PooledText.Number("rain ", r * 100, "0", CultureInfo.InvariantCulture, "%") : "no rain";
        string state = wet.Length > 0 ? PooledText.Concat(wet, level, PooledText.Concat(" · ", rain)) : rain;
        if (f.DeclaredWet == true) state = PooledText.Concat("Declared wet · ", state);
        return p.LabelText(state);
    }

    internal static string SkySentence(TelemetryFrame f)
    {
        bool raining = f.Precipitation is > 0.005;
        double rainPct = (f.Precipitation ?? 0) * 100;
        string text = f.TrackWetness is >= 1
            ? PooledText.Concat(RaceFormat.Wetness(f.TrackWetness), " track, ", raining ? PooledText.Number("rain ", rainPct, "0", CultureInfo.InvariantCulture, "%") : "no rain")
            : raining ? PooledText.Number("Rain ", rainPct, "0", CultureInfo.InvariantCulture, "%") : "No rain";
        return f.DeclaredWet == true ? PooledText.Concat("Declared wet · ", text) : text;
    }

    private static bool IsWet(TelemetryFrame f) => f.Precipitation is > 0.005 || f.TrackWetness is > 1 || f.DeclaredWet == true;

    private static void Sky(HudPainter p, HudView v, RectangleF r, bool stacked)
    {
        var f = v.Frame;
        float d = p.Density;
        var inner = r.Inflated(-12 * d, 0);
        float s = Math.Min(stacked ? 34 * d : inner.Height * 0.72f, inner.Height - 4 * d);
        var icon = new RectangleF(inner.X, inner.Y + (inner.Height - s) / 2, s * 1.15f, s);
        string sky = f.Session.Skies;
        Icon(p, icon, sky, f.Precipitation is > 0, v.Now, LineIcons(v));
        bool wet = IsWet(f);
        string skyText = sky.Length > 0 ? SentenceCase(sky) : RaceFormat.Missing;
        float x = icon.Right + 10 * d, w = Math.Max(0, inner.Right - x);
        string state = StateCaps(p, v);
        if (stacked)
        {
            float bh = p.LineHeight(p.Bold), lh = p.LineHeight(p.Label), top = inner.Y + (inner.Height - bh - lh) / 2;
            p.Text(skyText, p.Bold, p.P.Heading, new RectangleF(x, top, w, bh), HAlign.Left, VAlign.Center);
            p.Text(state, p.Label, wet ? p.P.WarnText : p.LabelColor, new RectangleF(x, top + bh, w, lh), HAlign.Left, VAlign.Center);
            return;
        }
        float stateW = Math.Min(p.Measure(state, p.Label) + 4, inner.Right - x - p.Measure(skyText, p.Bold) - 12 * d);
        if (stateW < 40 * d) stateW = 0;
        else p.Text(state, p.Label, wet ? p.P.WarnText : p.LabelColor, new RectangleF(inner.Right - stateW, inner.Y, stateW, inner.Height), HAlign.Right, VAlign.Center);
        p.Text(skyText, p.Bold, p.P.Heading, new RectangleF(x, inner.Y, Math.Max(0, inner.Right - stateW - x), inner.Height), HAlign.Left, VAlign.Center);
    }

    private static (string From, string To) _skyCase = ("", "");

    private static string SentenceCase(string sky)
    {
        var known = _skyCase;
        if (ReferenceEquals(known.From, sky) || known.From == sky) return known.To;
        string shown = sky[..1] + sky[1..].ToLowerInvariant();
        _skyCase = (sky, shown);
        return shown;
    }

    private static void Icon(HudPainter p, RectangleF r, string sky, bool raining, double now, bool line = false)
    {
        if (line)
        {
            LineIcon(p, r, sky, raining, now);
            return;
        }
        float s = r.Height;
        bool clear = sky.Contains("clear", StringComparison.OrdinalIgnoreCase);
        bool sun = clear || sky.Contains("partly", StringComparison.OrdinalIgnoreCase);
        if (sun)
        {
            float sd = clear ? s * 0.8f : s * 0.6f, sx = clear ? r.X + s * 0.15f : r.X + s * 0.55f, sy = clear ? r.Y + s * 0.1f : r.Y;
            if (p.P.Dark) p.G.FillEllipse(p.Brush(HudPalette.Alpha(p.P.WarnText, 50)), sx - sd * 0.18f, sy - sd * 0.18f, sd * 1.36f, sd * 1.36f);
            p.G.FillEllipse(p.Brush(p.P.WarnText), sx, sy, sd, sd);
        }
        if (clear) return;
        float drift = p.ReducedMotion ? 0 : (float)Math.Sin(now * 0.6) * s * 0.05f;
        var c = raining ? p.P.Muted : p.P.Heading;
        float ox = r.X + drift;
        p.G.FillEllipse(p.Brush(c), ox, r.Y + s * 0.42f, s * 0.55f, s * 0.55f);
        p.G.FillEllipse(p.Brush(c), ox + s * 0.25f, r.Y + s * 0.22f, s * 0.62f, s * 0.62f);
        p.G.FillEllipse(p.Brush(c), ox + s * 0.62f, r.Y + s * 0.45f, s * 0.52f, s * 0.52f);
        p.G.FillRectangle(p.Brush(c), ox + s * 0.27f, r.Y + s * 0.6f, s * 0.62f, s * 0.37f);
        if (!raining) return;
        var pen = p.Pen(p.P.ClutchInput, Math.Max(1.2f, s * 0.08f));
        for (int k = 0; k < 3; k++)
        {
            float x = r.X + s * (0.3f + k * 0.25f);
            p.G.DrawLine(pen, x, r.Bottom + s * 0.02f, x - s * 0.08f, r.Bottom + s * 0.2f);
        }
    }

    private void Wind(HudPainter p, HudView v, RectangleF r)
    {
        var f = v.Frame;
        float d = p.Density;
        p.Divider(r.X, r.Y + 4 * d, r.Bottom - 4 * d);
        float size = DialSize(p, r.Height);
        var ring = new RectangleF(r.X + 10 * d, r.Y + (r.Height - size) / 2, size, size);
        double? toward = f.WindDir is { } from ? from + Math.PI : null;
        double heading = v.Options.Bool("turn") && f.YawNorth is { } yaw ? yaw : 0;
        var relation = toward is { } t ? WindArrow.Relation(f.WindSpeed, t, heading) : WindRelation.Calm;
        var color = WindArrow.ColorOf(p, relation, "headtail");
        double? bearing = toward is { } tw ? tw - heading : null;
        _dial.Draw(p, ring, bearing, color, false, heading);
        var text = new RectangleF(ring.Right + 10 * d, r.Y, Math.Max(0, r.Right - ring.Right - 14 * d), r.Height);
        string speed = f.WindSpeed is { } ws ? PooledText.Number("", RaceFormat.SpeedValue(ws, v.PlainSpeedUnits), "0", CultureInfo.InvariantCulture, PooledText.Concat(" ", RaceFormat.SpeedUnit(v.PlainSpeedUnits))) : RaceFormat.Missing;
        bool showWord = v.Options.Bool("windWord");
        float bh = p.LineHeight(p.Big), lh = showWord ? p.LineHeight(p.Label) : 0, top = text.Y + (text.Height - bh - lh) / 2;
        p.Number(speed, p.Big, p.P.Heading, new RectangleF(text.X, top, text.Width, bh), HAlign.Left, VAlign.Center);
        if (!showWord) return;
        string word = p.LabelText(WindDial.Fit(p, p.Label, text.Width, f.WindSpeed is null ? null : relation, bearing));
        p.Text(word, p.Label, color, new RectangleF(text.X, top + bh, text.Width, lh), HAlign.Left, VAlign.Top, false);
    }
}

internal enum WindRelation { Calm, Head, Cross, Tail }

internal static class WindArrow
{
    public const double CalmBelow = 0.5;

    public static WindRelation Relation(double? speed, double towardRad, double headingRad)
    {
        if (speed is not > CalmBelow) return WindRelation.Calm;
        double a = Math.IEEERemainder(towardRad - headingRad, Math.PI * 2);
        double deg = Math.Abs(a) * 180 / Math.PI;
        return deg <= 60 ? WindRelation.Tail : deg >= 120 ? WindRelation.Head : WindRelation.Cross;
    }

    public static Color ColorOf(HudPainter p, WindRelation r, string colors) => colors == "accent"
        ? (r == WindRelation.Calm ? p.P.Muted : p.P.AccentText)
        : r switch { WindRelation.Head => p.P.DangerText, WindRelation.Cross => p.P.WarnText, WindRelation.Tail => p.P.GoodText, _ => p.P.Muted };
}

internal sealed class WindDial
{
    public const string Headwind = "Headwind", Tailwind = "Tailwind", Crosswind = "Crosswind", FromRight = "Crosswind from the right", FromLeft = "Crosswind from the left", Calm = "Calm";
    private const string NorthLetter = "N";
    private static readonly (float X, float Y)[] ManyDots = Circle(36), FewDots = Circle(24);

    private static (float X, float Y)[] Circle(int count) => Enumerable.Range(0, count)
        .Select(i => ((float)Math.Sin(i * Math.PI * 2 / count), (float)-Math.Cos(i * Math.PI * 2 / count))).ToArray();

    public static string Word(WindRelation? r, double? bearing) => r switch
    {
        null => RaceFormat.Missing,
        WindRelation.Head => Headwind,
        WindRelation.Tail => Tailwind,
        WindRelation.Cross => bearing is { } b && Math.Sin(b) < 0 ? FromRight : FromLeft,
        _ => Calm,
    };

    public static string Fit(HudPainter p, Font font, float width, WindRelation? r, double? bearing)
    {
        string word = Word(r, bearing);
        return r == WindRelation.Cross && p.Measure(p.LabelText(word), font) > width ? Crosswind : word;
    }

    public void Draw(HudPainter p, RectangleF box, double? bearing, Color color, bool north, double headingRad)
    {
        float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
        float r = Math.Min(box.Width, box.Height) / 2 - 2;
        if (r < 6) return;
        float s = r / 54f;
        p.G.FillEllipse(p.Brush(HudPalette.Alpha(p.P.Heading, p.P.Dark ? 12 : 20)), cx - r, cy - r, r * 2, r * 2);
        var dots = r >= 30 ? ManyDots : FewDots;
        int quarter = dots.Length / 4;
        bool showNorth = north && r >= 26;
        float npx = cx + (float)Math.Sin(-headingRad) * r, npy = cy - (float)Math.Cos(-headingRad) * r;
        var nf = showNorth ? p.Font(Math.Clamp(r * 0.2f, 8.5f, 12f), true) : p.Tiny;
        float nw = showNorth ? p.LineHeight(nf) : 0, clear = nw * 0.62f;
        var big = p.Brush(HudPalette.Alpha(p.P.Heading, 180));
        var small = p.Brush(HudPalette.Alpha(p.P.Muted, 130));
        float bigR = Math.Max(1.5f, 2.2f * s), smallR = Math.Max(0.9f, 1.2f * s);
        for (int i = 0; i < dots.Length; i++)
        {
            float ex = cx + dots[i].X * r, ey = cy + dots[i].Y * r;
            if (showNorth && Math.Abs(ex - npx) < clear && Math.Abs(ey - npy) < clear) continue;
            float dr = i % quarter == 0 ? bigR : smallR;
            p.G.FillEllipse(i % quarter == 0 ? big : small, ex - dr, ey - dr, dr * 2, dr * 2);
        }
        if (showNorth) p.Text(NorthLetter, nf, p.P.Heading, new RectangleF(npx - nw / 2, npy - nw / 2, nw, nw), HAlign.Center, VAlign.Center, false);
        if (bearing is { } bb) p.Pointer(cx, cy, r - 6 * s, bb, color);
    }
}

internal static class HudBits
{
    public static void HeaderTag(HudPainter p, string text, Color color, bool pill = true)
    {
        if (!p.TitleRowShown || text.Length == 0) return;
        float d = p.Density, h = p.PillHeight, right = p.Bounds.Width - 8 * d;
        var font = pill ? p.Label : p.Small;
        string shown = pill ? p.LabelText(text) : text;
        float tw = p.Measure(shown, font) + 2, w = tw + (pill ? 14 * d : 0);
        if (w > p.Bounds.Width * 0.55f) return;
        if (!pill)
        {
            p.Text(shown, font, color, new RectangleF(right - w, 0, w, h), HAlign.Right, VAlign.Center, false);
            return;
        }
        float ph = Math.Min(h - 8 * d, 18 * d);
        var r = new RectangleF(right - w, (h - ph) / 2, w, ph);
        p.Fill(r, HudPalette.Alpha(color, p.P.Dark ? 44 : 34), p.Look.Corner > 0 ? ph / 2 : 0);
        p.Text(shown, font, color, r, HAlign.Center, VAlign.Center, false);
    }

    public static void Stat(HudPainter p, RectangleF r, string label, string value, Color color, Font font)
    {
        p.Tile(r);
        float d = p.Density;
        var inner = r.Inflated(-8 * d, -4 * d);
        float h = Math.Min(inner.Height, p.ValueStatHeight(font));
        p.ValueStat(new RectangleF(inner.X, inner.Y + (inner.Height - h) / 2, inner.Width, h), label, value, color, font, HAlign.Left);
    }

    public static float StatHeight(HudPainter p, Font font) => p.ValueStatHeight(font) + 8 * p.Density;

    public static void Marker(HudPainter p, float cx, float cy, float size, Color c)
    {
        var r = new RectangleF(cx - size / 2, cy - size / 2, size, size);
        p.Glow(r, c, p.Look.Corner > 0 ? 3 * p.Density : 0);
        p.Fill(r, c, p.Look.Corner > 0 ? 3 * p.Density : 0);
    }

    public static double? TimeLeftAt(TelemetryFrame f, double sessionTime) =>
        f.SessionTimeTotal is { } total && total > 0 && total < 86400 ? Math.Max(0, total - sessionTime) : null;
}

internal sealed class WindWidget : HudWidget
{
    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Bool("turn", "Turns with the car", true, "On: the arrow shows where the wind blows as you drive (pointing down = a headwind). Off: up = north."),
        HudOption.Choice("colors", "Colors", "headtail", new HudChoice("headtail", "By headwind / crosswind / tailwind", "Red at the nose, amber across, green behind"), new HudChoice("accent", "The accent color")),
        HudOption.Choice("speedUnit", "Speed in", "units", new HudChoice("units", "Overlay units"), new HudChoice("kmh", Units.Kmh), new HudChoice("mph", Units.Mph), new HudChoice("ms", Units.MetresPerSecond)),
        HudOption.Bool("unit", "Unit label", true),
        HudOption.Bool("word", "Wind word", true, "Headwind, crosswind or tailwind under the speed"),
        HudOption.Bool("north", "North marker", true),
        HudOption.Bool("title", "Title", false, "“Wind” over the dial"),
        HudOption.Bool("straight", "Next straight", false, "Headwind, tailwind or crosswind on the next straight, from the track map. Needs a lap or so on track to line the map up with the compass"),
    };

    private static readonly string[] Parts = { "dial", "speed", "word", "straight" };
    private readonly WindDial _dial = new();
    private readonly StraightWind _straight = new();
    private const float SpeedPx = 26f;

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v)) return;
        var f = v.Frame;
        var o = v.Options;
        float d = p.Density;
        bool title = o.Bool("title");
        if (!title) p.Panel();
        var area = title ? p.Header("Wind") : p.Bounds.Inflated(-6 * d, -6 * d);
        bool turn = o.Bool("turn");
        double heading = turn ? f.YawNorth ?? 0 : 0;
        double? toward = f.WindDir is { } from ? from + Math.PI : null;
        if (turn && f.YawNorth is null) toward = null;
        var relation = toward is { } t ? WindArrow.Relation(f.WindSpeed, t, heading) : WindRelation.Calm;
        var color = WindArrow.ColorOf(p, relation, o.Choice("colors"));
        double? bearing = toward is { } tw ? tw - heading : null;
        string unitChoice = o.Choice("speedUnit");
        double? shown = f.WindSpeed is not { } s ? null : unitChoice switch
        {
            "kmh" => s * 3.6, "mph" => s * 2.23694, "ms" => s,
            _ => RaceFormat.SpeedValue(s, v.PlainSpeedUnits),
        };
        string unit = unitChoice switch { "kmh" => Units.Kmh, "mph" => Units.Mph, "ms" => Units.MetresPerSecond, _ => RaceFormat.SpeedUnit(v.PlainSpeedUnits) };
        string number = shown is { } x ? PooledText.Number("", x, "0", CultureInfo.InvariantCulture) : RaceFormat.Missing;
        var wordFont = p.SmallBold;
        float speedH = p.DisplaySize("0", SpeedPx).Height + 6 * d, wordH = p.LineHeight(wordFont) + 2 * d;
        bool word = o.Bool("word") && area.Height - speedH - wordH >= 44 * d;
        bool straight = o.Bool("straight") && area.Height - speedH - wordH * (word ? 2 : 1) >= 40 * d;
        bool speed = area.Height - speedH >= 30 * d;
        Span<RectangleF> boxes = stackalloc RectangleF[4];
        Span<float> sizes = stackalloc float[4];
        sizes[0] = 0;
        sizes[1] = speed ? speedH : -1;
        sizes[2] = word ? wordH : -1;
        sizes[3] = straight ? wordH : -1;
        p.Arrange(v, "wind", area, false, 0, Parts, sizes, boxes);
        var dialBox = boxes[0];
        float side = Math.Min(dialBox.Width, dialBox.Height);
        var square = new RectangleF(dialBox.X + (dialBox.Width - side) / 2, dialBox.Y + (dialBox.Height - side) / 2, side, side);
        _dial.Draw(p, square, bearing, color, o.Bool("north") && (!turn || f.YawNorth is not null), heading);
        if (straight)
        {
            var r = boxes[3];
            var ahead = _straight.Ahead(p, f, out bool learning);
            var straightColor = ahead is { } a ? WindArrow.ColorOf(p, a.Relation, o.Choice("colors")) : p.P.Muted;
            string text = StraightWind.Text(ahead?.Relation, learning);
            if (p.Measure(text, wordFont) > r.Width) text = StraightWind.Short(ahead?.Relation, learning);
            p.Text(text, wordFont, straightColor, r, HAlign.Center, VAlign.Center, false);
        }
        if (speed)
        {
            var r = boxes[1];
            float px = SpeedPx;
            while (px > 14 && p.DisplaySize(number, px).Width > r.Width * 0.7f) px -= 2;
            var size = p.DisplaySize(number, px);
            bool showUnit = o.Bool("unit");
            float uw = showUnit ? p.Measure(unit, p.SmallBold) + 4 * d : 0;
            float x0 = r.X + (r.Width - size.Width - uw) / 2;
            var numberBox = new RectangleF(x0, r.Y + (r.Height - size.Height) / 2, size.Width + 1, size.Height);
            p.Display(number, px, p.P.Heading, numberBox, HAlign.Left, VAlign.Top);
            if (showUnit) p.Text(unit, p.SmallBold, p.P.Muted, new RectangleF(numberBox.Right + 3 * d, numberBox.Bottom - p.LineHeight(p.SmallBold) + 2 * d, uw, p.LineHeight(p.SmallBold)), HAlign.Left, VAlign.Top, false);
        }
        if (word)
        {
            var r = boxes[2];
            string text = WindDial.Fit(p, wordFont, r.Width * 1.4f, f.WindSpeed is null || toward is null ? null : relation, bearing);
            if (p.Measure(text, wordFont) > r.Width && relation == WindRelation.Cross) text = WindDial.Crosswind;
            p.Text(text, wordFont, color, r, HAlign.Center, VAlign.Center, false);
        }
    }
}

internal enum EventKind { Session, Pit, Flag, Incident, Gained, Lost, Best }

internal sealed class EventsWidget : HudWidget
{
    public const string ListLook = "list", RulerLook = "ruler", TickerLook = "ticker";

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", ListLook,
            new HudChoice(ListLook, "List", "Newest first, one event a row with its time"),
            new HudChoice(RulerLook, "Lap ruler", "Events as marks along a line marked in laps, the newest named under it"),
            new HudChoice(TickerLook, "Ticker", "The events scrolling across one line, newest first")),
        TitleRow,
        HudOption.Set("kinds", "Events shown", "session,flag,pit,incident,gained,lost,best", null,
            new HudChoice("session", "Session changes"), new HudChoice("flag", "Flags"), new HudChoice("pit", "Pit stops"), new HudChoice("incident", "Incidents and off tracks"),
            new HudChoice("gained", "Places gained"), new HudChoice("lost", "Places lost"), new HudChoice("best", "Best laps")),
        HudOption.Int("count", "Events listed", 8, 3, 30),
        HudOption.Bool("timeLeft", "Times as time left", true, "Off: the time since the session started. Timed sessions only."),
        HudOption.Bool("newest", "Highlight the newest", true),
        HudOption.Bool("fade", "Fade older events", true, "Events more than 5 minutes old turn dimmer"),
    };

    public const double FreshFor = 30, CurrentFor = 300, TickerSpeed = 45;
    public const int RulerLaps = 6;
    private static readonly string[] KindIds = { "session", "pit", "flag", "incident", "gained", "lost", "best" };

    public static bool Moves(HudOptions o) => o.Choice("style") == TickerLook;

    private int _mask;

    private bool Shows(EventKind kind) => (_mask & (1 << (int)kind)) != 0;

    private void ReadMask(HudOptions o)
    {
        var on = o.Columns("kinds");
        _mask = 0;
        for (int i = 0; i < on.Count; i++)
        {
            int k = Array.IndexOf(KindIds, on[i]);
            if (k >= 0) _mask |= 1 << k;
        }
    }

    internal static double LapAt(double t, double now, double nowLaps, double? currentLap, IReadOnlyList<LapRecord> laps, double fallback)
    {
        fallback = fallback > 1 ? fallback : 90;
        double lapStart = Math.Floor(nowLaps);
        double start = now - (currentLap is > 0 and var c ? c : (nowLaps - lapStart) * fallback);
        if (t >= start) return now - start > 0.001 ? lapStart + Math.Min(1, (t - start) / (now - start)) * (nowLaps - lapStart) : nowLaps;
        for (int i = laps.Count - 1; i >= 0 && lapStart > 0; i--)
        {
            double len = laps[i].Time;
            if (len <= 0) break;
            start -= len;
            lapStart -= 1;
            if (t >= start) return lapStart + (t - start) / len;
        }
        return Math.Max(0, lapStart - (start - t) / fallback);
    }
    private static readonly string[] ShortTimes = { "00:00" }, LongTimes = { "0:00:00" };
    private static readonly string[] Parts = { "newest", "older" };
    private readonly PointF[] _glyph = new PointF[3];
    private readonly Dictionary<string, int> _split = new(StringComparer.Ordinal);

    public static EventKind KindOf(in RaceEvent e)
    {
        string t = e.Text;
        if (t.StartsWith("Gained ", StringComparison.Ordinal)) return EventKind.Gained;
        if (t.StartsWith("Lost ", StringComparison.Ordinal)) return EventKind.Lost;
        if (t.StartsWith("Best lap", StringComparison.Ordinal)) return EventKind.Best;
        if (t.StartsWith("Pit ", StringComparison.Ordinal)) return EventKind.Pit;
        if (t.StartsWith('+') || t.StartsWith("Off track", StringComparison.Ordinal)) return EventKind.Incident;
        if (t.Contains(" · ", StringComparison.Ordinal)) return EventKind.Session;
        return EventKind.Flag;
    }

    private static Color GlyphColor(HudPainter p, EventKind kind, in RaceEvent e) => kind switch
    {
        EventKind.Gained => p.P.Good,
        EventKind.Lost => p.P.Danger,
        EventKind.Best => p.P.Fastest,
        EventKind.Incident => e.Level == AlertLevel.Critical ? p.P.Danger : p.P.Warn,
        EventKind.Pit => p.P.Slate,
        EventKind.Session => p.P.Good,
        EventKind.Flag => e.Level switch
        {
            AlertLevel.Critical => p.P.Danger,
            AlertLevel.Warning => p.P.Warn,
            AlertLevel.Good => p.P.Good,
            _ => e.Text.StartsWith("Blue", StringComparison.Ordinal) ? HudPalette.FlagBlue : p.P.Heading,
        },
        _ => p.P.Accent,
    };

    private void Glyph(HudPainter p, EventKind kind, float cx, float cy, float s, Color c)
    {
        if (kind is EventKind.Gained or EventKind.Lost)
        {
            float dir = kind == EventKind.Gained ? -1 : 1;
            _glyph[0] = new PointF(cx - s * 0.6f, cy - dir * s * 0.5f);
            _glyph[1] = new PointF(cx + s * 0.6f, cy - dir * s * 0.5f);
            _glyph[2] = new PointF(cx, cy + dir * s * 0.5f);
            p.G.FillPolygon(p.Brush(c), _glyph);
            return;
        }
        HudBits.Marker(p, cx, cy, s, c);
    }

    private const int SampleHidden = 3;
    private const double SampleStep = 3;
    private readonly List<RaceEvent> _sample = new();

    private IReadOnlyList<RaceEvent> Events(HudPainter p, HudView v)
    {
        var all = v.Race.Events;
        if (!p.IsPreview || p.ReducedMotion || all.Count < 2) return all;
        int pool = Math.Min(SampleHidden, all.Count - 1);
        double now = v.Now;
        long step = (long)Math.Floor(now / SampleStep);
        int shown = (int)(step % (pool + 1));
        double cycleStart = (step - shown) * SampleStep;
        double session = v.Frame.SessionTime ?? now;
        int keep = all.Count - pool;
        _sample.Clear();
        for (int i = 0; i < keep; i++) _sample.Add(all[i]);
        for (int j = 0; j < shown; j++)
        {
            var e = all[keep + j];
            double age = now - (cycleStart + (j + 1) * SampleStep);
            _sample.Add(e with { SessionTime = session - age });
        }
        return _sample;
    }

    private int BoldEnd(string text)
    {
        if (_split.TryGetValue(text, out int known)) return known;
        int end = text.IndexOf(" · ", StringComparison.Ordinal);
        int paren = text.IndexOf(" (", StringComparison.Ordinal);
        if (end < 0 || paren >= 0 && paren < end) end = paren;
        if (end < 0)
            for (int i = 1; i < text.Length - 1; i++)
                if (text[i] == ' ' && char.IsDigit(text[i + 1])) { end = i; break; }
        if (end < 0) end = text.Length;
        if (_split.Count >= 256) _split.Clear();
        _split[text] = end;
        return end;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        string style = v.Options.Choice("style");
        if (DrawWaiting(p, v, style == TickerLook ? null : "Race events")) return;
        ReadMask(v.Options);
        if (style == TickerLook) { DrawTicker(p, v); return; }
        if (style == RulerLook) { DrawRuler(p, v); return; }
        if (p.Bounds.Height < p.PillHeight + p.LineHeight(p.Small) + 11 * p.Density) { DrawTicker(p, v); return; }
        var events = Events(p, v);
        var f = v.Frame;
        bool left = v.Options.Bool("timeLeft") && HudBits.TimeLeftAt(f, 0) is not null;
        var area = p.Header("Race events", left ? "time left · newest first" : "newest first", p.P.Muted);
        float d = p.Density;
        float rowH = p.LineHeight(p.Small) + 11 * d;
        int count = v.Options.Int("count");
        p.NeedBelow(area, rowH * count);
        int matching = 0;
        for (int i = events.Count - 1; i >= 0 && matching < 2; i--) if (Shows(KindOf(events[i]))) matching++;
        if (matching == 0) { p.Text("Nothing yet", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center); return; }
        Span<RectangleF> boxes = stackalloc RectangleF[2];
        p.Arrange(v, "events", area, false, 0, Parts, stackalloc float[] { rowH, matching > 1 ? 0 : -1 }, boxes);
        bool hours = false;
        for (int i = events.Count - 1, n = 0; i >= 0 && n < count; i--)
        {
            if (!Shows(KindOf(events[i]))) continue;
            n++;
            if ((left ? HudBits.TimeLeftAt(f, events[i].SessionTime) : events[i].SessionTime) >= 3600) { hours = true; break; }
        }
        float timeW = p.Widest(hours ? LongTimes : ShortTimes, p.Small);
        double now = f.SessionTime ?? double.NaN;
        float glyphX = area.X + timeW + 12 * d, textX = glyphX + 12 * d, s = 9 * d;
        float y = 0;
        bool newest = v.Options.Bool("newest"), fade = v.Options.Bool("fade");
        for (int i = events.Count - 1, n = 0; i >= 0 && n < count; i--)
        {
            if (!Shows(KindOf(events[i]))) continue;
            var box = n == 0 ? boxes[0] : boxes[1];
            if (n <= 1) y = box.Y;
            if (y + rowH > box.Bottom + 1) break;
            var row = new RectangleF(area.X - 8 * d, y, area.Width + 16 * d, rowH);
            if (n == 0 && newest) p.Gradient(row, HudPalette.Alpha(p.P.Heading, p.P.Dark ? 20 : 26), HudPalette.Alpha(p.P.Heading, 0));
            else if (n > 0) p.Line(row.X, MathF.Round(y) + 0.5f, row.Right, MathF.Round(y) + 0.5f, p.P.Line, 1);
            var e = events[i];
            var kind = KindOf(e);
            double age = now - e.SessionTime;
            bool old = fade && !(age is >= 0 and < CurrentFor) && n > 0;
            bool critical = e.Level == AlertLevel.Critical;
            var glyph = GlyphColor(p, kind, e);
            if (old && !critical) glyph = HudPalette.Alpha(glyph, 150);
            float cy = y + rowH / 2;
            string clock = RaceFormat.Clock(left ? HudBits.TimeLeftAt(f, e.SessionTime) : e.SessionTime);
            p.Text(clock, p.Small, old ? p.P.Faint : p.P.Muted, new RectangleF(area.X, y, timeW + 2, rowH), HAlign.Right, VAlign.Center, false);
            Glyph(p, kind, glyphX, cy, s, glyph);
            int cut = BoldEnd(e.Text);
            string head = cut >= e.Text.Length ? e.Text : PooledText.Of(e.Text.AsSpan(0, cut));
            var headColor = critical ? p.P.DangerText : kind == EventKind.Best && !old ? p.P.Fastest : old ? p.P.Muted : p.P.Heading;
            float room = Math.Max(0, area.Right - textX);
            float hw = Math.Min(room, p.Measure(head, p.SmallBold) + 1);
            p.Text(head, p.SmallBold, headColor, new RectangleF(textX, y, hw, rowH), HAlign.Left, VAlign.Center);
            if (cut < e.Text.Length && room - hw > 12 * d)
                p.Text(PooledText.Of(e.Text.AsSpan(cut)), p.Small, old ? p.P.Faint : p.P.Text, new RectangleF(textX + hw, y, room - hw, rowH), HAlign.Left, VAlign.Center);
            y += rowH;
            n++;
        }
    }

    private float EventText(HudPainter p, in RaceEvent e, EventKind kind, float x, RectangleF row, bool measureOnly)
    {
        int cut = BoldEnd(e.Text);
        string head = cut >= e.Text.Length ? e.Text : PooledText.Of(e.Text.AsSpan(0, cut));
        string tail = cut < e.Text.Length ? PooledText.Of(e.Text.AsSpan(cut)) : "";
        float hw = p.Measure(head, p.SmallBold) + 1, tw = tail.Length > 0 ? p.Measure(tail, p.Small) + 1 : 0;
        if (measureOnly) return hw + tw;
        var headColor = e.Level == AlertLevel.Critical ? p.P.DangerText : kind == EventKind.Best ? p.P.Fastest : p.P.Heading;
        p.Text(head, p.SmallBold, headColor, new RectangleF(x, row.Y, hw, row.Height), HAlign.Left, VAlign.Center, false);
        if (tw > 0) p.Text(tail, p.Small, p.P.Text, new RectangleF(x + hw, row.Y, tw, row.Height), HAlign.Left, VAlign.Center, false);
        return hw + tw;
    }

    private static readonly string[] TickerParts = { "label", "ticker" };
    private const string TickerLabel = "EVENTS";

    private void DrawTicker(HudPainter p, HudView v)
    {
        float d = p.Density, w = p.Bounds.Width, rowH = Math.Min(p.Bounds.Height, MathF.Ceiling(p.LineHeight(p.Small) + 16 * d));
        p.Need(w, rowH);
        var row = new RectangleF(0, 0, w, rowH);
        p.Panel(row);
        var events = Events(p, v);
        float labelW = p.Measure(TickerLabel, p.Label) + 2;
        Span<RectangleF> cells = stackalloc RectangleF[2];
        p.Arrange(v, "events.ticker", row.Inflated(-10 * d, 0), true, 10 * d, TickerParts, stackalloc float[] { labelW, 0 }, cells);
        p.Text(TickerLabel, p.Label, p.P.AccentText, cells[0], HAlign.Left, VAlign.Center, false);
        var lane = cells[1];
        float s = 9 * d, itemGap = 26 * d;
        int count = v.Options.Int("count");
        float total = 0;
        int shown = 0;
        for (int i = events.Count - 1; i >= 0 && shown < count; i--)
        {
            var kind = KindOf(events[i]);
            if (!Shows(kind)) continue;
            total += s + 6 * d + EventText(p, events[i], kind, 0, lane, true) + itemGap;
            shown++;
        }
        if (shown == 0) { p.Text("Nothing yet", p.Small, p.P.Faint, lane, HAlign.Left, VAlign.Center); return; }
        bool scroll = !p.ReducedMotion && total - itemGap > lane.Width;
        float offset = scroll ? (float)(v.Now * TickerSpeed * d % total) : 0;
        var clip = p.G.Save();
        p.G.SetClip(lane);
        for (int pass = 0; pass < (scroll ? 2 : 1); pass++)
        {
            float x = lane.X - offset + pass * total;
            int n = 0;
            for (int i = events.Count - 1; i >= 0 && n < count && x < lane.Right; i--)
            {
                var e = events[i];
                var kind = KindOf(e);
                if (!Shows(kind)) continue;
                n++;
                float wide = s + 6 * d + EventText(p, e, kind, 0, lane, true);
                if (x + wide > lane.X)
                {
                    Glyph(p, kind, x + s / 2, lane.Y + lane.Height / 2, s, GlyphColor(p, kind, e));
                    EventText(p, e, kind, x + s + 6 * d, lane, false);
                }
                x += wide + itemGap;
                if (x - itemGap / 2 > lane.X && x - itemGap / 2 < lane.Right) p.Dot(x - itemGap / 2, lane.Y + lane.Height / 2, 1.5f * d, p.P.Faint);
            }
        }
        p.G.Restore(clip);
    }

    private static readonly string[] RulerParts = { "ruler", "newest" };

    private void DrawRuler(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var events = Events(p, v);
        float d = p.Density;
        var area = p.Header("Race events", "by lap", p.P.Muted);
        float rowH = p.LineHeight(p.Small) + 10 * d, rulerH = 66 * d;
        p.NeedBelow(area, rulerH + rowH);
        double nowLaps = (f.LapCompleted ?? 0) + Math.Clamp(f.LapDistPct ?? 0, 0, 1);
        double now = f.SessionTime ?? v.Now;
        double avg = LapMath.Stats(v.Race.Laps.Laps, 5)?.Average ?? 90;
        int newest = -1;
        for (int i = events.Count - 1; i >= 0; i--) if (Shows(KindOf(events[i]))) { newest = i; break; }
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "events.ruler", area, false, 4 * d, RulerParts, stackalloc float[] { 0, newest >= 0 ? rowH : -1 }, parts);
        var r = parts[0];
        var tickFont = p.Font(10.5f, true);
        float labelH = p.LineHeight(tickFont);
        float x0 = r.X + 8 * d, x1 = r.Right - 8 * d;
        float axisY = MathF.Round(r.Bottom - labelH - 8 * d);
        double end = Math.Max(1, nowLaps), start = Math.Max(0, end - RulerLaps), length = Math.Max(1, end - start);
        if (end - start < RulerLaps) length = RulerLaps;
        float X(double laps) => x0 + (float)((laps - start) / length * (x1 - x0));
        p.Fill(new RectangleF(x0, axisY - 1 * d, x1 - x0, 2 * d), HudPalette.Alpha(p.P.Heading, 40));
        for (int lap = (int)Math.Ceiling(start); lap <= start + length + 1e-9; lap++)
        {
            float lx = X(lap);
            p.Fill(new RectangleF(lx - 0.5f * d, axisY - 4 * d, d, 8 * d), HudPalette.Alpha(p.P.Heading, 90));
            string label = PooledText.Number("L", lap + 1);
            float lw = p.Measure(label, tickFont) + 2;
            if (lap < start + length - 0.01) p.Text(label, tickFont, p.P.Faint, new RectangleF(Math.Clamp(lx + 3 * d, x0, x1 - lw), axisY + 5 * d, lw, labelH), HAlign.Left, VAlign.Top, false);
        }
        float nx = X(nowLaps);
        if (p.P.Dark && !p.ReducedGlow) p.Dot(nx, axisY, 6 * d, HudPalette.Alpha(p.P.Accent, 70));
        p.Dot(nx, axisY, 3.5f * d, p.P.AccentText);
        float s = 9 * d, laneStep = s + 5 * d;
        int lanes = Math.Max(1, (int)((axisY - r.Y - 6 * d) / laneStep));
        Span<float> laneRight = stackalloc float[Math.Min(lanes, 6)];
        laneRight.Fill(float.NegativeInfinity);
        int count = v.Options.Int("count"), n = 0;
        for (int i = events.Count - 1; i >= 0 && n < count; i--)
        {
            var e = events[i];
            var kind = KindOf(e);
            if (!Shows(kind)) continue;
            double at = LapAt(e.SessionTime, now, nowLaps, f.LapCurrent, v.Race.Laps.Laps, avg);
            if (at < start - 0.05) break;
            n++;
            float ex = X(at);
            int slot = 0;
            while (slot < laneRight.Length && laneRight[slot] > ex - s - 2 * d) slot++;
            if (slot >= laneRight.Length) continue;
            laneRight[slot] = ex;
            float cy = axisY - 10 * d - slot * laneStep;
            p.Line(ex, cy + s / 2, ex, axisY - 2 * d, HudPalette.Alpha(p.P.Heading, 50), 1);
            Glyph(p, kind, ex, cy, s, GlyphColor(p, kind, e));
            if (i == newest && !p.ReducedGlow && p.P.Dark) p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Heading, 120), d), ex - s, cy - s, s * 2, s * 2);
        }
        if (newest < 0)
        {
            p.Text("Nothing yet", p.Small, p.P.Faint, new RectangleF(r.X, r.Y, r.Width, axisY - r.Y - 8 * d), HAlign.Center, VAlign.Center);
            return;
        }
        var ne = events[newest];
        var nk = KindOf(ne);
        var line = new RectangleF(area.X, parts[1].Y, area.Width, rowH);
        string clock = RaceFormat.Clock(v.Options.Bool("timeLeft") && HudBits.TimeLeftAt(f, 0) is not null ? HudBits.TimeLeftAt(f, ne.SessionTime) : ne.SessionTime);
        float cw = p.Measure(clock, p.Small) + 2;
        p.Text(clock, p.Small, p.P.Muted, new RectangleF(line.X, line.Y, cw, rowH), HAlign.Left, VAlign.Center, false);
        Glyph(p, nk, line.X + cw + 8 * d + s / 2, line.Y + rowH / 2, s, GlyphColor(p, nk, ne));
        float tx = line.X + cw + 8 * d + s + 8 * d;
        var clip = p.G.Save();
        p.G.SetClip(RectangleF.FromLTRB(tx, line.Y, line.Right, line.Bottom));
        EventText(p, ne, nk, tx, line, false);
        p.G.Restore(clip);
    }
}

internal sealed class BlockWidget : HudWidget
{
    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        new HudOption("source", "Value", HudOptionKind.Choice, "fuelLaps") { Choices = HudChannels.ByTopic().Select(c => new HudChoice(c.Id, c.Label, HudChannels.KindText(c.Kind), HudChannels.TopicOf(c.Id))).ToArray() },
        HudOption.Int("decimals", "Decimals", -1, -1, 4, help: "−1 = the value's own."),
        HudOption.Choice("visual", "Show as", "number", new HudChoice("number", "Number"), new HudChoice("bar", "Number + bar"), new HudChoice("graph", "Number + graph"),
            new HudChoice("ring", "Ring", "A ring that fills from the low to the high end, the number beside it"),
            new HudChoice("battery", "Battery", "The number inside a battery whose cells fill from the low to the high end")),
        HudOption.Number("min", "Bar / graph from", 0, -100000, 100000, 1),
        HudOption.Number("max", "Bar / graph to", 100, -100000, 100000, 1),
        HudOption.Number("warn", "Warning at", 0, -100000, 100000, 0.1, help: "0 with critical 0 = no coloring."),
        HudOption.Number("crit", "Critical at", 0, -100000, 100000, 0.1),
        HudOption.Bool("above", "Warn when above (else below)", true),
        HudOption.Bool("stripe", "Warning stripe", true, "A colored line down the left edge past Warning or Critical"),
        HudOption.Bool("percent", "Bar percent", true),
        HudOption.Bool("marks", "Lowest and highest marks", false, "Faint marks at the lowest and highest value seen since the value was picked"),
        HudOption.Bool("spark", "Recent values under the number", false, "A small line of the last 20 seconds, scaled to itself"),
    };

    public static bool Scaled(string visual) => visual is "bar" or "graph" or "ring" or "battery";

    private double _lo = double.NaN, _hi = double.NaN;
    private string _seenFor = "";

    internal static (double Lo, double Hi) Seen(double lo, double hi, double value) =>
        double.IsNaN(lo) ? (value, value) : (Math.Min(lo, value), Math.Max(hi, value));

    private void Sample(HudView v, double? value, string key)
    {
        if (!ReferenceEquals(key, _seenFor) && key != _seenFor)
        {
            _seenFor = key;
            _lo = _hi = double.NaN;
            _count = _head = 0;
        }
        if (value is not { } x || !double.IsFinite(x)) return;
        (_lo, _hi) = Seen(_lo, _hi, x);
        if (v.Now - _lastSample < 0.25 && v.Now >= _lastSample) return;
        _lastSample = v.Now;
        _history[_head] = (float)x;
        _head = (_head + 1) % _history.Length;
        _count = Math.Min(_history.Length, _count + 1);
    }

    private readonly float[] _history = new float[90];
    private int _head, _count;
    private double _lastSample;
    private PointF[] _points = Array.Empty<PointF>(), _area = Array.Empty<PointF>();
    private static readonly string[] BlockParts = { "label", "value", "visual" };

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var channel = HudChannels.Find(o.Choice("source")) ?? HudChannels.All[0];
        if (p.Terminal && o.Choice("visual") is "number" or "bar" && !(o.Choice("visual") == "number" && o.Bool("spark"))) { DrawPlate(p, v, channel); return; }
        p.Panel();
        var b = p.Bounds;
        float d = p.Density;
        var area = new RectangleF(10 * d, 7 * d, b.Width - 20 * d, b.Height - 15 * d);
        string label = channel.Label;
        double? raw = v.Frame.Status == SimStatus.Connected ? channel.Read(v) : null;
        double? value = raw is { } r ? HudChannels.Convert(r, channel.Unit, HudChannels.UnitsFor(channel.Unit, v)) : null;
        string unit = HudChannels.UnitText(channel.Unit, HudChannels.UnitsFor(channel.Unit, v));
        int decimals = o.Int("decimals") is >= 0 and var dc ? dc : channel.Decimals;
        string text = value is not { } x ? RaceFormat.Missing
            : channel.Text is { } named ? named(x)
            : channel.Unit == ChannelUnit.LapTime ? (channel.Id is "timeLeft" or "stint" ? RaceFormat.Clock(x) : RaceFormat.LapTime(x))
            : x.ToString("F" + decimals, CultureInfo.InvariantCulture);
        double warn = o.Number("warn"), crit = o.Number("crit");
        bool above = o.Bool("above");
        bool Past(double t) => t != 0 && value is { } vv && (above ? vv >= t : vv <= t);
        bool critical = Past(crit), warning = !critical && Past(warn);
        var color = critical ? p.P.DangerText : warning ? p.P.WarnText : p.P.Heading;
        var tone = critical ? p.P.Danger : warning ? p.P.Warn : p.P.Accent;
        if ((critical || warning) && o.Bool("stripe")) p.Fill(new RectangleF(b.X + 1, b.Y + 6 * d, 3 * d, b.Height - 12 * d), tone);
        string visual = o.Choice("visual");
        float minV = (float)o.Number("min"), maxV = (float)o.Number("max");
        double frac = value is { } fv && maxV > minV ? (fv - minV) / (maxV - minV) : 0;
        Sample(v, value, channel.Id);
        bool marks = o.Bool("marks") && !double.IsNaN(_lo) && maxV > minV;
        float Frac(double x) => (float)Math.Clamp((x - minV) / (maxV - minV), 0, 1);
        if (visual == "ring") { DrawRing(p, v, area, channel.Label, text, unit, channel, color, tone, frac, marks ? Frac(_lo) : -1, marks ? Frac(_hi) : -1); return; }
        if (visual == "battery") { DrawBattery(p, v, area, channel.Label, text, unit, channel, color, tone, frac, marks ? Frac(_lo) : -1, marks ? Frac(_hi) : -1); return; }
        bool spark = visual == "number" && o.Bool("spark");
        float headH = p.LineHeight(p.Label) + 2 * d, bodyH = Math.Max(0, area.Height - headH);
        float lowerH = visual == "bar" ? 12 * d : visual == "graph" ? Math.Max(14 * d, bodyH * 0.42f) : spark ? Math.Max(10 * d, bodyH * 0.3f) : -1;
        Span<RectangleF> parts = stackalloc RectangleF[3];
        Span<float> heights = stackalloc float[3];
        heights[0] = headH;
        heights[1] = 0;
        heights[2] = lowerH;
        p.Arrange(v, "block", area, false, 0, BlockParts, heights, parts);
        var head = parts[0];
        var main = parts[1];
        var lower = parts[2];
        string sub = visual == "bar" && value is not null && o.Bool("percent") ? PooledText.Number("", Math.Clamp(frac, 0, 1) * 100, "0", CultureInfo.InvariantCulture, "%") : "";
        float subW = sub.Length > 0 ? p.Measure(sub, p.Small) + 2 : 0;
        float side = subW > 0 ? subW + 4 * d : 0;
        string labelText = p.LabelText(p.Shortened(label, p.Label, head.Width - side * 2 - 2 * d));
        p.Text(labelText, p.Label, p.LabelColor, new RectangleF(head.X + side, head.Y, head.Width - side * 2, head.Height), HAlign.Center, VAlign.Center);
        if (subW > 0) p.Text(sub, p.Small, p.P.Muted, new RectangleF(head.Right - subW, head.Y, subW, head.Height), HAlign.Right, VAlign.Center, false);
        string shownUnit = unit.Length > 0 && channel.Unit != ChannelUnit.LapTime && channel.Text is null ? unit : "";
        float unitW = shownUnit.Length > 0 ? p.Measure(shownUnit, p.SmallBold) + 4 : 0;
        var font = p.Fitting(text, main.Width - unitW, main.Height + 4, p.Font(30f, true), p.Font(26f, true), p.Big, p.Bold);
        p.Number(text, shownUnit, font, color, main, HAlign.Center, VAlign.Center);
        if (visual == "bar")
        {
            float bh = Math.Min(8 * d, lower.Height);
            var barBox = new RectangleF(lower.X, lower.Y + (lower.Height - bh) / 2, lower.Width, bh);
            p.Bar(barBox, frac, tone);
            if (marks)
            {
                Tick(p, barBox.X + barBox.Width * Frac(_lo), barBox.Y - 2 * d, barBox.Bottom + 2 * d);
                Tick(p, barBox.X + barBox.Width * Frac(_hi), barBox.Y - 2 * d, barBox.Bottom + 2 * d);
            }
        }
        if (visual == "graph") Graph(p, minV, maxV, lower, critical ? p.P.DangerText : warning ? p.P.WarnText : p.P.AccentText, marks);
        if (spark) Spark(p, lower.Inflated(-lower.Width * 0.12f, 0), critical ? p.P.DangerText : warning ? p.P.WarnText : p.P.AccentText);
    }

    private static void Tick(HudPainter p, float x, float top, float bottom) => p.Fill(new RectangleF(x - 0.75f * p.Density, top, 1.5f * p.Density, bottom - top), HudPalette.Alpha(p.P.Heading, 120));

    private void Spark(HudPainter p, RectangleF box, Color line)
    {
        if (_count < 2 || box.Width < 8 || box.Height < 4) return;
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < _count; i++)
        {
            float val = _history[(_head - _count + i + _history.Length) % _history.Length];
            lo = Math.Min(lo, val);
            hi = Math.Max(hi, val);
        }
        if (_points.Length != _count) { _points = new PointF[_count]; _area = new PointF[_count + 2]; }
        float span = hi - lo;
        for (int i = 0; i < _count; i++)
        {
            float val = _history[(_head - _count + i + _history.Length) % _history.Length];
            float y = span > 1e-6f ? box.Bottom - (val - lo) / span * box.Height : box.Y + box.Height / 2;
            _points[i] = new PointF(box.Right - box.Width * (_count - 1 - i) / (_history.Length - 1), y);
        }
        p.G.DrawLines(p.Pen(HudPalette.Alpha(line, 200), 1.3f * p.Density), _points);
        var end = _points[_count - 1];
        p.Dot(end.X, end.Y, 2 * p.Density, line);
    }

    private static readonly string[] RingParts = { "ring", "value" };

    private void DrawRing(HudPainter p, HudView v, RectangleF area, string label, string text, string unit, HudChannel channel, Color color, Color tone, double frac, float lo, float hi)
    {
        float d = p.Density;
        float size = Math.Min(area.Height, area.Width * 0.48f);
        Span<RectangleF> cells = stackalloc RectangleF[2];
        p.Arrange(v, "block.ring", area, true, 8 * d, RingParts, stackalloc float[] { size, 0 }, cells);
        var dial = new RectangleF(cells[0].X, area.Y + (area.Height - size) / 2, size, size);
        float stroke = Math.Max(4 * d, size * 0.13f);
        var ring = dial.Inflated(-stroke / 2 - d, -stroke / 2 - d);
        p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Text, 24), stroke), ring);
        float sweep = (float)(360 * Math.Clamp(frac, 0, 1));
        if (sweep > 0.5f)
        {
            if (p.P.Dark && !p.ReducedGlow) p.G.DrawArc(p.Pen(HudPalette.Alpha(tone, 45), stroke + 4 * d), ring, -90, sweep);
            p.G.DrawArc(p.Pen(tone, stroke), ring, -90, sweep);
        }
        float cx = ring.X + ring.Width / 2, cy = ring.Y + ring.Height / 2, rOut = ring.Width / 2 + stroke / 2 + d, rIn = ring.Width / 2 - stroke / 2 - d;
        foreach (float m in stackalloc float[] { lo, hi })
        {
            if (m < 0) continue;
            double a = (m * 360 - 90) * Math.PI / 180;
            p.Line(cx + (float)Math.Cos(a) * rIn, cy + (float)Math.Sin(a) * rIn, cx + (float)Math.Cos(a) * rOut, cy + (float)Math.Sin(a) * rOut, HudPalette.Alpha(p.P.Heading, 150), 1.5f * d);
        }
        if (ring.Width > 34 * d && frac >= 0)
        {
            string pct = PooledText.Number("", Math.Clamp(frac, 0, 1) * 100, "0", CultureInfo.InvariantCulture, "%");
            p.Text(pct, p.Small, p.P.Muted, ring, HAlign.Center, VAlign.Center, false);
        }
        var col = cells[1];
        float lh = p.LineHeight(p.Label);
        p.Text(p.LabelText(p.Shortened(label, p.Label, col.Width)), p.Label, p.LabelColor, new RectangleF(col.X, col.Y, col.Width, lh), HAlign.Left, VAlign.Center);
        string shownUnit = unit.Length > 0 && channel.Unit != ChannelUnit.LapTime && channel.Text is null ? unit : "";
        float unitW = shownUnit.Length > 0 ? p.Measure(shownUnit, p.SmallBold) + 4 : 0;
        var main = RectangleF.FromLTRB(col.X, col.Y + lh, col.Right, col.Bottom);
        var font = p.Fitting(text, main.Width - unitW, main.Height + 4, p.Font(26f, true), p.Big, p.Bold, p.SmallBold);
        p.Number(text, shownUnit, font, color, main, HAlign.Left, VAlign.Center);
    }

    private static readonly string[] BatteryParts = { "label", "battery" };
    private const int BatteryCells = 5;

    private void DrawBattery(HudPainter p, HudView v, RectangleF area, string label, string text, string unit, HudChannel channel, Color color, Color tone, double frac, float lo, float hi)
    {
        float d = p.Density;
        float headH = p.LineHeight(p.Label) + 2 * d;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "block.battery", area, false, 2 * d, BatteryParts, stackalloc float[] { headH, 0 }, parts);
        p.Text(p.LabelText(p.Shortened(label, p.Label, parts[0].Width)), p.Label, p.LabelColor, parts[0], HAlign.Center, VAlign.Center);
        var room = parts[1];
        float nub = Math.Max(3 * d, room.Height * 0.12f), edge = Math.Max(1.5f, 1.5f * d);
        var body = RectangleF.FromLTRB(room.X, room.Y + d, room.Right - nub - d, room.Bottom - d);
        float radius = p.Look.Corner > 0 ? Math.Min(5 * d, body.Height / 4) : 0;
        p.Outline(body, HudPalette.Alpha(p.P.Heading, 150), edge, radius);
        p.Fill(new RectangleF(body.Right + d, body.Y + body.Height * 0.3f, nub, body.Height * 0.4f), HudPalette.Alpha(p.P.Heading, 150), p.Look.Corner > 0 ? 2 * d : 0);
        var inner = body.Inflated(-edge - 2 * d, -edge - 2 * d);
        float gap = 2 * d, cw = (inner.Width - gap * (BatteryCells - 1)) / BatteryCells;
        double f = Math.Clamp(frac, 0, 1) * BatteryCells;
        for (int i = 0; i < BatteryCells; i++)
        {
            var cell = new RectangleF(inner.X + i * (cw + gap), inner.Y, cw, inner.Height);
            p.Fill(cell, HudPalette.Alpha(p.P.Text, 14));
            double part = Math.Clamp(f - i, 0, 1);
            if (part > 0.01) p.Fill(new RectangleF(cell.X, cell.Y, cw * (float)part, cell.Height), HudPalette.Alpha(tone, 150));
        }
        foreach (float m in stackalloc float[] { lo, hi })
            if (m >= 0) Tick(p, inner.X + inner.Width * m, body.Y - 1 * d, body.Bottom + 1 * d);
        string shownUnit = unit.Length > 0 && channel.Unit != ChannelUnit.LapTime && channel.Text is null ? unit : "";
        float unitW = shownUnit.Length > 0 ? p.Measure(shownUnit, p.SmallBold) + 4 : 0;
        var font = p.Fitting(text, inner.Width - unitW - 6 * d, inner.Height + 4, p.Font(26f, true), p.Big, p.Bold, p.SmallBold);
        p.Number(text, shownUnit, font, color, inner, HAlign.Center, VAlign.Center);
    }

    private static void DrawPlate(HudPainter p, HudView v, HudChannel channel)
    {
        var o = v.Options;
        var b = p.Bounds;
        float d = p.Density;
        double? raw = v.Frame.Status == SimStatus.Connected ? channel.Read(v) : null;
        double? value = raw is { } r ? HudChannels.Convert(r, channel.Unit, HudChannels.UnitsFor(channel.Unit, v)) : null;
        string unit = HudChannels.UnitText(channel.Unit, HudChannels.UnitsFor(channel.Unit, v));
        int decimals = o.Int("decimals") is >= 0 and var dc ? dc : channel.Decimals;
        string text = value is not { } x ? RaceFormat.Missing
            : channel.Text is { } named ? named(x)
            : channel.Unit == ChannelUnit.LapTime ? (channel.Id is "timeLeft" or "stint" ? RaceFormat.Clock(x) : RaceFormat.LapTime(x))
            : x.ToString("F" + decimals, CultureInfo.InvariantCulture);
        double warn = o.Number("warn"), crit = o.Number("crit");
        bool above = o.Bool("above");
        bool Past(double t) => t != 0 && value is { } vv && (above ? vv >= t : vv <= t);
        bool critical = Past(crit), warning = !critical && Past(warn);
        bool delta = channel.Id.StartsWith("delta", StringComparison.Ordinal) && value is { } dv && Math.Abs(dv) >= 0.005;
        var color = critical ? p.P.DangerText : warning ? p.P.WarnText : delta ? (value < 0 ? p.P.GoodText : p.P.DangerText) : p.P.Heading;
        var tone = critical ? p.P.Danger : warning ? p.P.Warn : p.P.Good;
        bool bar = o.Choice("visual") == "bar";
        float minV = (float)o.Number("min"), maxV = (float)o.Number("max");
        double frac = value is { } fv && maxV > minV ? (fv - minV) / (maxV - minV) : 0;
        float padX = 12 * d, padY = 5 * d, gap = 3 * d;
        float headH = p.LineHeight(p.Label), barH = bar ? 5 * d : 0, barGap = bar ? 5 * d : 0;
        string shownUnit = unit.Length > 0 && channel.Unit != ChannelUnit.LapTime && channel.Text is null ? unit : "";
        float unitW = shownUnit.Length > 0 ? p.Measure(shownUnit, p.SmallBold) + 4 : 0;
        float maxW = b.Width - 2 * padX - 2, maxH = b.Height - 2 * padY - headH - gap - barH - barGap - 2;
        var font = p.Fitting(text, maxW - unitW, maxH + 4, p.Font(30f, true), p.Font(26f, true), p.Big, p.Bold);
        float valueW = p.Measure(text, font) + unitW, valueH = Math.Min(p.LineHeight(font), Math.Max(0, maxH));
        string open = "[ ", close = " ]";
        float bracketW = p.Measure(open, p.Label) + p.Measure(close, p.Label);
        string label = p.LabelText(p.Shortened(channel.Label, p.Label, maxW - bracketW));
        float labelW = p.Measure(label, p.Label);
        float contentW = Math.Max(Math.Max(labelW + bracketW, valueW), bar ? 60 * d : 0);
        float w = Math.Min(b.Width - 2, contentW + 2 * padX), h = Math.Min(b.Height - 2, headH + gap + valueH + barGap + barH + 2 * padY);
        var plate = new RectangleF(b.X + (b.Width - w) / 2, b.Y + (b.Height - h) / 2, w, h);
        p.Plate(plate);
        float y = plate.Y + padY;
        float lx = plate.X + (plate.Width - labelW - bracketW) / 2;
        float ow = p.Measure(open, p.Label);
        p.Text(open, p.Label, p.P.Muted, new RectangleF(lx, y, ow + 1, headH), HAlign.Left, VAlign.Center, false);
        p.Text(label, p.Label, p.P.AccentText, new RectangleF(lx + ow, y, labelW + 1, headH), HAlign.Left, VAlign.Center, false);
        p.Text(close, p.Label, p.P.Muted, new RectangleF(lx + ow + labelW, y, bracketW - ow + 1, headH), HAlign.Left, VAlign.Center, false);
        y += headH + gap;
        p.Number(text, shownUnit, font, color, new RectangleF(plate.X + padX, y, plate.Width - 2 * padX, valueH), HAlign.Center, VAlign.Center);
        if (bar) p.Bar(new RectangleF(plate.X + padX, y + valueH + barGap, plate.Width - 2 * padX, barH), frac, tone, p.PanelAlpha < 128 ? HudPalette.Alpha(p.P.Heading, 80) : null);
    }

    private void Graph(HudPainter p, float minV, float maxV, RectangleF lower, Color line, bool marks)
    {
        float d = p.Density;
        var box = lower.Inflated(0, -2 * d);
        float Y(float val) => box.Bottom - (maxV > minV ? Math.Clamp((val - minV) / (maxV - minV), 0, 1) : 0.5f) * box.Height;
        if (marks)
        {
            float ly = MathF.Round(Y((float)_lo)) + 0.5f, hy = MathF.Round(Y((float)_hi)) + 0.5f;
            p.Line(box.X, ly, box.Right, ly, HudPalette.Alpha(p.P.Heading, 70), 1);
            p.Line(box.X, hy, box.Right, hy, HudPalette.Alpha(p.P.Heading, 70), 1);
        }
        if (minV < 0 && maxV > 0)
        {
            float zy = MathF.Round(Y(0)) + 0.5f, dash = 3 * d;
            for (float x = box.X; x < box.Right; x += dash * 2) p.Line(x, zy, Math.Min(box.Right, x + dash), zy, HudPalette.Alpha(p.P.Heading, 60), 1);
        }
        if (_count < 2) return;
        if (_points.Length != _count)
        {
            _points = new PointF[_count];
            _area = new PointF[_count + 2];
        }
        for (int i = 0; i < _count; i++)
        {
            float val = _history[(_head - _count + i + _history.Length) % _history.Length];
            _points[i] = new PointF(box.X + box.Width * i / (_history.Length - 1), Y(val));
            _area[i] = _points[i];
        }
        _area[_count] = new PointF(_points[_count - 1].X, lower.Bottom);
        _area[_count + 1] = new PointF(_points[0].X, lower.Bottom);
        p.G.FillPolygon(p.Brush(HudPalette.Alpha(line, p.P.Dark ? 40 : 30)), _area);
        p.G.DrawLines(p.Pen(line, 1.6f * d), _points);
        var end = _points[_count - 1];
        if (p.P.Dark && !p.ReducedGlow) p.Dot(end.X, end.Y, 5 * d, HudPalette.Alpha(line, 70));
        p.Dot(end.X, end.Y, 3 * d, line);
    }
}
