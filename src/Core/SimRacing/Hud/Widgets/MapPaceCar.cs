using System.Drawing;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class MapPaceCar
{
    public const string Badge = "SC";
    private const double BucketMetres = 10;

    public static HudOption On { get; } = HudOption.Bool("paceCar", "Safety car", false, "Shown while iRacing has the pace car out on the track. Hidden while it's parked on pit road");
    public static HudOption Gap { get; } = HudOption.Bool("paceGap", "Distance to it", true, "How far down the road the safety car is from you");

    private SessionInfo? _for;
    private int _car = -1;
    private long _bucket = long.MinValue;
    private string _text = "";

    public int Find(SessionInfo s)
    {
        if (ReferenceEquals(s, _for)) return _car;
        _for = s;
        _car = -1;
        foreach (var d in s.Drivers)
            if (d.IsPaceCar) { _car = d.CarIdx; break; }
        return _car;
    }

    public static bool OnTrack(TelemetryFrame f, int car) =>
        car >= 0 && car < TelemetryFrame.MaxCars && f.CarLapDistPct[car] >= 0 && !f.CarOnPitRoad[car];

    internal static double? MetresAhead(double myPct, double pacePct, double? trackKm)
    {
        if (trackKm is not > 0 || myPct < 0 || pacePct < 0) return null;
        double ahead = pacePct - myPct;
        ahead -= Math.Floor(ahead);
        return ahead * trackKm.Value * 1000;
    }

    public string GapText(double metres, Config.HudUnits units)
    {
        long bucket = (long)Math.Round(metres / BucketMetres);
        if (bucket == _bucket && _text.Length > 0) return _text;
        _bucket = bucket;
        return _text = PooledText.Concat(Badge, " ", RaceFormat.Distance(bucket * BucketMetres, units));
    }

    public static void Draw(HudPainter p, float x, float y, float r)
    {
        float d = p.Density, h = Math.Max(r * 2.2f, MapMarks.TagHeight(p)), w = Math.Max(h * 1.5f, p.Measure(Badge, MapMarks.TagFont(p)) + 8 * d);
        var box = new RectangleF(x - w / 2, y - h / 2, w, h);
        p.Fill(RectangleF.Inflate(box, 1.5f * d, 1.5f * d), p.P.Bg, h / 2 + 1.5f * d);
        p.Fill(box, HudPalette.FlagYellow, h / 2);
        p.Text(Badge, MapMarks.TagFont(p), HudPalette.On(HudPalette.FlagYellow), box, HAlign.Center, VAlign.Center, false);
    }

    public static float HalfWidth(HudPainter p, float r)
    {
        float h = Math.Max(r * 2.2f, MapMarks.TagHeight(p));
        return Math.Max(h * 1.5f, p.Measure(Badge, MapMarks.TagFont(p)) + 8 * p.Density) / 2;
    }
}
