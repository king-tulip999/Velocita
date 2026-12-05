using System.Drawing;
using System.Globalization;
using Core.Config;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class PitBoxWidget : HudWidget
{
    public const string Summary = "summary", Countdown = "countdown", Lane = "lane", Stop = "stop", Limiter = "limiter", Lollipop = "lollipop";
    public const double W = 340, H = 190;
    private const PitServices Tyres = PitServices.LeftFront | PitServices.RightFront | PitServices.LeftRear | PitServices.RightRear;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string SecondsUnit = " " + Units.S;
    private static readonly PitServices[] TyreOrder = { PitServices.LeftFront, PitServices.RightFront, PitServices.LeftRear, PitServices.RightRear };
    private static readonly string[] SummaryParts = { "hero", "verdict", "tiles" };
    private static readonly string[] SummaryHero = { "target", "speed" };
    private static readonly string[] SummaryTiles = { "rejoin", "ahead", "traffic" };
    private static readonly string[] CountdownParts = { "tiles", "lane", "footer" };
    private static readonly string[] CountdownTiles = { "target", "speed", "limit" };
    private static readonly string[] LaneParts = { "lane", "scale", "stats" };
    private static readonly string[] LaneStats = { "box", "exit", "time" };
    private static readonly string[] StopParts = { "progress", "stats" };
    private static readonly string[] StopProgress = { "ring", "services" };
    private static readonly string[] StopStats = { "rejoin", "ahead", "traffic" };

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Stop,
            new HudChoice(Summary, "Summary", "Meters to your box, your speed against the limit in words and where you'll rejoin"),
            new HudChoice(Countdown, "Countdown", "Meters to your box, your speed against the limit and the lane"),
            new HudChoice(Lane, "Lane drawing", "The pit lane with its ends, the cars in it and your box"),
            new HudChoice(Stop, "Stop progress", "The stop counting down, each service and where you'll rejoin"),
            new HudChoice(Limiter, "Limiter sign", "A big round speed limit sign with your speed beside it"),
            new HudChoice(Lollipop, "Lollipop", "A board at your box: the distance on the way in, Stop while you're serviced, Go when it's done")),
        TitleRow,
        HudOption.Bool("chip", "Status tag", true, "Limiter on or off, Fueling, Service done and the like in the title row"),
        HudOption.Bool("verdict", "Speed verdict", true, "Under, on or over the limit in words"),
        HudOption.Bool("rejoin", "Rejoin tiles", true, "Where you'll rejoin, the car ahead and traffic at the exit"),
        HudOption.Bool("lane", "Lane drawing", true),
        HudOption.Bool("numbers", "Car numbers in the lane", true),
        HudOption.Bool("speedBar", "Speed scale", true, "Your speed on a bar from green to red around the limit"),
        HudOption.Bool("laneStats", "Distance tiles", true, "To box, to pit out and time in lane"),
    };

    private readonly PitLaneLearner _learner = new();
    private readonly PitFill _fill = new();
    private readonly double[] _otherPct = new double[TelemetryFrame.MaxCars];
    private readonly float[] _otherFrac = new float[TelemetryFrame.MaxCars];
    private readonly Color[] _otherColor = new Color[TelemetryFrame.MaxCars];
    private readonly string[] _otherNumber = new string[TelemetryFrame.MaxCars];
    private readonly float[] _labelRight = new float[2];
    private int _others;

    private bool _sample, _inStall, _stopActive, _limiter, _entryKnown, _exitKnown, _passedBox, _hasBox;
    private double? _toBox, _toExit, _speedKph, _limitKph, _laneTime;
    private PitServices _services;
    private double? _fuelRequest, _fuelLeft, _fuelProgress, _fuelSeconds, _repairLeft, _repairTotal, _optLeft;
    private float _boxFrac, _meFrac;
    private string _exitPos = RaceFormat.Missing, _aheadNumber = "";
    private Color _exitColor;
    private double? _aheadGap;
    private int? _traffic;
    private bool _serviced, _hadRepair;
    private int _stopTyres;
    private double? _stopFuel;

    public override bool HasContent(HudView v)
    {
        _learner.Observe(v.Frame);
        return OnLane(v.Frame);
    }

    private static bool OnLane(TelemetryFrame f) =>
        f.Status == SimStatus.Connected && f.IsOnTrack && !f.IsReplayPlaying && (f.OnPitRoad || f.PlayerSurface == TrackSurface.ApproachingPits);

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Pit box helper")) return;
        var f = v.Frame;
        _learner.Observe(f);
        string style = v.Options.Choice("style");
        bool live = OnLane(f);
        _fill.Update(live && f.InPitStall && f.PitstopActive, f.Fuel, f.PitFuel, Tank(f), f.PitRepairLeft, f.PitOptRepairLeft, f.SessionTime ?? v.Now);
        Track(f, live);
        if (!live && !(p.IsPreview || f.Simulated))
        {
            var quiet = p.Header("Pit box helper");
            p.Text("Shows on pit road", p.Small, p.P.Muted, quiet, HAlign.Center, VAlign.Center);
            return;
        }
        if (live) Gather(p, v);
        else Sample(p, style is Stop or Lollipop, p.ReducedMotion ? 0.3 : v.Now % 12.0 / 12.0);
        switch (style)
        {
            case Summary: DrawSummary(p, v); break;
            case Countdown: DrawCountdown(p, v); break;
            case Lane: DrawLane(p, v); break;
            case Limiter: DrawLimiter(p, v); break;
            case Lollipop: DrawLollipop(p, v); break;
            default: DrawStop(p, v); break;
        }
    }

    private void Track(TelemetryFrame f, bool live)
    {
        if (!live || !f.InPitStall)
        {
            _serviced = _hadRepair = false;
            _stopTyres = 0;
            _stopFuel = null;
            return;
        }
        if (!f.PitstopActive) return;
        if (!_serviced)
        {
            _stopTyres = 0;
            _stopFuel = null;
        }
        _serviced = true;
        int tyres = 0;
        foreach (var t in TyreOrder) if ((f.PitFlags & t) != 0) tyres++;
        _stopTyres = Math.Max(_stopTyres, tyres);
        if ((f.PitFlags & PitServices.Fuel) != 0 && f.PitFuel is > 0 and var fuel) _stopFuel = fuel;
        if (f.PitRepairLeft is > 0) _hadRepair = true;
    }

    private enum Service { Off, Pending, Active, Done }

    private bool ServiceDone => _inStall && !_stopActive && _serviced;

    private Service FuelState
    {
        get
        {
            if (ServiceDone) return _stopFuel is > 0 ? Service.Done : Service.Off;
            if (_fuelRequest is not > 0) return Service.Off;
            if (!_inStall || !_stopActive) return Service.Pending;
            return _fuelProgress >= 0.999 || _fill.Active && _fill.LitresLeft is 0 ? Service.Done : Service.Active;
        }
    }

    private int TyreCount
    {
        get
        {
            if (ServiceDone) return _stopTyres;
            int count = 0;
            foreach (var t in TyreOrder) if ((_services & t) != 0) count++;
            return count;
        }
    }

    private Service TyreState => TyreCount == 0 ? Service.Off : ServiceDone ? Service.Done : _inStall && _stopActive ? Service.Active : Service.Pending;

    private Service RepairState => _repairLeft is > 0 ? (_inStall && _stopActive ? Service.Active : Service.Pending) : _hadRepair ? Service.Done : Service.Off;

    private static double? Tank(TelemetryFrame f) =>
        f.Session.FuelMaxLiters is > 0 and var max ? max * (f.Session.MaxFuelPct is > 0 and var pct ? pct : 1) : null;

    private void Gather(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var s = f.Session;
        _sample = false;
        _inStall = f.InPitStall;
        _stopActive = f.PitstopActive;
        _limiter = (f.Warnings & EngineWarnings.PitLimiter) != 0;
        _speedKph = f.Speed is { } sp ? sp * 3.6 : null;
        _limitKph = s.PitSpeedLimitKph;
        _laneTime = v.Race.PitTimer;
        double? me = f.LapDistPct;
        _hasBox = s.PitBoxPct is not null;
        _toBox = PitLane.MetresTo(me, s.PitBoxPct, s.TrackLengthKm);
        _passedBox = _toBox is < -5;
        _entryKnown = _learner.EntryPct is not null;
        _exitKnown = _learner.ExitPct is not null;
        _toExit = _exitKnown ? PitLane.MetresTo(me, _learner.ExitPct, s.TrackLengthKm) : null;
        if (_toExit is < 0) _toExit = null;

        _others = 0;
        int player = f.PlayerCarIdx;
        for (int i = 0; i < TelemetryFrame.MaxCars; i++)
        {
            if (i == player || !f.CarOnPitRoad[i] || !f.CarActive(i) || f.CarLapDistPct[i] < 0) continue;
            _otherPct[_others] = f.CarLapDistPct[i];
            s.ByCar.TryGetValue(i, out var d);
            _otherColor[_others] = p.ClassColor(s, d?.ClassId ?? 0);
            _otherNumber[_others] = d is { CarNumber.Length: > 0 } ? PooledText.Concat("#", d.CarNumber) : "";
            _others++;
        }
        double center = s.PitBoxPct ?? me ?? 0;
        Span<double> extra = stackalloc double[TelemetryFrame.MaxCars + 1];
        extra[0] = me ?? -1;
        for (int i = 0; i < _others; i++) extra[i + 1] = _otherPct[i];
        var (from, length) = PitLane.Span(center, _learner.EntryPct, _learner.ExitPct, extra[..(_others + 1)]);
        _boxFrac = (float)PitLane.Place(center, from, length);
        _meFrac = me is { } m ? (float)PitLane.Place(m, from, length) : float.NaN;
        for (int i = 0; i < _others; i++) _otherFrac[i] = (float)PitLane.Place(_otherPct[i], from, length);

        _services = f.PitFlags;
        _fuelRequest = (f.PitFlags & PitServices.Fuel) != 0 ? f.PitFuel : null;
        if (_fill.Active)
        {
            _fuelLeft = _fill.LitresLeft;
            _fuelProgress = _fill.Progress;
            _fuelSeconds = _fill.SecondsLeft;
            _repairTotal = _fill.RepairTotal > 0 ? _fill.RepairTotal : null;
        }
        else
        {
            _fuelLeft = _fuelRequest;
            _fuelProgress = null;
            _fuelSeconds = null;
            _repairTotal = null;
        }
        _repairLeft = f.PitRepairLeft is > 0 and var r ? r : null;
        _optLeft = f.PitOptRepairLeft is > 0 and var o ? o : null;

        var x = v.Race.PitExit;
        if (x is { Valid: true })
        {
            _exitPos = PooledText.Number("P", x.ProjectedClassPos);
            if (!x.Calibrated) _exitPos = RaceFormat.About(_exitPos);
            _exitColor = x.Unreliable ? p.P.Faint : p.P.Heading;
            _aheadGap = x.Ahead?.Gap;
            _aheadNumber = x.Ahead is { } a && s.ByCar.TryGetValue(a.CarIdx, out var ad) && ad.CarNumber.Length > 0 ? PooledText.Concat("#", ad.CarNumber) : "";
            _traffic = x.Traffic.Count;
        }
        else
        {
            _exitPos = RaceFormat.Missing;
            _exitColor = p.P.Faint;
            _aheadGap = null;
            _aheadNumber = "";
            _traffic = null;
        }
    }

    private void Sample(HudPainter p, bool stall, double t)
    {
        _sample = true;
        _inStall = _stopActive = stall;
        _limiter = true;
        double run = stall ? 0 : t;
        double toBox = 150 - run * 260;
        _speedKph = stall ? 0 : 56 + 3.5 * Math.Sin(t * Math.Tau * 3);
        _limitKph = 60;
        _laneTime = stall ? 8 + t * 12 : 3 + t * 9;
        _hasBox = _entryKnown = _exitKnown = true;
        _passedBox = !stall && toBox < 0;
        _toBox = stall ? 0 : Math.Max(0, toBox);
        _toExit = stall ? 228 : 380 - run * 260;
        _boxFrac = 0.62f;
        _meFrac = stall ? 0.62f : (float)(0.2 + run * 0.7);
        _others = 2;
        _otherFrac[0] = 0.18f;
        _otherColor[0] = p.P.Attack;
        _otherNumber[0] = "#22";
        _otherFrac[1] = 0.84f;
        _otherColor[1] = p.P.Slate;
        _otherNumber[1] = "#7";
        _services = PitServices.Fuel | Tyres;
        _fuelRequest = 30;
        _fuelLeft = stall ? 30 * (1 - t) : 30;
        _fuelProgress = stall ? t : null;
        _fuelSeconds = stall ? 12.0 * (1 - t) : null;
        _repairLeft = _repairTotal = _optLeft = null;
        _exitPos = RaceFormat.About("P8");
        _exitColor = p.P.Heading;
        _aheadGap = 1.9;
        _aheadNumber = "#22";
        _traffic = 0;
    }

    private static string Seconds(double s) => PooledText.Number("", s, "0.0", Inv, SecondsUnit);

    private static string Whole(double value) => PooledText.Number("", value, "0", CultureInfo.CurrentCulture);

    private static (string Number, string Unit) Distance(double metres, HudUnits u) =>
        u == HudUnits.Imperial ? (Whole(Math.Max(0, metres) * 3.28084), Units.Ft) : (Whole(Math.Max(0, metres)), Units.M);

    private double? ServiceLeft => _inStall ? Max(_fuelSeconds, _repairLeft) : null;

    private static double? Max(double? a, double? b) => a is { } x ? b is { } y ? Math.Max(x, y) : x : b;

    private string ServiceLabel => ServiceDone ? "Service" : ServiceLeft is not null ? "Ready in" : _stopActive ? "In service" : "Waiting";

    private string SpeedText(HudView v) => _speedKph is { } s ? Whole(RaceFormat.SpeedValue(s / 3.6, v.SpeedUnits)) : RaceFormat.Missing;

    private string LimitText(HudView v) => _limitKph is { } l ? Whole(RaceFormat.SpeedValue(l / 3.6, v.SpeedUnits)) : RaceFormat.Missing;

    private (string Number, string Unit, string Label) Target(HudView v)
    {
        if (_inStall)
            return ServiceDone ? ("Done", "", ServiceLabel) : ServiceLeft is { } left ? (PooledText.Number("", left, "0.0", Inv), Units.S, ServiceLabel) : (RaceFormat.Missing, "", ServiceLabel);
        if (_toBox is { } box && !_passedBox && _hasBox)
        {
            var (n, u) = Distance(box, v.Units);
            return (n, u, "To box");
        }
        if (_toExit is { } exit)
        {
            var (n, u) = Distance(exit, v.Units);
            return (n, u, "To pit out");
        }
        return _laneTime is { } t ? (PooledText.Number("", t, "0.0", Inv), Units.S, "In lane") : (RaceFormat.Missing, "", "To box");
    }

    private string Phase => _inStall ? "In your box" : _passedBox ? "Pit exit" : "Pit lane";

    private void HeaderChip(HudPainter p, HudView v)
    {
        if (!v.Options.Bool("chip")) return;
        if (_inStall)
        {
            if (ServiceDone) CarPanelKit.Pill(p, "Service done", p.P.Good, p.P.GoodText);
            else if (_repairLeft is > 0 && _stopActive) CarPanelKit.Pill(p, "Repairing", p.P.Warn, p.P.WarnText);
            else if (_fill.Rising || _sample && _fuelSeconds is > 0) CarPanelKit.Pill(p, "Fueling", p.P.Warn, p.P.WarnText);
            else if (_stopActive) CarPanelKit.Pill(p, "In service", p.P.Warn, p.P.WarnText);
            else CarPanelKit.Pill(p, "Waiting", p.P.LineStrong, p.P.Text);
        }
        else if (_limiter) CarPanelKit.Pill(p, "Limiter on", p.P.Good, p.P.GoodText);
        else CarPanelKit.Pill(p, "Limiter off", p.P.Warn, p.P.WarnText);
    }

    private (string Text, string Right, Color Tone, Color Ink) Verdict(HudPainter p, HudView v)
    {
        if (_inStall)
            return ServiceDone
                ? ("Service done", _laneTime is { } t ? PooledText.Concat("Lane ", Seconds(t)) : "", p.P.Good, p.P.GoodText)
                : ("Stopped in your box", "Hold the brake", p.P.Good, p.P.GoodText);
        if (_speedKph is { } s && _limitKph is { } l)
        {
            double diff = RaceFormat.SpeedValue(Math.Abs(l - s) / 3.6, v.SpeedUnits);
            string by = PooledText.Concat(Whole(diff), PooledText.Concat(" ", RaceFormat.SpeedUnit(v.SpeedUnits)), s > l ? " over" : " under");
            return PitLane.State(s, l) switch
            {
                SpeedState.Over => ("Over the limit: slow down", by, p.P.Danger, p.P.DangerText),
                SpeedState.Near => ("Right on the limit", by, p.P.Warn, p.P.WarnText),
                _ => ("Under the limit", by, p.P.Good, p.P.GoodText),
            };
        }
        return ("Pit lane", "", p.P.LineStrong, p.P.Muted);
    }

    private void DrawVerdict(HudPainter p, HudView v, RectangleF r)
    {
        var (text, right, tone, ink) = Verdict(p, v);
        CarPanelKit.Verdict(p, r, text, right, tone, ink);
    }

    private Color SpeedTone(HudPainter p) => _speedKph is { } s && _limitKph is { } l
        ? PitLane.State(s, l) switch { SpeedState.Over => p.P.DangerText, SpeedState.Near => p.P.WarnText, _ => p.P.Heading }
        : p.P.Heading;

    private bool OverLimit => _speedKph is { } s && _limitKph is { } l && PitLane.State(s, l) == SpeedState.Over && !_inStall;

    private Color BlinkingSpeedTone(HudPainter p, HudView v, Color calm) =>
        !OverLimit ? calm : !p.NoFlash && (long)Math.Floor(v.Now * 4) % 2 == 1 ? p.P.Heading : p.P.DangerText;

    private string SpeedNow(HudView v) => _inStall ? "0" : SpeedText(v);

    private static string HeroLabel(string label) => label == "To box" ? "To your box" : label;

    private void Tiles(HudPainter p, HudView v, RectangleF row, string group, string[] ids, string rejoinLabel)
    {
        float d = p.Density;
        Span<RectangleF> cells = stackalloc RectangleF[3];
        p.Arrange(v, group, row, true, 6 * d, ids, stackalloc float[] { 0, 0, 0 }, cells);
        CarPanelKit.Stat(p, cells[0], _exitPos, rejoinLabel, _exitColor);
        string aheadLabel = _aheadNumber.Length > 0 ? PooledText.Concat("Behind ", _aheadNumber) : "Car ahead";
        CarPanelKit.Stat(p, cells[1], _aheadGap is { } g ? Seconds(g) : RaceFormat.Missing, aheadLabel, _aheadGap is null ? p.P.Faint : p.P.Attack);
        string traffic = _traffic is not { } n ? RaceFormat.Missing : n == 0 ? "Clear" : RaceFormat.Count(n, "car");
        CarPanelKit.Stat(p, cells[2], traffic, "Traffic at exit", _traffic is null ? p.P.Faint : _traffic == 0 ? p.P.GoodText : p.P.WarnText);
    }

    private void DrawSummary(HudPainter p, HudView v)
    {
        float d = p.Density, gap = 8 * d;
        var area = p.Header(Phase);
        HeaderChip(p, v);
        const float px = 46f, side = 28f;
        float heroH = CarPanelKit.HeroHeight(p, px), verdictH = CarPanelKit.VerdictHeight(p), tileH = CarPanelKit.StatHeight(p);
        p.NeedBelow(area, heroH + (v.Options.Bool("verdict") ? gap + verdictH : 0) + (v.Options.Bool("rejoin") ? gap + tileH : 0));
        Span<float> sizes = stackalloc float[] { heroH, v.Options.Bool("verdict") ? verdictH : -1, v.Options.Bool("rejoin") ? tileH : -1 };
        var order = v.Options.Arranged("pitbox.summary", SummaryParts);
        float at = area.Y;
        for (int k = 0; k < order.Count; k++)
        {
            int i = order[k];
            if (sizes[i] < 0) continue;
            if (i != 0 && at + sizes[i] > area.Bottom + 1) { sizes[i] = -1; continue; }
            at += sizes[i] + gap;
        }
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "pitbox.summary", area, false, gap, SummaryParts, sizes, parts);
        var hero = new RectangleF(area.X + 2 * d, parts[0].Y, area.Width - 4 * d, heroH);
        Span<RectangleF> halves = stackalloc RectangleF[2];
        p.Arrange(v, "pitbox.summary.hero", hero, true, gap, SummaryHero, stackalloc float[] { 0, 0 }, halves);
        bool targetLeft = halves[0].X <= halves[1].X;
        var (num, unit, label) = Target(v);
        CarPanelKit.Hero(p, new RectangleF(halves[0].X, hero.Y, halves[0].Width, heroH), num, unit, HeroLabel(label), ServiceDone ? p.P.GoodText : p.P.Heading, px, targetLeft ? HAlign.Left : HAlign.Right);
        float sideH = CarPanelKit.HeroHeight(p, side);
        string speedLabel = PooledText.Concat(RaceFormat.SpeedUnit(v.SpeedUnits), " · ", PooledText.Concat("Limit ", LimitText(v)));
        CarPanelKit.Hero(p, new RectangleF(halves[1].X, hero.Bottom - sideH, halves[1].Width, sideH), SpeedNow(v), "", speedLabel,
            BlinkingSpeedTone(p, v, HudPalette.Mix(p.P.Heading, p.P.Muted, 0.3)), side, targetLeft ? HAlign.Right : HAlign.Left);
        if (sizes[1] >= 0) DrawVerdict(p, v, new RectangleF(area.X, parts[1].Y, area.Width, verdictH));
        if (sizes[2] >= 0) Tiles(p, v, new RectangleF(area.X, parts[2].Y, area.Width, tileH), "pitbox.summary.tiles", SummaryTiles, "Rejoin");
    }

    private static void BigTile(HudPainter p, RectangleF r, string number, string label, Color color, float px)
    {
        float d = p.Density;
        p.Tile(r);
        float nh = p.DisplaySize("0", px).Height, lh = p.LineHeight(p.Label);
        float nw = p.DisplaySize(number, px).Width;
        if (nw > r.Width - 10 * d && nw > 0) px *= (r.Width - 10 * d) / nw;
        nh = p.DisplaySize("0", px).Height;
        float top = r.Y + (r.Height - nh - 6 * d - lh) / 2;
        p.Display(number, px, color, new RectangleF(r.X, top, r.Width, nh), HAlign.Center, VAlign.Bottom);
        p.Text(p.LabelText(label), p.Label, p.LabelColor, new RectangleF(r.X + 4 * d, top + nh + 6 * d, r.Width - 8 * d, lh), HAlign.Center, VAlign.Center);
    }

    private static string TileLabel(string label, string unit)
    {
        bool feet = unit == Units.Ft, metres = unit == Units.M;
        if (feet || metres) return label == "To box" ? feet ? "Feet to box" : "Meters to box" : feet ? "Feet to pit out" : "Meters to pit out";
        return label == "Ready in" ? "Seconds to go" : label;
    }

    private void DrawCountdown(HudPainter p, HudView v)
    {
        float d = p.Density, gap = 8 * d;
        var area = p.Header(Phase);
        HeaderChip(p, v);
        const float px = 28f;
        float tileH = Math.Min(p.DisplaySize("0", px).Height + 6 * d + p.LineHeight(p.Label) + 16 * d, area.Height);
        float laneH = LaneHeight(p), footH = CarPanelKit.VerdictHeight(p);
        p.NeedBelow(area, tileH + (v.Options.Bool("lane") ? gap + laneH : 0) + (v.Options.Bool("verdict") ? gap + footH : 0));
        float laneTop = area.Y + tileH + gap;
        bool lane = v.Options.Bool("lane") && laneTop + laneH <= area.Bottom + 1;
        float footTop = lane ? laneTop + laneH + gap : laneTop;
        bool foot = v.Options.Bool("verdict") && footTop + footH <= area.Bottom + 1;
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "pitbox.countdown", area, false, gap, CountdownParts, stackalloc float[] { tileH, lane ? laneH : -1, foot ? footH : -1 }, parts);
        var row = new RectangleF(parts[0].X, parts[0].Y, parts[0].Width, tileH);
        Span<RectangleF> cells = stackalloc RectangleF[3];
        p.Arrange(v, "pitbox.countdown.tiles", row, true, 6 * d, CountdownTiles, stackalloc float[] { 0, 0, 0 }, cells);
        var (num, unit, label) = Target(v);
        bool distance = unit == Units.M || unit == Units.Ft;
        BigTile(p, cells[0], distance || unit.Length == 0 ? num : PooledText.Concat(num, unit), TileLabel(label, unit), ServiceDone ? p.P.GoodText : p.P.Heading, px);
        string speedUnit = RaceFormat.SpeedUnit(v.SpeedUnits);
        BigTile(p, cells[1], SpeedNow(v), PooledText.Concat("Your ", speedUnit), BlinkingSpeedTone(p, v, SpeedTone(p)), px);
        BigTile(p, cells[2], LimitText(v), PooledText.Concat("Limit ", speedUnit), p.P.Heading, px);
        if (lane) LaneDrawing(p, new RectangleF(parts[1].X, parts[1].Y, parts[1].Width, laneH), v.Options.Bool("numbers"));
        if (foot) DrawVerdict(p, v, new RectangleF(parts[2].X, parts[2].Y, parts[2].Width, footH));
    }

    private static float LaneHeight(HudPainter p) => p.LineHeight(p.Label) * 2 + 50 * p.Density;

    private void LaneDrawing(HudPainter p, RectangleF r, bool numbers)
    {
        float d = p.Density;
        var label = p.Label;
        float lh = p.LineHeight(label);
        float x0 = r.X + 8 * d, x1 = r.Right - 8 * d;
        float cy = r.Y + lh + 2 * d + 14 * d + 6 * d + 9 * d;
        float X(float frac) => x0 + Math.Clamp(frac, -0.02f, 1.02f) * (x1 - x0);
        float round = p.Look.Corner > 0 ? 9 * d : 0;
        var track = new RectangleF(x0, cy - 9 * d, x1 - x0, 18 * d);
        p.Fill(track, HudPalette.Alpha(p.P.Text, 18), round);
        if (!float.IsNaN(_meFrac))
        {
            float mx = X(_meFrac);
            if (mx - x0 > 4 * d) p.Gradient(new RectangleF(x0, track.Y, mx - x0, track.Height), HudPalette.Alpha(p.P.Accent, 0), HudPalette.Alpha(p.P.Accent, 150), round);
        }
        var end = HudPalette.Alpha(p.P.Text, 140);
        DashedEnd(p, x0 + d, cy - 16 * d, cy + 16 * d, _entryKnown ? end : p.P.Faint);
        DashedEnd(p, x1 - d, cy - 16 * d, cy + 16 * d, _exitKnown ? end : p.P.Faint);
        float ly = r.Bottom - lh;
        string pin = p.LabelText("Pit in"), pout = p.LabelText("Pit out");
        float pw = p.Measure(pin, label) + 2, ow = p.Measure(pout, label) + 2;
        p.Text(pin, label, _entryKnown ? p.P.Muted : p.P.Faint, new RectangleF(x0 - 2 * d, ly, pw, lh), HAlign.Left, VAlign.Center, false);
        p.Text(pout, label, _exitKnown ? p.P.Muted : p.P.Faint, new RectangleF(x1 + 2 * d - ow, ly, ow, lh), HAlign.Left, VAlign.Center, false);

        if (_hasBox)
        {
            float bx = X(_boxFrac);
            var box = new RectangleF(bx - 9 * d, r.Y + lh + 2 * d, 18 * d, 14 * d);
            if (p.P.Dark && !p.ReducedGlow) p.Outline(box.Inflated(1.5f * d, 1.5f * d), HudPalette.Alpha(p.P.Accent, _inStall ? 110 : 60), 2 * d, p.CornerRadius(2));
            p.Outline(box, p.P.AccentText, 2 * d, p.CornerRadius(2));
            string boxText = p.LabelText("Your box");
            float bw = p.Measure(boxText, label) + 2;
            p.Text(boxText, label, p.P.AccentText, new RectangleF(Math.Clamp(bx - bw / 2, r.X, r.Right - bw), r.Y, bw, lh), HAlign.Left, VAlign.Center, false);
        }

        var numFont = p.Font(11f, true);
        float nh = p.LineHeight(numFont);
        _labelRight[0] = float.NegativeInfinity;
        for (int i = 0; i < _others; i++)
        {
            float f = _otherFrac[i];
            if (f is < -0.02f or > 1.02f) continue;
            float ox = X(f);
            p.Dot(ox, cy, 5 * d, _otherColor[i]);
            string n = _otherNumber[i];
            if (!numbers || n.Length == 0) continue;
            float nw = p.Measure(n, numFont) + 2, nx = ox - nw / 2;
            if (nx > _labelRight[0] + 4 * d && nx > x0 + pw && nx + nw < x1 - ow)
            {
                p.Text(n, numFont, _otherColor[i], new RectangleF(nx, cy + 10 * d, nw, nh), HAlign.Left, VAlign.Top, false);
                _labelRight[0] = nx + nw;
            }
        }
        if (!float.IsNaN(_meFrac))
        {
            float mx = X(_meFrac);
            if (p.P.Dark && !p.ReducedGlow) p.Dot(mx, cy, 12 * d, HudPalette.Alpha(p.P.Accent, 55));
            p.Dot(mx, cy, 8 * d, p.P.Accent);
            p.G.DrawEllipse(p.Pen(Color.White, 2 * d), mx - 8 * d, cy - 8 * d, 16 * d, 16 * d);
        }
    }

    private static void DashedEnd(HudPainter p, float x, float top, float bottom, Color c)
    {
        float d = p.Density, dash = 3 * d;
        for (float y = top; y < bottom; y += dash * 2)
            p.Fill(new RectangleF(x - d, y, 2 * d, Math.Min(dash, bottom - y)), c);
    }

    private void DrawLane(HudPainter p, HudView v)
    {
        float d = p.Density, gap = 8 * d;
        var area = p.Header(Phase);
        HeaderChip(p, v);
        float laneH = LaneHeight(p) + 6 * d, scaleH = SpeedBarHeight(p), tileH = CarPanelKit.StatHeight(p);
        p.NeedBelow(area, laneH + (v.Options.Bool("speedBar") ? gap + scaleH : 0) + (v.Options.Bool("laneStats") ? gap + tileH : 0));
        float laneBox = Math.Min(laneH, area.Height);
        float y = area.Y + laneBox + gap;
        bool scale = v.Options.Bool("speedBar") && area.Bottom - y >= scaleH;
        if (scale) y += scaleH + gap;
        bool stats = v.Options.Bool("laneStats") && y + tileH <= area.Bottom + 1;
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "pitbox.lane", area, false, gap, LaneParts, stackalloc float[] { laneBox, scale ? scaleH : -1, stats ? tileH : -1 }, parts);
        LaneDrawing(p, new RectangleF(parts[0].X, parts[0].Y + 6 * d, parts[0].Width, laneBox - 6 * d), v.Options.Bool("numbers"));
        if (scale) SpeedBar(p, v, new RectangleF(parts[1].X, parts[1].Y, parts[1].Width, scaleH));
        if (!stats) return;
        Span<RectangleF> cells = stackalloc RectangleF[3];
        p.Arrange(v, "pitbox.lane.stats", new RectangleF(parts[2].X, parts[2].Y, parts[2].Width, tileH), true, 6 * d, LaneStats, stackalloc float[] { 0, 0, 0 }, cells);
        CarPanelKit.Stat(p, cells[0], DistanceText(_hasBox && !_passedBox && !_inStall ? _toBox : null, v), "To box");
        CarPanelKit.Stat(p, cells[1], DistanceText(_toExit, v), "To pit out");
        CarPanelKit.Stat(p, cells[2], _laneTime is { } t ? Seconds(t) : RaceFormat.Missing, "Time in lane");
    }

    private static string DistanceText(double? metres, HudView v) =>
        metres is { } m ? RaceFormat.Distance(Math.Max(0, m), v.Units) : RaceFormat.Missing;

    private static float SpeedBarHeight(HudPainter p) => p.LineHeight(p.Font(17f, true)) + 4 * p.Density + 18 * p.Density;

    private void SpeedBar(HudPainter p, HudView v, RectangleF r)
    {
        float d = p.Density;
        var font = p.Font(17f, true);
        float rowH = p.LineHeight(font), lh = p.LineHeight(p.Label);
        p.Text(p.LabelText("Speed"), p.Label, p.LabelColor, new RectangleF(r.X, r.Y, r.Width * 0.4f, rowH), HAlign.Left, VAlign.Bottom, false);
        string limit = p.LabelText(PooledText.Concat("Limit ", LimitText(v)));
        float limW = p.Measure(limit, p.Label) + 2;
        p.Text(limit, p.Label, p.P.Muted, new RectangleF(r.Right - limW, r.Y, limW, rowH), HAlign.Right, VAlign.Bottom, false);
        string speed = PooledText.Concat(SpeedNow(v), " ", RaceFormat.SpeedUnit(v.SpeedUnits));
        p.Number(speed, font, SpeedTone(p), new RectangleF(r.X, r.Y, r.Width - limW - 8 * d, rowH), HAlign.Right, VAlign.Bottom);
        if (_limitKph is not { } lim) return;
        double lo = lim * 0.5, hi = lim * 1.25, near = lim - PitLane.NearLimitKph * 2.5;
        float barY = r.Y + rowH + 6 * d, barH = 10 * d, x0 = r.X, x1 = r.Right;
        float X(double kph) => x0 + (float)Math.Clamp((kph - lo) / (hi - lo), 0, 1) * (x1 - x0);
        p.Fill(RectangleF.FromLTRB(x0, barY, X(near), barY + barH), HudPalette.Alpha(p.P.Good, 110));
        p.Fill(RectangleF.FromLTRB(X(near), barY, X(lim), barY + barH), HudPalette.Alpha(p.P.Warn, 120));
        p.Fill(RectangleF.FromLTRB(X(lim), barY, x1, barY + barH), HudPalette.Alpha(p.P.Danger, 130));
        float lx = X(lim);
        p.Fill(new RectangleF(lx - d, barY - 4 * d, 2 * d, barH + 8 * d), p.P.Heading);
        double? at = _inStall ? 0 : _speedKph;
        if (at is not { } s) return;
        var knob = new RectangleF(X(s) - 3 * d, barY - 3 * d, 6 * d, barH + 6 * d);
        p.Glow(knob, Color.White, 3 * d);
        p.Fill(knob, Color.White, p.Look.Corner > 0 ? 3 * d : 0);
    }

    private void DrawStop(HudPainter p, HudView v)
    {
        float d = p.Density, gap = 8 * d;
        var area = p.Header(Phase);
        HeaderChip(p, v);
        float baseTile = CarPanelKit.StatHeight(p), ringBase = 110 * d;
        p.NeedBelow(area, ringBase + (v.Options.Bool("rejoin") ? gap + baseTile : 0));
        bool tiles = v.Options.Bool("rejoin") && area.Height >= 70 * d + gap + baseTile;
        float spare = Math.Max(0, area.Height - ringBase - gap - baseTile);
        float ringCap = Math.Min(ringBase + spare * 0.6f, area.Width * 0.36f);
        float tileH = tiles ? Math.Clamp(area.Height - gap - Math.Min(ringCap, area.Height - gap - baseTile), baseTile, baseTile * 1.3f) : 0;
        float topH = Math.Max(0, area.Height - (tiles ? gap + tileH : 0));
        float ring = Math.Max(0, Math.Min(ringCap, topH));
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "pitbox.stop", area, false, gap, StopParts, stackalloc float[] { topH, tiles ? tileH : -1 }, parts);
        var top = new RectangleF(parts[0].X, parts[0].Y, parts[0].Width, topH);
        Span<RectangleF> sides = stackalloc RectangleF[2];
        p.Arrange(v, "pitbox.stop.progress", top, true, 12 * d, StopProgress, stackalloc float[] { ring, 0 }, sides);
        var dial = new RectangleF(sides[0].X, top.Y + (topH - ring) / 2, ring, ring);
        var (num, unit, label) = Target(v);
        double fraction;
        Color ringColor = p.P.Accent, numColor = p.P.Heading;
        if (ServiceDone)
        {
            fraction = 1;
            ringColor = p.P.Good;
            numColor = p.P.GoodText;
        }
        else if (_inStall)
        {
            bool repairs = _repairLeft is { } rl && (_fuelSeconds is not { } fs || rl > fs);
            fraction = repairs ? _repairTotal is > 0 and var total ? _repairLeft!.Value / total : 1
                : _fuelProgress is { } prog ? 1 - prog : 0;
            if (repairs) ringColor = p.P.Warn;
        }
        else
        {
            fraction = _hasBox && !_passedBox && !float.IsNaN(_meFrac) && _boxFrac > 0.01f ? Math.Clamp(_meFrac / _boxFrac, 0, 1) : 0;
            ringColor = p.P.Good;
        }
        Dial(p, dial, fraction, ringColor, num, unit, HeroLabel(label), numColor);
        DrawServices(p, v, new RectangleF(sides[1].X, top.Y, sides[1].Width, topH));
        if (tiles) Tiles(p, v, new RectangleF(parts[1].X, parts[1].Y, parts[1].Width, tileH), "pitbox.stop.stats", StopStats, "Rejoin in class");
    }

    private static void Dial(HudPainter p, RectangleF box, double fraction, Color color, string number, string unit, string label, Color valueColor)
    {
        float d = p.Density, size = Math.Min(box.Width, box.Height), stroke = Math.Max(5 * d, size * 0.085f);
        var ring = new RectangleF(box.X + (box.Width - size) / 2 + stroke, box.Y + (box.Height - size) / 2 + stroke, size - stroke * 2, size - stroke * 2);
        p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Text, 22), stroke), ring);
        double f = Math.Clamp(fraction, 0, 1);
        if (f > 0.002)
        {
            float sweep = (float)(360 * f);
            if (p.P.Dark && !p.ReducedGlow)
            {
                p.G.DrawArc(p.Pen(HudPalette.Alpha(color, 30), stroke + 6 * d), ring, -90, sweep);
                p.G.DrawArc(p.Pen(HudPalette.Alpha(color, 55), stroke + 3 * d), ring, -90, sweep);
            }
            p.G.DrawArc(p.Pen(color, stroke), ring, -90, sweep);
        }
        var inner = ring.Inflated(-stroke, 0);
        float px = Math.Clamp(size * 0.24f / d, 14f, 32f);
        var unitFont = p.SmallBold;
        float uw = unit.Length > 0 ? p.Measure(unit, unitFont) + 2 * d : 0;
        float vw = p.DisplaySize(number, px).Width;
        if (vw + uw > inner.Width && vw > 0) px *= Math.Max(0.5f, (inner.Width - uw) / vw);
        var size0 = p.DisplaySize("0", px);
        vw = p.DisplaySize(number, px).Width;
        string caps = p.LabelText(label);
        float lh = p.LineHeight(p.Label);
        bool labelled = p.Measure(caps, p.Label) <= inner.Width + 4 * d;
        float stack = size0.Height + (labelled ? 5 * d + lh : 0), top = ring.Y + ring.Height / 2 - stack / 2;
        float x = inner.X + (inner.Width - vw - uw) / 2;
        p.Display(number, px, valueColor, new RectangleF(x, top, vw + 1, size0.Height), HAlign.Left, VAlign.Bottom);
        if (uw > 0) p.Text(unit, unitFont, HudPalette.Mix(valueColor, p.P.Muted, 0.35), new RectangleF(x + vw + 2 * d, top + size0.Height - p.Ascent(unitFont), uw, p.LineHeight(unitFont)), HAlign.Left, VAlign.Top, false);
        if (labelled) p.Text(caps, p.Label, p.LabelColor, new RectangleF(inner.X - 2 * d, top + size0.Height + 5 * d, inner.Width + 4 * d, lh), HAlign.Center, VAlign.Center, false);
    }

    private void DrawServices(HudPainter p, HudView v, RectangleF r)
    {
        float d = p.Density;
        var font = p.Bold;
        int shown = Math.Clamp((int)(r.Height / (p.LineHeight(font) * 0.9f)), 0, 3);
        if (shown == 0 || r.Width < 120 * d) return;
        float rowH = Math.Min(30 * d, r.Height / shown);
        float glyphR = 5.5f * d, lead = glyphR * 2 + 10 * d;
        float nameW = lead + Math.Max(p.Measure("Repair", font), p.Measure("Tires", font)) + 6 * d;
        var valueFont = p.Font(15f, true);
        float valueW = Math.Max(56 * d, p.Measure("+00.0", valueFont) + p.Measure(Units.Gal, p.SmallBold) + 4), gap = 8 * d;
        float midX = r.X + nameW + gap, midW = Math.Max(0, r.Width - nameW - valueW - gap * 2);
        bool middle = midW >= 40 * d;
        float y = r.Y + (r.Height - rowH * shown) / 2;
        var valueBox = new RectangleF(r.Right - valueW, 0, valueW, rowH);

        var fuel = FuelState;
        Lead(p, "Fuel", fuel, r.X, y, rowH, nameW, glyphR);
        if (fuel == Service.Off) Quiet(p, "No fuel", midX, midW, valueW, new RectangleF(r.X, y, r.Width, rowH));
        else
        {
            if (middle) p.Bar(new RectangleF(midX, y + rowH / 2 - 3 * d, midW, 6 * d), fuel == Service.Done ? 1 : _fuelProgress ?? 0, fuel == Service.Done ? p.P.Good : p.P.Warn);
            valueBox.Y = y;
            if (fuel == Service.Done) p.Text("Done", valueFont, p.P.GoodText, valueBox, HAlign.Right, VAlign.Center, false);
            else
            {
                double left = _fuelLeft ?? _fuelRequest ?? 0;
                string text = PooledText.Number("+", RaceFormat.FuelValue(left, v.FuelUnits), "0.0", Inv, PooledText.Concat(" ", RaceFormat.FuelUnit(v.FuelUnits)));
                p.Number(text, valueFont, fuel == Service.Active ? p.P.Heading : p.P.Text, valueBox, HAlign.Right, VAlign.Center);
            }
        }
        y += rowH;
        if (shown < 2) return;

        var tyres = TyreState;
        int count = TyreCount;
        Lead(p, "Tires", tyres, r.X, y, rowH, nameW, glyphR);
        if (tyres == Service.Off) Quiet(p, "No change", midX, midW, valueW, new RectangleF(r.X, y, r.Width, rowH));
        else
        {
            bool flagged = (_services & Tyres) != 0;
            float cg = 3 * d, cw = Math.Max(2, (midW - cg * 3) / 4);
            for (int i = 0; i < 4 && middle; i++)
            {
                bool on = flagged ? (_services & TyreOrder[i]) != 0 : i < count;
                var cell = new RectangleF(midX + i * (cw + cg), y + rowH / 2 - 4 * d, cw, 8 * d);
                if (!on) p.Fill(cell, HudPalette.Alpha(p.P.Text, 22), p.CornerRadius(2));
                else if (tyres == Service.Pending) p.Outline(cell, p.P.Warn, 1.5f * d, p.CornerRadius(2));
                else
                {
                    var c = tyres == Service.Done ? p.P.Good : p.P.Warn;
                    p.Glow(cell, c, p.CornerRadius(2));
                    p.Fill(cell, c, p.CornerRadius(2));
                }
            }
            valueBox.Y = y;
            if (tyres == Service.Done) p.Text("Done", valueFont, p.P.GoodText, valueBox, HAlign.Right, VAlign.Center, false);
            else p.Text(PooledText.Number("", count, " new"), valueFont, tyres == Service.Active ? p.P.Heading : p.P.Text, valueBox, HAlign.Right, VAlign.Center, false);
        }
        y += rowH;
        if (shown < 3) return;

        var repair = RepairState;
        var repairRow = new RectangleF(r.X, y, r.Width, rowH);
        Lead(p, "Repair", repair, r.X, y, rowH, nameW, glyphR);
        valueBox.Y = y;
        if (repair == Service.Done)
        {
            if (middle) p.Bar(new RectangleF(midX, y + rowH / 2 - 3 * d, midW, 6 * d), 1, p.P.Good);
            p.Text("Done", valueFont, p.P.GoodText, valueBox, HAlign.Right, VAlign.Center, false);
        }
        else if (_repairLeft is { } rep)
        {
            double done = repair == Service.Active && _repairTotal is > 0 and var total ? 1 - rep / total : 0;
            if (middle) p.Bar(new RectangleF(midX, y + rowH / 2 - 3 * d, midW, 6 * d), done, p.P.Warn);
            p.Number(Seconds(rep), valueFont, repair == Service.Active ? p.P.WarnText : p.P.Text, valueBox, HAlign.Right, VAlign.Center);
        }
        else if (_optLeft is { } opt)
        {
            if (middle) p.Text(PooledText.Concat("Optional ", Seconds(opt)), p.Small, p.P.Muted, new RectangleF(midX, y, midW, rowH), HAlign.Left, VAlign.Center);
            p.Text(RaceFormat.Missing, valueFont, p.P.Faint, valueBox, HAlign.Right, VAlign.Center, false);
        }
        else Quiet(p, (_services & PitServices.FastRepair) != 0 ? "Fast repair set" : "None needed", midX, midW, valueW, repairRow);
    }

    private void NarrowVerdict(HudPainter p, HudView v, RectangleF r)
    {
        var (text, right, tone, ink) = Verdict(p, v);
        bool both = p.Measure(text, p.SmallBold) + p.Measure(right, p.Bold) + 30 * p.Density <= r.Width;
        CarPanelKit.Verdict(p, r, text, both ? right : "", tone, ink);
    }

    private static readonly string[] LimiterParts = { "sign", "speed" };
    private static readonly string[] LollipopParts = { "board", "info" };

    private void DrawLimiter(HudPainter p, HudView v)
    {
        float d = p.Density, gap = 14 * d;
        var area = p.Header(Phase);
        HeaderChip(p, v);
        p.NeedBelow(area, 104 * d);
        float size = Math.Min(area.Height, area.Width * 0.42f);
        Span<RectangleF> cells = stackalloc RectangleF[2];
        p.Arrange(v, "pitbox.limiter", area, true, gap, LimiterParts, stackalloc float[] { size, 0 }, cells);
        var sign = new RectangleF(cells[0].X, area.Y + (area.Height - size) / 2, size, size);
        float cx = sign.X + size / 2, cy = sign.Y + size / 2, r = size / 2 - d;
        bool over = _speedKph is { } sp && _limitKph is { } lk && PitLane.State(sp, lk) == SpeedState.Over && !_inStall;
        bool flash = over && !p.NoFlash && (long)Math.Floor(v.Now * 4) % 2 == 0;
        if (p.P.Dark && !p.ReducedGlow) p.Dot(cx, cy, r + 4 * d, HudPalette.Alpha(p.P.Danger, over ? 90 : 40));
        p.Dot(cx, cy, r, flash ? HudPalette.Mix(p.P.Danger, Color.White, 0.25) : p.P.Danger);
        var face = p.P.Night ? p.P.Bg : HudPalette.FlagWhite;
        p.Dot(cx, cy, r * 0.78f, face);
        string limit = LimitText(v);
        var ink = p.P.Night ? p.P.Heading : HudPalette.On(face);
        float px = Math.Clamp(size * 0.36f / d, 12f, 60f);
        var ls = p.DisplaySize(limit, px);
        if (ls.Width > r * 1.3f && ls.Width > 0) px *= r * 1.3f / ls.Width;
        p.Display(limit, px, ink, new RectangleF(cx - r, cy - r, r * 2, r * 2), HAlign.Center, VAlign.Center);
        var col = cells[1];
        if (col.Width < 60 * d) return;
        float heroH = CarPanelKit.HeroHeight(p, 40f), verdictH = CarPanelKit.VerdictHeight(p);
        bool verdict = v.Options.Bool("verdict") && col.Height >= heroH + verdictH + 8 * d;
        float top = col.Y + Math.Max(0, (col.Height - heroH - (verdict ? verdictH + 8 * d : 0)) / 2);
        if (_inStall)
        {
            var (num, unit, label) = Target(v);
            CarPanelKit.Hero(p, new RectangleF(col.X, top, col.Width, heroH), num, unit, HeroLabel(label), ServiceDone ? p.P.GoodText : p.P.Heading, 40f, HAlign.Left);
        }
        else CarPanelKit.Hero(p, new RectangleF(col.X, top, col.Width, heroH), SpeedNow(v), RaceFormat.SpeedUnit(v.SpeedUnits), "Your speed", SpeedTone(p), 40f, HAlign.Left);
        if (verdict) NarrowVerdict(p, v, new RectangleF(col.X, top + heroH + 8 * d, col.Width, verdictH));
    }

    private void DrawLollipop(HudPainter p, HudView v)
    {
        float d = p.Density, gap = 14 * d;
        var area = p.Header(Phase);
        HeaderChip(p, v);
        p.NeedBelow(area, 110 * d);
        float boardW = Math.Min(area.Height * 0.78f, area.Width * 0.4f);
        Span<RectangleF> cells = stackalloc RectangleF[2];
        p.Arrange(v, "pitbox.lollipop", area, true, gap, LollipopParts, stackalloc float[] { boardW, 0 }, cells);
        var board = cells[0];
        float r = Math.Min(board.Width / 2, area.Height * 0.36f) - d, cx = board.X + board.Width / 2, cy = area.Y + r + 2 * d;
        float stickW = Math.Max(3 * d, r * 0.14f);
        p.Fill(new RectangleF(cx - stickW / 2, cy + r - 2 * d, stickW, area.Bottom - cy - r + 2 * d), HudPalette.Alpha(p.P.Heading, 150));
        bool go = ServiceDone, stop = _inStall && !go;
        bool coming = !_inStall && _hasBox && !_passedBox && _toBox is not null;
        Color tone = go ? p.P.Good : stop ? p.P.Danger : coming ? p.P.Warn : p.P.LineStrong;
        string word = go ? "GO" : stop ? "STOP" : coming ? Distance(_toBox!.Value, v.Units).Number : "PIT";
        if (p.P.Dark && !p.ReducedGlow) p.Dot(cx, cy, r + 5 * d, HudPalette.Alpha(tone, 55));
        p.Dot(cx, cy, r, tone);
        p.G.DrawEllipse(p.Pen(HudPalette.Alpha(Color.White, 170), Math.Max(1.5f, 2 * d)), cx - r + 2 * d, cy - r + 2 * d, (r - 2 * d) * 2, (r - 2 * d) * 2);
        var ink = HudPalette.On(tone);
        float px = Math.Clamp(r * 0.62f / d, 10f, 44f);
        var ws = p.DisplaySize(word, px);
        if (ws.Width > r * 1.5f && ws.Width > 0) px *= r * 1.5f / ws.Width;
        p.Display(word, px, ink, new RectangleF(cx - r, cy - r, r * 2, r * 2), HAlign.Center, VAlign.Center);
        if (coming)
        {
            string unit = p.LabelText(Distance(0, v.Units).Unit == Units.Ft ? "Feet" : "Meters");
            float lh = p.LineHeight(p.Label);
            p.Text(unit, p.Label, HudPalette.Alpha(ink, 210), new RectangleF(cx - r, cy + ws.Height / 2 + 2 * d, r * 2, lh), HAlign.Center, VAlign.Center, false);
        }
        var col = cells[1];
        if (col.Width < 60 * d) return;
        var (num, numUnit, label) = Target(v);
        float heroH = CarPanelKit.HeroHeight(p, 34f), verdictH = CarPanelKit.VerdictHeight(p);
        bool verdict = v.Options.Bool("verdict") && col.Height >= heroH + verdictH + 8 * d;
        float top = col.Y + Math.Max(0, (col.Height - heroH - (verdict ? verdictH + 8 * d : 0)) / 2);
        CarPanelKit.Hero(p, new RectangleF(col.X, top, col.Width, heroH), num, numUnit, HeroLabel(label), go ? p.P.GoodText : p.P.Heading, 34f, HAlign.Left);
        if (verdict) NarrowVerdict(p, v, new RectangleF(col.X, top + heroH + 8 * d, col.Width, verdictH));
    }

    private static void Lead(HudPainter p, string name, Service state, float x, float y, float rowH, float nameW, float r)
    {
        float d = p.Density, cx = x + r, cy = y + rowH / 2;
        var ring = new RectangleF(cx - r, cy - r, r * 2, r * 2);
        switch (state)
        {
            case Service.Done:
                CarPanelKit.Dot(p, cx, cy, r, p.P.Good);
                p.Line(cx - r * 0.5f, cy + r * 0.02f, cx - r * 0.12f, cy + r * 0.4f, p.P.Bg, 1.6f * d);
                p.Line(cx - r * 0.12f, cy + r * 0.4f, cx + r * 0.5f, cy - r * 0.38f, p.P.Bg, 1.6f * d);
                break;
            case Service.Active:
                p.Outline(ring, p.P.Warn, 2 * d, r);
                CarPanelKit.Dot(p, cx, cy, r * 0.42f, p.P.Warn);
                break;
            case Service.Pending:
                p.Outline(ring, p.P.Warn, 2 * d, r);
                break;
            default:
                p.Outline(ring, p.P.Faint, 2 * d, r);
                break;
        }
        var color = state switch { Service.Off => p.P.Muted, _ => p.P.Heading };
        float tx = x + r * 2 + 10 * d;
        p.Text(name, p.Bold, color, new RectangleF(tx, y, Math.Max(0, x + nameW - tx), rowH), HAlign.Left, VAlign.Center);
    }

    private static void Quiet(HudPainter p, string text, float midX, float midW, float valueW, RectangleF row)
    {
        if (midW >= 40 * p.Density) p.Text(text, p.Small, p.P.Faint, new RectangleF(midX, row.Y, midW, row.Height), HAlign.Left, VAlign.Center);
        p.Text(RaceFormat.Missing, p.Font(15f, true), p.P.Faint, new RectangleF(row.Right - valueW, row.Y, valueW, row.Height), HAlign.Right, VAlign.Center, false);
    }
}
