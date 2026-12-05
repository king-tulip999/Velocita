using System.Drawing;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class MapWidget
{
    private readonly MapBackdrop _backdrop = new();
    private readonly MapBrakeMarks _brakes = new();
    private readonly MapPaceCar _pace = new();
    private RectangleF _circle;

    private void BrakeMarks(HudPainter p, HudView v, TrackMap map, float widthScale, float edgePx)
    {
        var marks = _brakes.Get(p, v.Frame, map);
        if (marks.Length == 0) return;
        var color = MapBrakeMarks.Ink(p, v.Options);
        float width = Math.Max(2.5f, 3 * p.Density);
        foreach (double pct in marks) Across(p, map, pct, widthScale, edgePx, color, width);
    }

    private void PaceCar(HudPainter p, HudView v, TrackMap map, float dot)
    {
        var f = v.Frame;
        int car = _pace.Find(f.Session);
        if (!MapPaceCar.OnTrack(f, car)) return;
        var at = _view.ToScreen(map.At(f.CarLapDistPct[car]));
        MapPaceCar.Draw(p, at.X, at.Y, dot);
        float half = MapPaceCar.HalfWidth(p, dot);
        Avoid(at.X, at.Y, half, half);
        int me = f.PlayerCarIdx;
        if (!v.Options.Bool("paceGap") || me < 0 || me >= TelemetryFrame.MaxCars || car == me) return;
        if (MapPaceCar.MetresAhead(f.CarLapDistPct[me], f.CarLapDistPct[car], f.Session.TrackLengthKm) is not { } metres) return;
        string text = _pace.GapText(metres, v.Units);
        float h = MapMarks.TagHeight(p), cy = at.Y - half * 0.7f - h / 2 - 3 * p.Density;
        var box = MapMarks.Tag(p, at.X, cy, text, HudPalette.Alpha(p.P.Bg, 230), HAlign.Center, HudPalette.FlagYellow);
        Avoid(box.X + box.Width / 2, box.Y + box.Height / 2, box.Width / 2, box.Height / 2);
    }
}
