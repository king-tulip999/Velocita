using System.Drawing;
using System.Globalization;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal readonly record struct LappingCar(int Car, double Gap)
{
    public static readonly LappingCar None = new(-1, 0);

    public bool Found => Car >= 0;
}

internal static class LappingWarning
{
    public static readonly HudOption On = HudOption.Bool("lapWarn", "Lapping warning", false,
        "Races: a row at the top naming the car about to lap you");

    public static readonly HudOption Window = HudOption.Number("lapWarnGap", "Show within", 8, 1, 30, 1, Units.S,
        "How close behind the car must be");

    public static readonly HudOption[] Options = { On, Window };

    public static LappingCar Find(HudPainter p, HudView v)
    {
        if (v.Def.Option(On.Key) is null || !v.Options.Bool(On.Key)) return LappingCar.None;
        var f = v.Frame;
        if (f.SessionKind != SessionKind.Race && !p.IsPreview) return LappingCar.None;
        var found = Next(f, v.Options.Number(Window.Key), v.Race.Profile);
        if (!found.Found && p.IsPreview) found = Next(f, double.MaxValue, v.Race.Profile, anyLap: true);
        return found;
    }

    internal static LappingCar Next(TelemetryFrame f, double window, EstProfile? profile = null, bool anyLap = false)
    {
        int me = f.PlayerCarIdx;
        if ((uint)me >= TelemetryFrame.MaxCars || f.CarLapDistPct[me] < 0 || FieldOrder.Distance(f, me) is not { } mine) return LappingCar.None;
        var best = LappingCar.None;
        double nearest = double.MaxValue;
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
        {
            if (car == me || !f.CarActive(car) || f.CarOnPitRoad[car] || f.CarLapDistPct[car] < 0) continue;
            double dist = FieldOrder.Wrap(f.CarLapDistPct[car], f.CarLapDistPct[me]);
            if (dist > 0 || FieldOrder.Distance(f, car) is not { } theirs) continue;
            int laps = (int)Math.Round(theirs - mine - dist);
            if (laps < 1 && !anyLap) continue;
            if (FieldOrder.GapSeconds(f, me, car, profile) is not { } gap) continue;
            double behind = Math.Abs(gap);
            if (behind > window || behind >= nearest) continue;
            nearest = behind;
            best = new LappingCar(car, behind);
        }
        return best;
    }

    public static void Draw(HudPainter p, HudView v, RectangleF row, LappingCar lapping)
    {
        var f = v.Frame;
        var pal = p.P;
        p.Fill(row, HudPalette.Alpha(pal.Warn, 46));
        p.Region("lapwarn", row);
        var cls = p.ClassColor(f.Session, FieldOrder.ClassOf(f, lapping.Car));
        float edge = HudTable.ClassEdge + 1;
        p.Fill(new RectangleF(row.X, row.Y, edge, row.Height), cls);
        float pad = 8 * p.Density;
        var inner = RectangleF.FromLTRB(row.X + edge + pad, row.Y, row.Right - pad, row.Bottom);
        string label = p.LabelText("Lapping you");
        float labelW = p.Measure(label, p.SmallBold);
        p.Text(label, p.SmallBold, pal.WarnText, new RectangleF(inner.X, row.Y, labelW + 2, row.Height), HAlign.Left, VAlign.Center);
        string gap = PooledText.Number("", lapping.Gap, "0.0", CultureInfo.InvariantCulture, " S");
        float gapW = p.Measure(gap, p.Bold) + 2;
        p.Text(gap, p.Bold, pal.Heading, new RectangleF(inner.Right - gapW, row.Y, gapW, row.Height), HAlign.Right, VAlign.Center);
        float nameX = inner.X + labelW + 10 * p.Density, nameRight = inner.Right - gapW - 8 * p.Density;
        if (nameRight - nameX < 20 || !f.Session.ByCar.TryGetValue(lapping.Car, out var d)) return;
        string name = d.Name.Length > 0 ? RaceFormat.Name(d.Name, "initial") : d.TeamName;
        string who = d.CarNumber.Length > 0 ? PooledText.Concat("#", d.CarNumber, "  ") : "";
        p.Text(who.Length > 0 ? PooledText.Concat(who, name) : name, p.Body, pal.Text, RectangleF.FromLTRB(nameX, row.Y, nameRight, row.Bottom), HAlign.Left, VAlign.Center);
    }
}
