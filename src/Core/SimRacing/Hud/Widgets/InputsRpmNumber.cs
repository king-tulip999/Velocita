using System.Drawing;
using System.Globalization;
using Core.Config;
using Core.SimRacing.Race;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class InputsWidget
{
    private const float RpmNumberAspect = 1.4f;

    private Color NumberInk(HudPainter p, in Live live)
    {
        if (live.Rpm is not { } rpm) return p.P.Muted;
        var sc = live.Scale;
        if (live.Limiter) return FlashOn(p, live.Now, LimiterHz) ? FlashColor(p) : p.P.Danger;
        if (rpm < sc.First) return p.P.Heading;
        return ArcColor(p, live);
    }

    private void RpmNumber(HudPainter p, HudView v, in Live live, RectangleF area)
    {
        float u = Math.Max(0.05f, Math.Min(area.Height / 96f, area.Width / (96f * RpmNumberAspect)));
        var r = new RectangleF(area.X + (area.Width - 96 * u * RpmNumberAspect) / 2, area.Y + (area.Height - 96 * u) / 2, 96 * u * RpmNumberAspect, 96 * u);
        var caption = p.Font(Math.Max(5, 8 * u), true);
        float ch = p.LineHeight(caption);
        p.Text(Units.Rpm, caption, p.P.Faint, new RectangleF(r.X + 2 * u, r.Y + 2 * u, 40 * u, ch), HAlign.Left, VAlign.Center, false);
        var f = v.Frame;
        if (_speed)
        {
            string speed = f.Speed is { } ms ? PooledText.Number("", RaceFormat.SpeedValue(ms, v.PlainSpeedUnits), "0", CultureInfo.InvariantCulture) : RaceFormat.Missing;
            string unit = v.PlainSpeedUnits == HudUnits.Imperial ? Units.Mph : Units.Kmh;
            p.Text(PooledText.Concat(speed, " ", unit), caption, p.P.Muted, new RectangleF(r.Right - 70 * u, r.Y + 2 * u, 68 * u, ch), HAlign.Right, VAlign.Center, false);
        }
        float gearW = _gear ? 34 * u * _style.GearScale : 0;
        var mid = RectangleF.FromLTRB(r.X + 2 * u, r.Y + 4 * u + ch, r.Right - 2 * u - gearW, r.Bottom - 4 * u);
        string text = live.Rpm is { } rpm ? PooledText.Number("", (long)(Math.Round(rpm / 10) * 10)) : RaceFormat.Missing;
        float px = 46 * u;
        var size = p.DisplaySize(text, px);
        while ((size.Width > mid.Width || size.Height > mid.Height) && px > 6)
        {
            px *= 0.9f;
            size = p.DisplaySize(text, px);
        }
        p.Display(text, px, NumberInk(p, live), mid, HAlign.Center, VAlign.Center);
        if (!_gear) return;
        var g = RectangleF.FromLTRB(mid.Right + 3 * u, mid.Y, r.Right, mid.Bottom);
        p.Line(g.X - 1.5f * u, g.Y + 4 * u, g.X - 1.5f * u, g.Bottom - 4 * u, HudPalette.Alpha(p.P.LineStrong, 140), 1);
        float gpx = 28 * u * _style.GearScale, gh = p.DisplaySize("8", gpx).Height;
        float gy = g.Y + (g.Height - gh) / 2 + _style.GearShift * g.Height * 0.22f;
        p.Display(GearText(f.Gear), gpx, GearColor(p, live, f.Gear), new RectangleF(g.X, gy, g.Width, gh), HAlign.Center, VAlign.Center);
    }
}
