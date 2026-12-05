using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class AlertsWidget
{
    public const string ArriveFade = "fade", ArriveDrop = "drop", ArrivePop = "pop", ArriveSlide = "slide";
    private const double ArriveSeconds = 0.42;

    public const string ArriveKey = "arrive";

    private static HudOption ArriveChoice() => HudOption.Choice(ArriveKey, "How they arrive", ArriveFade,
        new HudChoice(ArriveFade, "Fade in"), new HudChoice(ArriveDrop, "Drop down", "Slide down from above as they fade in"),
        new HudChoice(ArrivePop, "Pop", "Grow in with a small bounce"), new HudChoice(ArriveSlide, "Slide in", "Slide in from the side"));

    private string _arrive = ArriveFade;
    private double _arriveNow, _newestRaised = double.NegativeInfinity;

    public override bool Animating => _arrive != ArriveFade && _arriveNow - _newestRaised < ArriveSeconds;

    private void TrackArrival(HudView v, IReadOnlyList<HudAlert> list)
    {
        _arrive = v.Options.Choice(ArriveKey);
        _arriveNow = v.Now;
        _newestRaised = double.NegativeInfinity;
        for (int i = 0; i < list.Count; i++) _newestRaised = Math.Max(_newestRaised, list[i].RaisedAt);
    }

    internal static float ArriveProgress(double age) => (float)Math.Clamp(age / ArriveSeconds, 0, 1);

    internal static float PopScale(float t)
    {
        const float s = 1.7f;
        float x = t - 1;
        return 0.8f + 0.2f * (1 + (s + 1) * x * x * x + s * x * x);
    }

    private GraphicsState? Arrive(HudPainter p, HudView v, HudAlert a, RectangleF card)
    {
        if (_arrive == ArriveFade || p.ReducedMotion) return null;
        float t = ArriveProgress(v.Now - a.RaisedAt);
        if (t >= 1 || v.Now < a.RaisedAt) return null;
        float ease = 1 - (1 - t) * (1 - t) * (1 - t), d = p.Density;
        var g = p.G;
        var state = g.Save();
        switch (_arrive)
        {
            case ArriveDrop:
                g.TranslateTransform(0, -(1 - ease) * Math.Min(card.Height, 44 * d));
                break;
            case ArriveSlide:
                g.TranslateTransform((1 - ease) * Math.Min(card.Width * 0.35f, 90 * d), 0);
                break;
            default:
                float scale = PopScale(t), cx = card.X + card.Width / 2, cy = card.Y + card.Height / 2;
                g.TranslateTransform(cx, cy);
                g.ScaleTransform(scale, scale);
                g.TranslateTransform(-cx, -cy);
                break;
        }
        return state;
    }

    private static void Arrived(HudPainter p, GraphicsState? state)
    {
        if (state is not null) p.G.Restore(state);
    }
}
