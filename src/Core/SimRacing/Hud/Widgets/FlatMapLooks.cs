using System.Drawing;
using System.Globalization;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class FlatMapWidget
{
    private const float RingDot = 6.5f, RingNeed = 210;
    private static readonly string[] RingParts = { "ring", "gaps" };
    private const string NoBestLap = "Bends by turns until you have a best lap";

    private readonly BestLapSpeed _speedLap = new();
    private float[]? _speedFrom;
    private float[] _speedShape = Array.Empty<float>();
    private float[] _shape = Array.Empty<float>();
    private bool _shapeNote;
    private float _ringR;
    private int? _ringLapFor;
    private string _ringLap = "";

    private void SpeedShape(HudPainter p, TelemetryFrame f, TrackMap? map)
    {
        var profile = _speedLap.Get(p, f, map);
        if (profile is null)
        {
            _shapeNote = true;
            return;
        }
        if (!ReferenceEquals(profile, _speedFrom))
        {
            _speedFrom = profile;
            _speedShape = new float[profile.Length];
            for (int i = 0; i < profile.Length; i++) _speedShape[i] = profile[i] * 1.6f - 0.8f;
        }
        _shape = _speedShape;
    }

    private void ShapeNote(HudPainter p, RectangleF area)
    {
        var font = p.Tiny;
        float h = p.LineHeight(font);
        p.Text(NoBestLap, font, p.P.Faint, new RectangleF(area.X + 14 * p.Density, area.Y, area.Width - 28 * p.Density, h), HAlign.Right, VAlign.Center);
    }

    private (float X, float Y) RingAt(double pct)
    {
        double a = (pct - Math.Floor(pct)) * Math.PI * 2;
        return (_cx + _ringR * (float)Math.Sin(a), _y - _ringR * (float)Math.Cos(a));
    }

    private static (float X, float Y) RingTangent(double pct)
    {
        double a = (pct - Math.Floor(pct)) * Math.PI * 2;
        return ((float)Math.Cos(a), (float)Math.Sin(a));
    }

    private void LayoutRing(HudPainter p, HudView v, RectangleF area)
    {
        var f = v.Frame;
        float d = p.Density;
        bool turns = v.Options.Bool("turns") && _turnPct.Length > 0, gaps = v.Options.Bool("gaps");
        float row = MapMarks.TagHeight(p) + 2 * d;
        p.NeedBelow(area, RingNeed * d);
        _sizes[0] = 0;
        _sizes[1] = gaps ? row : -1;
        p.Arrange(v, "flatmap.ring", area, false, 4 * d, RingParts, _sizes.AsSpan(0, 2), _boxes.AsSpan(0, 2));
        var box = _boxes[0];
        float margin = (turns ? 13 : 4) * d + Math.Max(_trackW / 2 + _edgeW, 8 * d);
        _ringR = Math.Max(6 * d, Math.Min(box.Width, box.Height) / 2 - margin);
        _cx = box.X + box.Width / 2;
        _y = box.Y + box.Height / 2;
        var circle = new RectangleF(_cx - _ringR, _y - _ringR, _ringR * 2, _ringR * 2);
        var g = p.G;
        if (_edgeW > 0) g.DrawEllipse(p.Pen(_edgeColor, _trackW + 2 * _edgeW), circle);
        g.DrawEllipse(p.Pen(_trackColor, _trackW), circle);
        float sweep = (float)((_myPct - Math.Floor(_myPct)) * 360);
        if (_driven && sweep > 1) g.DrawArc(p.Pen(HudPalette.Alpha(p.P.Accent, 170), _trackW), circle, -90, sweep);
        if (v.Options.Bool("sectors"))
            foreach (var s in f.Session.Sectors)
                if (s.StartPct is > 0 and < 1) RadialTick(p, s.StartPct, Reach(p, 6, 2), p.P.Faint, 1);
        if (_startLine) RadialTick(p, 0, Reach(p, 8, 3), p.P.Heading, 3 * d);
        if (turns)
            for (int i = 0; i < _turnPct.Length; i++)
            {
                double a = (_turnPct[i] - Math.Floor(_turnPct[i])) * Math.PI * 2;
                float rr = _ringR + _trackW / 2 + _edgeW + 8 * d;
                TurnText(p, i, _cx + rr * (float)Math.Sin(a), _y - rr * (float)Math.Cos(a));
            }
        if (_ringR >= 34 * d)
        {
            if (f.Lap != _ringLapFor)
            {
                _ringLapFor = f.Lap;
                _ringLap = f.Lap is { } lap and > 0 ? "Lap " + lap.ToString(CultureInfo.InvariantCulture) : "";
            }
            var font = p.Bold;
            float lh = p.LineHeight(font), sh = p.LineHeight(p.Tiny), inner = _ringR * 1.6f - _trackW;
            p.Text(_ringLap, font, p.P.Heading, new RectangleF(_cx - inner / 2, _y - lh / 2 - sh / 2, inner, lh), HAlign.Center, VAlign.Center);
            p.Text(PooledText.Number("", _myPct * 100, "0", CultureInfo.InvariantCulture, "% of the lap"), p.Tiny, p.P.Muted, new RectangleF(_cx - inner / 2, _y + lh / 2 - sh / 2, inner, sh), HAlign.Center, VAlign.Center);
        }
        if (gaps) RingGaps(p, v, _boxes[1]);
    }

    private void RadialTick(HudPainter p, double pct, float half, Color c, float width)
    {
        double a = (pct - Math.Floor(pct)) * Math.PI * 2;
        float sx = (float)Math.Sin(a), cy = (float)-Math.Cos(a);
        p.Line(_cx + sx * (_ringR - half), _y + cy * (_ringR - half), _cx + sx * (_ringR + half), _y + cy * (_ringR + half), c, width);
    }

    private void RingGaps(HudPainter p, HudView v, RectangleF r)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if (me < 0 || me >= TelemetryFrame.MaxCars) return;
        float cy = r.Y + r.Height / 2;
        if (_rivals.Ahead >= 0 && FieldOrder.GapSeconds(f, me, _rivals.Ahead, v.Race.Profile) is { } a)
            MapMarks.Tag(p, r.X, cy, PooledText.Number("Ahead ", Math.Abs(a), "0.0", CultureInfo.InvariantCulture, " " + Services.CapsUnits.S), p.P.Attack);
        if (_rivals.Behind >= 0 && FieldOrder.GapSeconds(f, me, _rivals.Behind, v.Race.Profile) is { } b)
            MapMarks.Tag(p, r.Right, cy, PooledText.Number("Behind ", Math.Abs(b), "0.0", CultureInfo.InvariantCulture, " " + Services.CapsUnits.S), p.P.Defend, HAlign.Right);
    }
}
