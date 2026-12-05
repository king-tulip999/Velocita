using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class MapCompass
{
    public const int LeastSamples = 120;
    public const double SureAbove = 0.9, OtherBelow = 0.8, MovingAbove = 8;

    private double _sameX, _sameY, _flipX, _flipY;
    private int _count;

    public int Count => _count;

    public void Clear()
    {
        _sameX = _sameY = _flipX = _flipY = 0;
        _count = 0;
    }

    public void Add(double mapAngle, double yaw)
    {
        if (!double.IsFinite(mapAngle) || !double.IsFinite(yaw)) return;
        _sameX += Math.Cos(yaw - mapAngle);
        _sameY += Math.Sin(yaw - mapAngle);
        _flipX += Math.Cos(yaw + mapAngle);
        _flipY += Math.Sin(yaw + mapAngle);
        _count++;
    }

    public (bool Mirrored, double Offset)? Fit()
    {
        if (_count < LeastSamples) return null;
        double same = Math.Sqrt(_sameX * _sameX + _sameY * _sameY) / _count, flip = Math.Sqrt(_flipX * _flipX + _flipY * _flipY) / _count;
        if (same >= SureAbove && flip <= OtherBelow) return (false, Math.Atan2(_sameY, _sameX));
        if (flip >= SureAbove && same <= OtherBelow) return (true, Math.Atan2(_flipY, _flipX));
        return null;
    }

    public static double Bearing((bool Mirrored, double Offset) fit, double mapAngle) => fit.Mirrored ? fit.Offset - mapAngle : fit.Offset + mapAngle;
}

internal static class StraightFinder
{
    public const double StraightBelow = 0.06, LeastMetres = 120, StillUsefulMetres = 100;

    public static (double From, double To)? Next(float[] bends, double myPct, double trackMetres)
    {
        int n = bends.Length;
        if (n < 8 || trackMetres <= 0) return null;
        double step = 1.0 / n;
        int least = (int)Math.Ceiling(LeastMetres / trackMetres * n), useful = (int)Math.Ceiling(StillUsefulMetres / trackMetres * n);
        int start = (int)Math.Floor((myPct - Math.Floor(myPct)) * n);
        int back = 0;
        while (back < n && Math.Abs(bends[((start - back - 1) % n + n) % n]) < StraightBelow) back++;
        int i = 0;
        while (i < n)
        {
            if (Math.Abs(bends[(start + i) % n]) >= StraightBelow) { i++; continue; }
            int run = 0;
            while (i + run < n && Math.Abs(bends[(start + i + run) % n]) < StraightBelow) run++;
            int whole = run + (i == 0 ? back : 0);
            if (whole >= least && run >= (i == 0 ? useful : 1))
            {
                double from = (start + i) * step, to = (start + i + run) * step;
                return (from - Math.Floor(from), to - Math.Floor(to));
            }
            i += Math.Max(1, run);
        }
        return null;
    }

    public static double Angle(TrackMap map, double from, double to)
    {
        if (to < from) to += 1;
        var a = map.At(from + (to - from) * 0.15);
        var b = map.At(from + (to - from) * 0.85);
        return Math.Atan2(b.Y - a.Y, b.X - a.X);
    }
}

internal sealed class StraightWind
{
    private readonly HudMapSource _maps = new();
    private readonly MapCompass _compass = new();
    private TrackMap? _map;
    private float[] _bends = Array.Empty<float>();
    private double? _km;

    public const string Learning = "learning the track";

    public (WindRelation Relation, double Bearing)? Ahead(HudPainter p, TelemetryFrame f, out bool learning)
    {
        learning = false;
        var map = _maps.Get(p, f);
        if (map is null || f.WindDir is not { } from) return null;
        double? km = f.Session.TrackLengthKm;
        if (!ReferenceEquals(map, _map) || km != _km)
        {
            _map = map;
            _km = km;
            _bends = FlatMapShape.Bends(map, km);
            _compass.Clear();
        }
        int me = f.PlayerCarIdx;
        if (me < 0 || me >= TelemetryFrame.MaxCars || f.CarLapDistPct[me] < 0 || km is not > 0) return null;
        double pct = f.CarLapDistPct[me];
        bool sample = p.IsPreview || f.Simulated;
        if (!sample && f.Driving && !f.OnPitRoad && f.Speed is > MapCompass.MovingAbove && f.YawNorth is { } yaw && f.PlayerSurface == TrackSurface.OnTrack)
        {
            var h = map.Heading(pct);
            _compass.Add(Math.Atan2(h.Y, h.X), yaw);
        }
        if (StraightFinder.Next(_bends, pct, km.Value * 1000) is not { } straight) return null;
        double angle = StraightFinder.Angle(map, straight.From, straight.To);
        double bearing;
        if (_compass.Fit() is { } fit) bearing = MapCompass.Bearing(fit, angle);
        else if (sample && f.YawNorth is { } y)
        {
            var h = map.Heading(pct);
            bearing = y - Math.Atan2(h.Y, h.X) + angle;
        }
        else
        {
            learning = true;
            return null;
        }
        return (WindArrow.Relation(f.WindSpeed, from + Math.PI, bearing), bearing);
    }

    public static string Text(WindRelation? r, bool learning) => learning ? "Next straight: " + Learning : r switch
    {
        WindRelation.Head => "Next straight: headwind",
        WindRelation.Tail => "Next straight: tailwind",
        WindRelation.Cross => "Next straight: crosswind",
        WindRelation.Calm => "Next straight: calm",
        _ => "Next straight: " + RaceFormat.Missing,
    };

    public static string Short(WindRelation? r, bool learning) => learning ? "Straight: " + RaceFormat.Missing : r switch
    {
        WindRelation.Head => "Straight: head",
        WindRelation.Tail => "Straight: tail",
        WindRelation.Cross => "Straight: cross",
        WindRelation.Calm => "Straight: calm",
        _ => "Straight: " + RaceFormat.Missing,
    };
}
