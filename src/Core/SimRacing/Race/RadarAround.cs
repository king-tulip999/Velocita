using System.Drawing;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Race;

internal struct RadarBlip
{
    public int CarIdx;
    public double Offset;
    public int Side;
    public double Lateral;
    public bool OffTrack;
    public PointF World;
    public PointF Heading;
}

internal sealed class RadarAround
{
    public const double DefaultCarLength = 4.7, LaneMetres = 3.4, SideBySideMetres = 3.0, AlongsideReach = 1.25;
    private const double SlideSeconds = 0.12, TurnSeconds = 0.15, HeadingLookMetres = 8;

    private readonly List<RadarBlip> _blips = new(TelemetryFrame.MaxCars);
    private readonly List<int> _near = new(8), _loose = new(TelemetryFrame.MaxCars), _free = new(4), _forget = new(8);
    private readonly Dictionary<int, int> _remembered = new();
    private readonly double[] _offset = new double[TelemetryFrame.MaxCars], _target = new double[TelemetryFrame.MaxCars], _shown = new double[TelemetryFrame.MaxCars];
    private readonly int[] _side = new int[TelemetryFrame.MaxCars], _cars = new int[TelemetryFrame.MaxCars];
    private readonly PointF[] _heading = new PointF[TelemetryFrame.MaxCars];
    private PointF _meHeading;
    private bool _meHeadingSet;
    private readonly bool[] _off = new bool[TelemetryFrame.MaxCars], _seen = new bool[TelemetryFrame.MaxCars], _wasSeen = new bool[TelemetryFrame.MaxCars];
    private double _at = double.NaN;

    public IReadOnlyList<RadarBlip> Blips => _blips;
    public bool HasMap { get; private set; }
    public PointF Me { get; private set; }
    public PointF MeHeading { get; private set; } = new(0, -1);
    public double MetresPerUnit { get; private set; } = 1;
    public CarSides Sides { get; private set; }

    public void AddSample(RadarBlip blip, CarSides sides)
    {
        _blips.Add(blip);
        Sides = sides;
    }

    public void Build(TelemetryFrame f, TrackMap? map, double reach, bool sideLanes, bool offTrack, double? carLength, double now, bool snap)
    {
        _blips.Clear();
        HasMap = false;
        Sides = f.Sides;
        Array.Clear(_seen);
        int me = f.PlayerCarIdx;
        if ((uint)me >= TelemetryFrame.MaxCars || f.OnPitRoad || f.Session.TrackLengthKm is not { } km || km <= 0 || f.CarLapDistPct[me] < 0) { Forget(); return; }
        double metres = km * 1000, mine = f.CarLapDistPct[me], length = carLength ?? DefaultCarLength;
        double dt = double.IsNaN(_at) ? 0 : Math.Clamp(now - _at, 0, 0.5);
        _at = now;
        double ease = snap || dt <= 0 ? 1 : 1 - Math.Exp(-dt / SlideSeconds);
        double turn = snap || dt <= 0 ? 1 : 1 - Math.Exp(-dt / TurnSeconds);
        double look = HeadingLookMetres / metres;
        if (map is { Length: > 0 })
        {
            HasMap = true;
            MetresPerUnit = metres / map.Length;
            Me = map.At(mine);
            var h = Smooth(map, mine, look);
            _meHeading = _meHeadingSet ? Blend(_meHeading, h, turn) : h;
            _meHeadingSet = true;
            MeHeading = _meHeading;
        }

        var cars = _cars.AsSpan();
        int count = 0;
        for (int i = 0; i < TelemetryFrame.MaxCars; i++)
        {
            if (i == me || f.CarLapDistPct[i] < 0 || f.CarOnPitRoad[i]) continue;
            var surface = f.CarSurface[i];
            bool off = surface == TrackSurface.OffTrack;
            if (surface != TrackSurface.OnTrack && !(off && offTrack)) continue;
            double offset = RadarModel.Offset(mine, f.CarLapDistPct[i], metres);
            bool close = Math.Abs(offset) <= reach;
            if (!close && HasMap) close = TrackMap.Distance(map!.At(f.CarLapDistPct[i]), Me) * MetresPerUnit <= reach;
            if (!close) continue;
            _offset[i] = offset;
            _off[i] = off;
            _side[i] = 0;
            _target[i] = 0;
            _seen[i] = true;
            cars[count++] = i;
        }

        AssignSides(cars[..count], f.Sides, length, sideLanes);
        Spread(cars[..count], length);

        var right = new PointF(-MeHeading.Y, MeHeading.X);
        for (int k = 0; k < count; k++)
        {
            int i = cars[k];
            _shown[i] = snap || !_wasSeen[i] ? _target[i] : _shown[i] + (_target[i] - _shown[i]) * ease;
            var blip = new RadarBlip { CarIdx = i, Offset = _offset[i], Side = _side[i], Lateral = _shown[i], OffTrack = _off[i] };
            if (HasMap)
            {
                double u = 1 / MetresPerUnit;
                if (_side[i] != 0)
                {
                    blip.World = new PointF((float)(Me.X + MeHeading.X * _offset[i] * u + right.X * _shown[i] * u), (float)(Me.Y + MeHeading.Y * _offset[i] * u + right.Y * _shown[i] * u));
                    blip.Heading = MeHeading;
                }
                else
                {
                    double pct = f.CarLapDistPct[i];
                    var at = map!.At(pct);
                    var h = Smooth(map, pct, look);
                    blip.World = new PointF((float)(at.X - h.Y * _shown[i] * u), (float)(at.Y + h.X * _shown[i] * u));
                    _heading[i] = _wasSeen[i] ? Blend(_heading[i], h, turn) : h;
                    blip.Heading = _heading[i];
                }
            }
            _blips.Add(blip);
        }
        Array.Copy(_seen, _wasSeen, TelemetryFrame.MaxCars);
    }

