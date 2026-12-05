using System.Drawing;
using System.Globalization;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class WeatherWidget
{
    public const string PanelLook = "panel", StripLook = "strip";
    public const float PanelW = 230, PanelH = 370;

    private const float SpeedPx = 28f;
    private static readonly string[] PanelParts = { "sky", "wind", "rows", "wetBar" };
    private readonly List<(string Label, string Value, Color Color, bool Primary)> _rows = new();

    private void DrawPanel(HudPainter p, HudView v, Func<double?, string> temp)
    {
        var f = v.Frame;
        float d = p.Density;
        var area = p.Header("Weather");
        var rows = v.Options.Columns("rows");
        bool wind = v.Options.Bool("wind");
        bool track = v.Options.Bool("wetBar");
        float rowH = Math.Max(p.LineHeight(p.Small) + 9 * d, p.LineHeight(p.Bold) + 5 * d);
        float wetH = track ? p.LineHeight(p.SmallBold) + 18 * d : 0;
        float skyH = 44 * d;
        float wordH = v.Options.Bool("windWord") ? p.LineHeight(p.SmallBold) + 2 * d : 0, speedH = p.DisplaySize("0", SpeedPx).Height + 10 * d;
        float listH = rowH * rows.Count;
        float rest = area.Height - listH;
        bool sky = v.Options.Bool("sky") && rest >= skyH;
        if (sky) rest -= skyH;
        bool wet = track && rest >= wetH;
        if (wet) rest -= wetH;
        float dialRoom = rest - wordH - speedH - 6 * d;
        bool dial = wind && dialRoom >= 56 * d;
        float side = dial ? Math.Min(area.Width * 0.7f, dialRoom) : 0;
        if (dial) rest -= side + wordH + speedH + 6 * d;
        if (rest > 0 && rows.Count > 0) rowH += Math.Min(rest / rows.Count, rowH * 0.5f);
        Span<RectangleF> parts = stackalloc RectangleF[4];
        Span<float> heights = stackalloc float[4];
        heights[0] = sky ? skyH : -1;
        heights[1] = dial ? side + wordH + speedH + 6 * d : -1;
        heights[2] = 0;
        heights[3] = wet ? wetH : -1;
        p.Arrange(v, "weather.panel", area, false, 0, PanelParts, heights, parts);
        if (sky) SkyPiece(p, v, parts[0]);
        if (dial) WindPiece(p, v, parts[1], side, wordH, speedH);
        _rows.Clear();
        foreach (var id in rows)
        {
            switch (id)
            {
                case "track": _rows.Add(("Track", temp(f.TrackTemp), p.P.Heading, true)); break;
                case "air": _rows.Add(("Air", temp(f.AirTemp), p.P.Heading, true)); break;
                case "wind":
                    string dir = f.WindDir is { } from ? RaceFormat.Compass(from + Math.PI) : RaceFormat.Missing;
                    _rows.Add(("Wind", f.WindSpeed is { } ws ? PooledText.Number("", RaceFormat.SpeedValue(ws, v.PlainSpeedUnits), "0", CultureInfo.InvariantCulture, WindSuffix(RaceFormat.SpeedUnit(v.PlainSpeedUnits), dir)) : RaceFormat.Missing, p.P.Heading, false));
                    break;
                case "humidity": _rows.Add(("Humidity", f.Humidity is { } h ? PooledText.Number("", h * 100, "0", CultureInfo.InvariantCulture, "%") : RaceFormat.Missing, p.P.Heading, true)); break;
                case "rain": _rows.Add(("Rain", f.Precipitation is { } r ? PooledText.Number("", r * 100, "0", CultureInfo.InvariantCulture, "%") : RaceFormat.Missing, f.Precipitation is > 0 ? p.P.WarnText : p.P.Heading, true)); break;
                case "fog": _rows.Add(("Fog", f.Fog is { } fog ? PooledText.Number("", fog * 100, "0", CultureInfo.InvariantCulture, "%") : RaceFormat.Missing, p.P.Heading, true)); break;
                case "rubber":
                    var (rubber, carried) = f.Session.RubberFor(f.SessionNum);
                    string rubberText = Rubber(rubber);
                    if (carried && rubberText != RaceFormat.Missing && v.Options.Bool("carried"))
                    {
                        string full = rubberText + ", carried over";
                        rubberText = p.Measure(full, p.Bold) + p.Measure("Rubber", p.Small) + 16 * d <= parts[2].Width ? full : rubberText;
                    }
                    _rows.Add(("Rubber", rubberText, p.P.Heading, false));
                    break;
                case RainTrendRow:
                    _rows.Add(("Rain trend", RainTrendText(v), RainTrendColor(p, v), false));
                    break;
                case TrackGraphRow:
                    _rows.Add(("Track since start", TrackSinceStart(v), p.P.Heading, false));
                    break;
                case "trend":
                    _rows.Add(("Track, last 10 min", v.Race.Weather.TrackPerWindow is { } tr ? (tr < 0 ? "−" : "+") + RaceFormat.TempDelta(Math.Abs(tr), v.TempUnits) : RaceFormat.Missing, p.P.Muted, false));
                    break;
            }
        }
        var list = parts[2];
        float y = list.Y;
        for (int i = 0; i < _rows.Count; i++)
        {
            if (y + rowH > list.Bottom + 1) { p.Overflow?.Add(("rows", rows[i])); continue; }
            var row = new RectangleF(list.X, y, list.Width, rowH);
            p.Line(row.X, MathF.Round(row.Y) + 0.5f, row.Right, MathF.Round(row.Y) + 0.5f, HudPalette.Alpha(p.P.LineStrong, 70), 1);
            var (label, value, color, primary) = _rows[i];
            float vw = p.Measure(value, p.Bold) + 4;
            p.Text(label, p.Small, p.P.Muted, new RectangleF(row.X + 2 * d, row.Y, Math.Max(0, row.Width - vw - 8 * d), row.Height), HAlign.Left, VAlign.Center);
            var valueBox = new RectangleF(row.Right - vw - 2 * d, row.Y, vw, row.Height);
            if (primary) p.Number(value, p.Bold, color, valueBox, HAlign.Right, VAlign.Center);
            else p.Text(value, p.Bold, color, valueBox, HAlign.Right, VAlign.Center, false);
            if (rows[i] == TrackGraphRow)
            {
                float lw = p.Measure(label, p.Small) + 10 * d;
                TrackSpark(p, v, RectangleF.FromLTRB(row.X + 2 * d + lw, row.Y + 4 * d, valueBox.X - 8 * d, row.Bottom - 4 * d));
            }
            if (rows[i] == "track" && TrendRoom(p, v) is > 0 and var room) TrendArrow(p, valueBox.X - room, row.Y + row.Height / 2, 10 * d, v.Race.Weather.TrackPerWindow);
            p.Item("rows", rows[i], row);
            y += rowH;
        }
        if (wet) Wetness(p, v, parts[3]);
    }

    private static void SkyPiece(HudPainter p, HudView v, RectangleF r)
    {
        var f = v.Frame;
        float d = p.Density;
        float s = Math.Min(32 * d, r.Height - 8 * d);
        var icon = new RectangleF(r.X + 2 * d, r.Y + (r.Height - s) / 2, s * 1.15f, s);
        string skyName = f.Session.Skies;
        Icon(p, icon, skyName, f.Precipitation is > 0, v.Now, LineIcons(v));
        var nameFont = p.Font(15f, true);
        float x = icon.Right + 10 * d, w = Math.Max(0, r.Right - x);
        float nh = p.LineHeight(nameFont), lh = p.LineHeight(p.Small), top = r.Y + (r.Height - nh - lh) / 2;
        p.Text(skyName.Length > 0 ? SentenceCase(skyName) : RaceFormat.Missing, nameFont, p.P.Heading, new RectangleF(x, top, w, nh), HAlign.Left, VAlign.Center);
        p.Text(SkySentence(f), p.Small, IsWet(f) ? p.P.WarnText : p.P.Muted, new RectangleF(x, top + nh, w, lh), HAlign.Left, VAlign.Center);
    }

    private void WindPiece(HudPainter p, HudView v, RectangleF r, float side, float wordH, float speedH)
    {
        var f = v.Frame;
        float d = p.Density;
        bool turn = v.Options.Bool("turn");
        double heading = turn && f.YawNorth is { } yaw ? yaw : 0;
        double? toward = f.WindDir is { } from ? from + Math.PI : null;
        var relation = toward is { } t ? WindArrow.Relation(f.WindSpeed, t, heading) : WindRelation.Calm;
        var color = WindArrow.ColorOf(p, relation, "headtail");
        double? bearing = toward is { } tw ? tw - heading : null;
        var dialBox = new RectangleF(r.X + (r.Width - side) / 2, r.Y + 2 * d, side, side);
        _dial.Draw(p, dialBox, bearing, color, v.Options.Bool("north") && (!turn || f.YawNorth is not null), heading);
        var wordBox = new RectangleF(r.X, dialBox.Bottom + 2 * d, r.Width, wordH);
        if (wordH > 0)
        {
            string word = WindDial.Fit(p, p.SmallBold, wordBox.Width, f.WindSpeed is null || toward is null ? null : relation, bearing);
            p.Text(word, p.SmallBold, color, wordBox, HAlign.Center, VAlign.Center, false);
        }
        string number = f.WindSpeed is { } ws ? PooledText.Number("", RaceFormat.SpeedValue(ws, v.PlainSpeedUnits), "0", CultureInfo.InvariantCulture) : RaceFormat.Missing;
        string unit = RaceFormat.SpeedUnit(v.PlainSpeedUnits);
        var size = p.DisplaySize(number, SpeedPx);
        float uw = p.Measure(unit, p.SmallBold) + 4 * d;
        var speedBox = new RectangleF(r.X + (r.Width - size.Width - uw) / 2, wordBox.Bottom + (speedH - size.Height) / 2, size.Width + 1, size.Height);
        p.Display(number, SpeedPx, p.P.Heading, speedBox, HAlign.Left, VAlign.Top);
        p.Text(unit, p.SmallBold, p.P.Muted, new RectangleF(speedBox.Right + 3 * d, speedBox.Bottom - p.LineHeight(p.SmallBold) + 2 * d, uw, p.LineHeight(p.SmallBold)), HAlign.Left, VAlign.Top, false);
    }

    private (string Unit, string Dir, string Text) _windSuffix = ("", "", "");

    private string WindSuffix(string unit, string dir)
    {
        var known = _windSuffix;
        if (ReferenceEquals(known.Unit, unit) && ReferenceEquals(known.Dir, dir)) return known.Text;
        string text = " " + unit + " " + dir;
        _windSuffix = (unit, dir, text);
        return text;
    }

    private static string Rubber(string? rubber) => string.IsNullOrEmpty(rubber) ? RaceFormat.Missing
        : char.ToUpperInvariant(rubber[0]) + (rubber.EndsWith(" usage", StringComparison.OrdinalIgnoreCase) ? rubber[1..^6] : rubber[1..]);

    private const string SurfaceLabel = "Track surface";

    private static void Wetness(HudPainter p, HudView v, RectangleF r)
    {
        var f = v.Frame;
        float d = p.Density;
        p.Region("wetBar", r);
        p.Line(r.X, MathF.Round(r.Y) + 0.5f, r.Right, MathF.Round(r.Y) + 0.5f, HudPalette.Alpha(p.P.LineStrong, 70), 1);
        float lh = p.LineHeight(p.SmallBold);
        var text = new RectangleF(r.X + 2 * d, r.Y + 4 * d, r.Width - 4 * d, lh);
        p.Text(SurfaceLabel, p.Small, p.P.Muted, text, HAlign.Left, VAlign.Center);
        bool wet = f.TrackWetness is > 1 || f.DeclaredWet == true;
        string declared = f.DeclaredWet == true ? "Declared wet · " : "";
        bool showLevel = v.Options.Bool("wetLevel") && f.TrackWetness is >= 1;
        string state = PooledText.Concat(declared, RaceFormat.Wetness(f.TrackWetness), showLevel ? PooledText.Concat(" ", RaceFormat.WetLevel(f.TrackWetness)) : "");
        float room = text.Width - p.Measure(SurfaceLabel, p.Small) - 10 * d;
        if (showLevel && p.Measure(state, p.SmallBold) > room) state = PooledText.Concat(declared, RaceFormat.WetLevel(f.TrackWetness));
        p.Text(state, p.SmallBold, f.TrackWetness is null ? p.P.Muted : wet ? p.P.WarnText : p.P.GoodText, text, HAlign.Right, VAlign.Center, false);
        int level = f.TrackWetness is { } w ? Math.Clamp(w - 1, 0, RaceFormat.WetSteps) : 0;
        var barBox = new RectangleF(r.X + 2 * d, text.Bottom + 4 * d, r.Width - 4 * d, 6 * d);
        p.Bar(barBox, f.TrackWetness is null ? 0 : Math.Max(0.03, level / (double)RaceFormat.WetSteps), p.P.ClutchInput);
    }
}
