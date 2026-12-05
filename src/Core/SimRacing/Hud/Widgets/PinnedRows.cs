using System.Drawing;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class PinnedRows
{
    public static readonly HudOption Friends = HudOption.Bool("pinFriends", "Pin friends", false,
        "Cars in your friends list (Look > Row colors) always show, even far from you");

    public static readonly HudOption Drivers = HudOption.Classes("pinDrivers", "Pinned drivers", "These drivers always show, even far from you");

    public static readonly HudOption Most = HudOption.Int("pinMax", "Pinned rows at most", 2, 1, 6);

    public static readonly HudOption[] Options = { Friends, Drivers, Most };

    public static bool Any(HudView v) =>
        v.Def.Option(Friends.Key) is not null && ((v.Options.Bool(Friends.Key) && v.Settings.Friends.Count > 0) || v.Options.Columns(Drivers.Key).Count > 0);

    public static bool IsPinned(HudView v, int car)
    {
        if (!v.Frame.Session.ByCar.TryGetValue(car, out var d) || !d.Races) return false;
        if (v.Options.Bool(Friends.Key) && RowLooks.IsFriend(v.Settings.Friends, d.CarNumber, d.Name)) return true;
        return Named(v.Options.Columns(Drivers.Key), d.Name);
    }

    internal static bool Named(IReadOnlyList<string> pinned, string name)
    {
        if (name.Length == 0) return false;
        for (int i = 0; i < pinned.Count; i++)
            if (string.Equals(pinned[i], name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static List<RelativeRow> Relative(HudView v, List<RelativeRow> rows, int fit, ref int ahead, ref int behind, bool hidePits, Func<int, bool> shown, List<int> pins)
    {
        pins.Clear();
        if (!Any(v)) return rows;
        Collect(v, rows, shown, hidePits, pins);
        for (int pass = 0; pass < 4 && pins.Count > 0 && rows.Count + pins.Count > fit && (ahead > 0 || behind > 0); pass++)
        {
            int over = rows.Count + pins.Count - fit;
            while (over > 0 && (ahead > 0 || behind > 0))
            {
                if (ahead >= behind && ahead > 0) ahead--;
                else behind--;
                over--;
            }
            rows = FieldOrder.Relative(v.Frame, ahead, behind, hidePits, shown, v.Race.Profile);
            Collect(v, rows, shown, hidePits, pins);
        }
        int room = Math.Max(0, fit - rows.Count);
        if (pins.Count > room) pins.RemoveRange(room, pins.Count - room);
        return rows;
    }

    private static void Collect(HudView v, List<RelativeRow> rows, Func<int, bool> shown, bool hidePits, List<int> pins)
    {
        pins.Clear();
        var f = v.Frame;
        int most = v.Options.Int(Most.Key);
        for (int car = 0; car < TelemetryFrame.MaxCars && pins.Count < most; car++)
        {
            if (car == f.PlayerCarIdx || !f.CarActive(car) || f.CarLapDistPct[car] < 0 || (hidePits && f.CarOnPitRoad[car]) || !shown(car) || !IsPinned(v, car)) continue;
            bool listed = false;
            foreach (var r in rows) if (r.CarIdx == car) { listed = true; break; }
            if (!listed) pins.Add(car);
        }
    }

    public static float Room(HudPainter p) => 7 * p.Density;

    public static RelativeRow RowOf(TelemetryFrame f, int car, EstProfile? profile)
    {
        int me = f.PlayerCarIdx;
        double dist = FieldOrder.Wrap(f.CarLapDistPct[car], f.CarLapDistPct[me]);
        int laps = FieldOrder.Distance(f, car) is { } dc && FieldOrder.Distance(f, me) is { } dm ? (int)Math.Round(dc - dm - dist) : 0;
        return new RelativeRow(car, FieldOrder.GapSeconds(f, me, car, profile), dist, laps, false);
    }

    public static void Divider(HudPainter p, RectangleF area, float y)
    {
        float room = Room(p), inset = 12 * p.Density;
        p.Line(area.X + inset, y + room / 2, area.Right - inset, y + room / 2, p.P.LineStrong, Math.Max(1, p.Density));
    }

    public static List<List<(StandingRow Row, int Index)>> Standings(HudView v, List<List<(StandingRow Row, int Index)>> shown, List<List<StandingRow>> blocks,
        List<List<StandingRow>> pickFrom, Func<int, List<List<(StandingRow Row, int Index)>>> pickWithout, float breakRows)
    {
        if (!Any(v)) return shown;
        int missing = Missing(v, shown, blocks, pickFrom, null);
        if (missing == 0) return shown;
        shown = pickWithout(missing + (int)Math.Ceiling(missing * 2 * breakRows));
        Missing(v, shown, blocks, pickFrom, v.Options.Int(Most.Key));
        return shown;
    }

    private static int Missing(HudView v, List<List<(StandingRow Row, int Index)>> shown, List<List<StandingRow>> blocks, List<List<StandingRow>> pickFrom, int? add)
    {
        int most = v.Options.Int(Most.Key), count = 0, me = v.Frame.PlayerCarIdx;
        for (int b = 0; b < blocks.Count && b < shown.Count && count < most; b++)
        {
            if (b >= pickFrom.Count || pickFrom[b].Count == 0) continue;
            var block = blocks[b];
            for (int i = 0; i < block.Count && count < most; i++)
            {
                int car = block[i].CarIdx;
                if (car == me || !IsPinned(v, car) || Contains(shown[b], i)) continue;
                count++;
                if (add is not null) Insert(shown[b], block[i], i);
            }
        }
        return count;
    }

    private static bool Contains(List<(StandingRow Row, int Index)> list, int index)
    {
        foreach (var (_, i) in list) if (i == index) return true;
        return false;
    }

    internal static void Insert<T>(List<(T Row, int Index)> list, T row, int index)
    {
        int at = 0;
        while (at < list.Count && list[at].Index < index) at++;
        list.Insert(at, (row, index));
    }
}
