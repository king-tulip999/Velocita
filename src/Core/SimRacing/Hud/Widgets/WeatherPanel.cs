using System.Drawing;
using System.Globalization;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class WeatherWidget
{
    public const string PanelLook = "panel", StripLook = "strip";
    public const float PanelW = 230, PanelH = 370;

    private const float DialShare = 0.62f, DialMost = 0.82f;
    private static readonly string[] PanelParts = { "wind", "rows", "wetBar" };
    private readonly List<(string Label, string Value, Color Color, bool Primary)> _rows = new();

    private void DrawPanel(HudPainter p, HudView v, Func<double?, string> temp)
    {
        var f = v.Frame;
        float d = p.Density;
        var area = p.Header("Weather", f.Session.Skies.Length > 0 ? SentenceCase(f.Session.Skies) : null, p.P.Heading);
        var rows = v.Options.Columns("rows");
        bool wind = v.Options.Bool("wind");
        bool track = v.Options.Bool("wetBar");
        float rowH = Math.Max(p.LineHeight(p.SmallBold) + 9 * d, p.LineHeight(p.Bold) + 5 * d);
        float wetH = track ? p.LineHeight(p.SmallBold) + 22 * d : 0;
        float listH = rowH * rows.Count;
        float dialRoom = area.Height - listH - wetH;
        double heading = v.Options.Bool("turn") && f.YawNorth is { } yaw ? yaw : 0;
        bool dial = wind && dialRoom >= 70 * d;
        float side = dial ? Math.Min(area.Width * DialShare + Math.Max(0, (dialRoom - 8 * d - area.Width * DialShare) * 0.35f), Math.Min(area.Width * DialMost, dialRoom - 8 * d)) : 0;
        float left = area.Height - (dial ? side + 8 * d : 0);
        float leftover = left - Math.Min(left, listH);
        bool wet = track && leftover >= wetH * 0.8f;
        float spare = left - listH - (wet ? Math.Min(leftover, wetH) : 0);
        if (spare > 0 && rows.Count > 0) rowH += Math.Min(spare / rows.Count, rowH * 0.6f);
        Span<RectangleF> parts = stackalloc RectangleF[3];
        Span<float> heights = stackalloc float[3];
        heights[0] = dial ? side + 8 * d : -1;
        heights[1] = 0;
        heights[2] = wet ? Math.Min(leftover, wetH) : -1;
        p.Arrange(v, "weather.panel", area, false, 0, PanelParts, heights, parts);
        if (dial)
        {
            var top = parts[0];
            var box = new RectangleF(top.X + (top.Width - side) / 2, top.Y + 4 * d, side, side);
            double? toward = f.WindDir is { } from ? from + Math.PI : null;
            WindArrow.Draw(p, box, f.WindSpeed, toward, heading, "headtail", v.Units, true, north: !v.Options.Bool("turn") || f.YawNorth is not null);
        }
        _rows.Clear();
        foreach (var id in rows)
        {
            switch (id)
            {
                case "track": _rows.Add(("Track temp", temp(f.TrackTemp), p.P.Heading, true)); break;
                case "air": _rows.Add(("Air temp", temp(f.AirTemp), p.P.Heading, true)); break;
                case "wind":
                    string dir = f.WindDir is { } from ? RaceFormat.Compass(from + Math.PI) : RaceFormat.Missing;
                    _rows.Add(("Wind", f.WindSpeed is { } ws ? PooledText.Number("", RaceFormat.SpeedValue(ws, v.Units), "0", CultureInfo.InvariantCulture, WindSuffix(RaceFormat.SpeedUnit(v.Units), dir)) : RaceFormat.Missing, p.P.Heading, false));
                    break;
                case "humidity": _rows.Add(("Humidity", f.Humidity is { } h ? PooledText.Number("", h * 100, "0", CultureInfo.InvariantCulture, "%") : RaceFormat.Missing, p.P.Heading, false)); break;
                case "rain": _rows.Add(("Rain", f.Precipitation is { } r ? PooledText.Number("", r * 100, "0", CultureInfo.InvariantCulture, "%") : RaceFormat.Missing, f.Precipitation is > 0 ? p.P.WarnText : p.P.Heading, false)); break;
                case "fog": _rows.Add(("Fog", f.Fog is { } fog ? PooledText.Number("", fog * 100, "0", CultureInfo.InvariantCulture, "%") : RaceFormat.Missing, p.P.Heading, false)); break;
                case "rubber":
                    var (rubber, carried) = f.Session.RubberFor(f.SessionNum);
                    string rubberText = Rubber(rubber);
                    if (carried && rubberText != RaceFormat.Missing)
                    {
                        string full = rubberText + ", carried over";
                        rubberText = p.Measure(full, p.SmallBold) + p.Measure("RUBBER", p.Label) + 16 * d <= parts[1].Width ? full : rubberText;
                    }
                    _rows.Add(("Rubber", rubberText, p.P.Heading, false));
                    break;
                case "trend":
                    _rows.Add(("Track 10 min", v.Race.Weather.TrackPerWindow is { } tr ? (tr < 0 ? "−" : "+") + RaceFormat.TempDelta(Math.Abs(tr), v.Units) : RaceFormat.Missing, p.P.Muted, false));
                    break;
            }
        }
        var list = parts[1];
        float y = list.Y;
        for (int i = 0; i < _rows.Count; i++)
        {
            if (y + rowH > list.Bottom + 1) { p.Overflow?.Add(("rows", rows[i])); continue; }
            var row = new RectangleF(list.X, y, list.Width, rowH);
            p.Line(row.X, MathF.Round(row.Y) + 0.5f, row.Right, MathF.Round(row.Y) + 0.5f, HudPalette.Alpha(p.P.LineStrong, 70), 1);
            var (label, value, color, primary) = _rows[i];
            var font = primary ? p.Bold : p.SmallBold;
            float vw = p.Measure(value, font) + 4;
            p.Text(p.LabelText(label), p.Label, p.LabelColor, new RectangleF(row.X + 2 * d, row.Y, Math.Max(0, row.Width - vw - 8 * d), row.Height), HAlign.Left, VAlign.Center);
            var valueBox = new RectangleF(row.Right - vw - 2 * d, row.Y, vw, row.Height);
            if (primary) p.Number(value, font, color, valueBox, HAlign.Right, VAlign.Center);
            else p.Text(value, font, color, valueBox, HAlign.Right, VAlign.Center, false);
            p.Item("rows", rows[i], row);
            y += rowH;
        }
        if (wet) Wetness(p, v, parts[2]);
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

    private void Wetness(HudPainter p, HudView v, RectangleF r)
    {
        var f = v.Frame;
        float d = p.Density;
        var barBox = new RectangleF(r.X, r.Y + 4 * d, r.Width, 10 * d);
        p.Region("wetBar", r);
        p.Fill(barBox, p.P.TraceBack, p.CornerRadius(5));
        int level = f.TrackWetness is { } w ? Math.Clamp(w - 1, 0, RaceFormat.WetSteps) : 0;
        if (level > 0)
            p.Fill(new RectangleF(barBox.X, barBox.Y, barBox.Width * level / RaceFormat.WetSteps, barBox.Height), p.P.ClutchInput, p.CornerRadius(5));
        var text = new RectangleF(r.X + 2 * d, barBox.Bottom + 4 * d, r.Width - 4 * d, r.Bottom - barBox.Bottom - 4 * d);
        p.Text("TRACK", p.Label, p.LabelColor, text, HAlign.Left, VAlign.Center);
        bool wet = f.TrackWetness is > 1 || f.DeclaredWet == true;
        string declared = f.DeclaredWet == true ? "DECLARED WET · " : "";
        bool showLevel = v.Options.Bool("wetLevel") && f.TrackWetness is >= 1;
        string state = declared + RaceFormat.Wetness(f.TrackWetness).ToUpperInvariant() + (showLevel ? " " + RaceFormat.WetLevel(f.TrackWetness) : "");
        float room = text.Width - p.Measure("TRACK", p.Label) - 10 * d;
        if (showLevel && p.Measure(state, p.SmallBold) > room) state = declared + RaceFormat.WetLevel(f.TrackWetness);
        p.Text(state, p.SmallBold, wet ? p.P.WarnText : p.P.Heading, text, HAlign.Right, VAlign.Center, false);
    }
}