    internal static PointF Smooth(TrackMap map, double pct, double look)
    {
        var a = map.At(pct - look);
        var b = map.At(pct + look);
        double len = TrackMap.Distance(a, b);
        return len <= 0 ? map.Heading(pct) : new PointF((float)((b.X - a.X) / len), (float)((b.Y - a.Y) / len));
    }

    internal static PointF Blend(PointF from, PointF to, double t)
    {
        double x = from.X + (to.X - from.X) * t, y = from.Y + (to.Y - from.Y) * t, len = Math.Sqrt(x * x + y * y);
        return len < 1e-6 ? to : new PointF((float)(x / len), (float)(y / len));
    }

    private void Forget()
    {
        _meHeadingSet = false;
        _remembered.Clear();
        Array.Clear(_wasSeen);
        _at = double.NaN;
    }

    internal static int Slots(CarSides sides, Span<int> into)
    {
        switch (sides)
        {
            case CarSides.Left: into[0] = -1; return 1;
            case CarSides.Right: into[0] = 1; return 1;
            case CarSides.LeftRight: into[0] = -1; into[1] = 1; return 2;
            case CarSides.TwoLeft: into[0] = -1; into[1] = -1; return 2;
            case CarSides.TwoRight: into[0] = 1; into[1] = 1; return 2;
            default: return 0;
        }
    }

    private void AssignSides(ReadOnlySpan<int> cars, CarSides sides, double length, bool sideLanes)
    {
        _near.Clear();
        foreach (int i in cars) if (Math.Abs(_offset[i]) < length * AlongsideReach) _near.Add(i);
        _near.Sort((a, b) => Math.Abs(_offset[a]).CompareTo(Math.Abs(_offset[b])));
        _forget.Clear();
        foreach (var car in _remembered.Keys) if (!_near.Contains(car)) _forget.Add(car);
        foreach (var car in _forget) _remembered.Remove(car);
        if (!sideLanes) return;
        Span<int> slots = stackalloc int[2];
        int n = Slots(sides, slots);
        if (n == 0) return;
        if (n == 1 && _near.Count == 1) _remembered[_near[0]] = slots[0];
        _free.Clear();
        for (int k = 0; k < n; k++) _free.Add(slots[k]);
        foreach (int i in _near)
        {
            if (!_remembered.TryGetValue(i, out int side)) continue;
            int at = _free.IndexOf(side);
            if (at < 0) continue;
            _side[i] = side;
            _free.RemoveAt(at);
        }
        foreach (int i in _near)
        {
            if (_free.Count == 0) break;
            if (_side[i] != 0) continue;
            _side[i] = _free[0];
            _remembered[i] = _free[0];
            _free.RemoveAt(0);
        }
        foreach (int i in _near) if (_side[i] != 0) _target[i] = _side[i] * LaneMetres;
    }

    private void Spread(ReadOnlySpan<int> cars, double length)
    {
        _loose.Clear();
        foreach (int i in cars) if (_side[i] == 0 && Math.Abs(_offset[i]) >= length) _loose.Add(i);
        _loose.Sort((a, b) => _offset[a].CompareTo(_offset[b]));
        for (int s = 0; s < _loose.Count;)
        {
            int e = s + 1;
            while (e < _loose.Count && _offset[_loose[e]] - _offset[_loose[e - 1]] < length) e++;
            int n = e - s;
            if (n > 1)
            {
                _loose.Sort(s, n, Comparer<int>.Default);
                for (int k = 0; k < n; k++) _target[_loose[s + k]] = (k - (n - 1) / 2.0) * SideBySideMetres;
            }
            s = e;
        }
    }
}
