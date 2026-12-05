using System.Drawing;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class BestPulse
{
    public const string OnKey = "pbPulse", ColorKey = "pbColor", LengthKey = "pbLength";
    private const double Period = 0.9;

    public static HudOption[] Options { get; } =
    {
        HudOption.Bool(OnKey, "Pulse on a personal best", false, "The widget's edge pulses when you finish a clean lap that's your best"),
        HudOption.Color(ColorKey, "Pulse color", "Empty: green. Night mode keeps its one color"),
        HudOption.Number(LengthKey, "Pulse length", 3, 1, 10, 0.5, Core.Services.CapsUnits.S),
    };

    private int _seen = -1;
    private double _at = double.NegativeInfinity, _now, _length = 3;

    public bool Animating => _now - _at < _length;

    public static bool IsBest(HudView v, Race.LapRecord lap) =>
        lap.Clean && v.Frame.LapBest is { } pb && Math.Abs(lap.Time - pb) < 0.0005;

    public void Track(HudView v)
    {
        _now = v.Now;
        _length = v.Options.Number(LengthKey);
        if (!v.Options.Bool(OnKey))
        {
            _seen = -1;
            _at = double.NegativeInfinity;
            return;
        }
        var laps = v.Race.Laps.Laps;
        if (_seen < 0 || laps.Count < _seen) _seen = laps.Count;
        else if (laps.Count > _seen)
        {
            _seen = laps.Count;
            if (IsBest(v, laps[^1])) _at = v.Now;
        }
    }

    public static float Strength(double age, double length, bool still)
    {
        if (age < 0 || age >= length) return 0;
        float fade = (float)Math.Min(Math.Min(1, age / 0.15), Math.Min(1, (length - age) / 0.5));
        if (still) return fade;
        float wave = (float)(0.5 + 0.5 * Math.Cos(age * Math.PI * 2 / Period));
        return fade * (0.35f + 0.65f * wave);
    }

    public void Draw(HudPainter p, HudView v, RectangleF box)
    {
        if (!v.Options.Bool(OnKey)) return;
        float k = Strength(_now - _at, _length, p.NoFlash);
        if (k <= 0.01f) return;
        var c = !p.P.Night && v.Options.ColorOf(ColorKey) is { } own ? own : p.P.Good;
        float calm = p.P.Night ? 0.55f : 1f;
        float w = 2 * p.Density;
        float radius = p.Look.Corner;
        p.Fill(box, HudPalette.Alpha(c, (int)(40 * k * calm)), radius);
        p.Outline(new RectangleF(box.X + w / 2, box.Y + w / 2, box.Width - w, box.Height - w), HudPalette.Alpha(c, (int)(255 * k * calm)), w, radius);
    }
}

internal static class BestPulseEditor
{
    public static Editors.HudGroup Group { get; } = new("pb", "Personal best pulse", Editors.HudTab.Layout, true,
        Editors.HudEditorDef.O(BestPulse.OnKey),
        Editors.HudEditorDef.O(BestPulse.ColorKey) with { ShowIf = o => o.Bool(BestPulse.OnKey) },
        Editors.HudEditorDef.O(BestPulse.LengthKey) with { ShowIf = o => o.Bool(BestPulse.OnKey) });
}
