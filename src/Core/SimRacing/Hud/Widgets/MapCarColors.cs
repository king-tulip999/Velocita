using System.Drawing;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class MapCarColors
{
    public const int ClassPicks = 4;

    public static HudOption OwnClassColors { get; } = HudOption.Bool("classColors", "Pick my own class colors", false, "Classes are ranked by lap time, fastest first. Classes after the fourth keep iRacing's colors");
    public static HudOption[] ClassColor { get; } =
    {
        HudOption.Color("class1Color", "Fastest class", "Until one is picked, iRacing's class color"),
        HudOption.Color("class2Color", "Second class", "Until one is picked, iRacing's class color"),
        HudOption.Color("class3Color", "Third class", "Until one is picked, iRacing's class color"),
        HudOption.Color("class4Color", "Fourth class", "Until one is picked, iRacing's class color"),
    };
    public static HudOption Battle { get; } = HudOption.Bool("battleRule", "Cars battling with me", false, "Cars in your class, on your lap, close ahead of or behind you");
    public static HudOption BattleGap { get; } = HudOption.Number("battleGap", "Battle within", 1, 0.2, 3, 0.1, Units.S);
    public static HudOption BattleColor { get; } = HudOption.Color("battleColor", "Battle color", "Until one is picked, amber");
    public static HudOption Laps { get; } = HudOption.Bool("lapRule", "Lapping and lapped cars", false, "Race only. The whole dot changes color");
    public static HudOption LappingColor { get; } = HudOption.Color("lappingColor", "Lapping me color", "Until one is picked, red");
    public static HudOption LappedColor { get; } = HudOption.Color("lappedColor", "Lapped by me color", "Until one is picked, blue");
    public static HudOption Pits { get; } = HudOption.Bool("pitRule", "Cars on pit road", false, "Instead of dimming them");
    public static HudOption PitColor { get; } = HudOption.Color("pitCarColor", "Pit road color", "Until one is picked, grey");
    public static HudOption Friends { get; } = HudOption.Bool("friendRule", "Friends", false, "Cars in your friends list. One list for the whole overlay: maps, relative and standings");
    public static HudOption FriendColor { get; } = HudOption.Color("friendColor", "Friends color", "Until one is picked, purple");

    public static IEnumerable<HudOption> All
    {
        get
        {
            yield return OwnClassColors;
            foreach (var o in ClassColor) yield return o;
            yield return Battle;
            yield return BattleGap;
            yield return BattleColor;
            yield return Laps;
            yield return LappingColor;
            yield return LappedColor;
            yield return Pits;
            yield return PitColor;
            yield return Friends;
            yield return FriendColor;
        }
    }

    private SessionInfo? _rankFor;
    private readonly Dictionary<int, int> _rank = new();
    private readonly Color?[] _classPick = new Color?[ClassPicks];
    private bool _ownClass, _battle, _laps, _pits, _friends;
    private double _battleGap, _myDist, _myPct;
    private int _me, _myClass;
    private bool _hasMe, _race;
    private Color _battleColor, _lapping, _lapped, _pitColor, _friendColor;
    private IReadOnlyList<string> _friendNames = Array.Empty<string>();

    public bool PitsColored => _pits;

    public void Begin(HudPainter p, HudView v)
    {
        var o = v.Options;
        var f = v.Frame;
        bool night = p.P.Night;
        _ownClass = o.Bool("classColors") && !night;
        if (_ownClass)
            for (int i = 0; i < ClassPicks; i++) _classPick[i] = o.ColorOf(ClassColor[i].Key);
        _battle = o.Bool("battleRule");
        _battleGap = o.Number("battleGap");
        _laps = o.Bool("lapRule");
        _pits = o.Bool("pitRule");
        _friends = o.Bool("friendRule");
        _friendNames = _friends ? v.Settings.Friends : Array.Empty<string>();
        _battleColor = Pick(o, "battleColor", p.P.Warn, night);
        _lapping = Pick(o, "lappingColor", p.P.Lapping, night);
        _lapped = Pick(o, "lappedColor", p.P.Lapped, night);
        _pitColor = Pick(o, "pitCarColor", night ? p.P.Faint : HudPalette.Mix(p.P.Surface, p.P.Text, 0.45), night);
        _friendColor = Pick(o, "friendColor", night ? p.P.Heading : p.P.Plum, night);
        _me = f.PlayerCarIdx;
        _hasMe = _me >= 0 && _me < TelemetryFrame.MaxCars && f.CarLapDistPct[_me] >= 0;
        _race = f.SessionKind == SessionKind.Race;
        _myPct = _hasMe ? f.CarLapDistPct[_me] : 0;
        _myDist = _hasMe && (_laps || _battle) ? FieldOrder.Distance(f, _me) ?? 0 : 0;
        _myClass = _hasMe && f.Session.ByCar.TryGetValue(_me, out var mine) ? mine.ClassId : int.MinValue;
    }

    private static Color Pick(HudOptions o, string key, Color fallback, bool night) => night ? fallback : o.ColorOf(key) ?? fallback;

    public Color? Class(SessionInfo s, int classId)
    {
        if (!_ownClass) return null;
        if (!ReferenceEquals(s, _rankFor))
        {
            _rankFor = s;
            _rank.Clear();
            var classes = s.Drivers.Where(d => d.Races).GroupBy(d => d.ClassId).OrderBy(g => g.First().ClassEstLapTime ?? double.MaxValue).ToList();
            for (int i = 0; i < classes.Count; i++) _rank[classes[i].Key] = i;
        }
        return _rank.TryGetValue(classId, out int rank) && rank < ClassPicks ? _classPick[rank] : null;
    }

    public Color? Rule(HudView v, int car, DriverEntry driver, double pct, bool onPit)
    {
        if (car == _me) return null;
        if (_friends && RowLooks.IsFriend(_friendNames, driver.CarNumber, driver.Name)) return _friendColor;
        var f = v.Frame;
        if (_battle && _hasMe && !onPit && driver.ClassId == _myClass && (!_race || MapWidget.LapDiff(f, car, pct, _myPct, _myDist) == 0)
            && FieldOrder.GapSeconds(f, _me, car, v.Race.Profile) is { } gap && Math.Abs(gap) <= _battleGap)
            return _battleColor;
        if (_laps && _race && _hasMe && MapWidget.LapDiff(f, car, pct, _myPct, _myDist) is var laps && laps != 0) return laps > 0 ? _lapping : _lapped;
        if (_pits && onPit) return _pitColor;
        return null;
    }
}
