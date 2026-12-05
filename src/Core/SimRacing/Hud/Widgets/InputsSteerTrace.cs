using System.Drawing;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class InputsWidget
{
    private const int TraceAll = 0, TracePedals = 1, TraceSteer = 2;
    private const float SteerBesideW = 110, SteerGap = 6, SteerBelowShare = 0.36f;

    internal static bool SteerSplit(Shows on, string mode) => mode != InputsOptions.SteerOver && on.Steering && on.TraceGraph && (on.Throttle || on.Brake || on.Clutch);

    internal static float SteerExtraW(Shows on, string mode) => mode == InputsOptions.SteerBeside && SteerSplit(on, mode) ? SteerBesideW + SteerGap : 0;

    private void Traces(HudPainter p, RectangleF box, in Live live)
    {
        if (!SteerSplit(_on, _steerTrace))
        {
            TracePanel(p, box, live.Now, TraceAll);
            CutLights(p, box, live);
            return;
        }
        RectangleF pedals, steer;
        if (_steerTrace == InputsOptions.SteerBeside)
        {
            float sw = Math.Min(S(SteerBesideW), box.Width * 0.45f), gap = S(SteerGap);
            pedals = RectangleF.FromLTRB(box.X, box.Y, box.Right - sw - gap, box.Bottom);
            steer = RectangleF.FromLTRB(box.Right - sw, box.Y, box.Right, box.Bottom);
        }
        else
        {
            float gap = S(4), sh = (box.Height - gap) * SteerBelowShare;
            pedals = RectangleF.FromLTRB(box.X, box.Y, box.Right, box.Bottom - sh - gap);
            steer = RectangleF.FromLTRB(box.X, box.Bottom - sh, box.Right, box.Bottom);
        }
        TracePanel(p, pedals, live.Now, TracePedals);
        TracePanel(p, steer, live.Now, TraceSteer);
        CutLights(p, pedals, live);
    }

    private void TracePanel(HudPainter p, RectangleF trace, double now, int what)
    {
        if (trace.Width < 4 || trace.Height < 4) return;
        float radius = Round(p, S(6));
        p.Fill(trace, p.Solid(HudPalette.Mix(p.P.TraceBack, p.P.Bg, 0.4), 150), radius);
        var inner = trace.Inflated(-S(1), -S(3));
        int lines = what == TraceSteer ? 2 : 4;
        for (int i = 1; i < lines; i++)
        {
            float gy = MathF.Round(trace.Y + trace.Height * i / lines) + 0.5f;
            p.Line(trace.X + 1, gy, trace.Right - 1, gy, HudPalette.Alpha(p.P.InputTicks, i * 2 == lines ? 120 : 70), 1);
        }
        var rounded = p.ClipEnds(trace, radius, true, true);
        DialGraph(p, inner, now, what);
        p.Unclip(rounded);
    }
}
