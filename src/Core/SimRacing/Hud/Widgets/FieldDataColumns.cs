using System.Globalization;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class FieldDataColumns
{
    public static readonly HudChoice Stops = new("stops", "Pit stops made", "How many stops each car has made this session");
    public static readonly HudChoice Pace = new("pace", "Pace vs yours", "Your class: ▲ faster or ▼ slower than you per lap, from the average of each car's last laps");

    public static readonly HudOption IncidentWarn = HudOption.Int("incWarn", "Warn from", 0, 0, 50,
        help: "Incidents column: a count at or over this gets an amber tag. 0 = off");

    public static readonly HudOption PaceLaps = HudOption.Int("paceLaps", "Laps compared", 3, 2, 5,
        help: "Pace column: the average of this many recent laps, yours against theirs");

    public static readonly HudOption[] Options = { IncidentWarn, PaceLaps };

    public static Column Incidents(string id, HudView v, HudPalette pal, Cell none)
    {
        var f = v.Frame;
        int warn = v.Def.Option(IncidentWarn.Key) is null ? 0 : v.Options.Int(IncidentWarn.Key);
        return new Column(id, "INC", "00x", HAlign.Right, car =>
        {
            if (!f.Session.ByCar.TryGetValue(car, out var d) || d.Incidents is not { } count) return none;
            string text = PooledText.Number("", count, "x");
            return Warned(count, warn) ? new Cell(text, pal.Text, true, pal.Warn) : new Cell(text, pal.Muted);
        });
    }

    internal static bool Warned(int count, int warnFrom) => warnFrom > 0 && count >= warnFrom;

    public static Column? Make(string id, HudPainter p, HudView v)
    {
        var f = v.Frame;
        var r = v.Race;
        var pal = p.P;
        var none = Cell.Empty(pal);
        switch (id)
        {
            case "stops":
                return new Column(id, "STOPS", "00", HAlign.Right, car => r.StopsOf(car) is > 0 and var n ? new Cell(PooledText.Number("", n), pal.Muted) : none);
            case "pace":
                int laps = v.Def.Option(PaceLaps.Key) is null ? 3 : v.Options.Int(PaceLaps.Key);
                int me = f.PlayerCarIdx;
                var mine = (uint)me < TelemetryFrame.MaxCars ? r.Pace(me, laps) : null;
                int myClass = FieldOrder.ClassOf(f, me);
                return new Column(id, "PACE", "▲0.00", HAlign.Right, car =>
                {
                    if (car == me || FieldOrder.ClassOf(f, car) != myClass) return Cell.Blank(pal);
                    if (mine is not { Laps: >= 2 } m || r.Pace(car, laps) is not { Laps: >= 2 } t) return none;
                    double diff = PaceDiff(t.Average, m.Average);
                    if (diff == 0) return new Cell("=", pal.Faint);
                    string text = PooledText.Number(diff < 0 ? "▲" : "▼", Math.Min(9.99, Math.Abs(diff)), "0.00", CultureInfo.InvariantCulture);
                    return new Cell(text, diff < 0 ? pal.DangerText : pal.GoodText);
                });
        }
        return null;
    }

    internal static double PaceDiff(double theirs, double yours)
    {
        double diff = theirs - yours;
        return Math.Abs(diff) < 0.005 ? 0 : diff;
    }
}
