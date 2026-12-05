using System.Drawing;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal static class RadarSteps
{
    public const string Choice = "steps";

    public static HudOption CloseAt { get; } = HudOption.Number("closeAt", "Close within", 10, 1, 40, 0.5, Units.M, "Gap to the other car, bumper to bumper");
    public static HudOption TouchAt { get; } = HudOption.Number("touchAt", "Very close within", 3, 0, 20, 0.5, Units.M, "Cars beside you always count as very close");
    public static HudOption FarColor { get; } = HudOption.Color("farColor", "Far color", "Until one is picked, green");
    public static HudOption CloseColor { get; } = HudOption.Color("closeColor", "Close color", "Until one is picked, amber");
    public static HudOption TouchColor { get; } = HudOption.Color("touchColor", "Very close color", "Until one is picked, red");

    public static bool On(HudOptions o) => o.Choice("carColors") == Choice;

    public static int Step(double gap, double close, double touch) => gap <= Math.Min(touch, close) ? 2 : gap <= close ? 1 : 0;

    public static Color Of(HudPainter p, HudOptions o, int step)
    {
        bool night = p.P.Night;
        return step switch
        {
            2 => night ? p.P.Danger : o.ColorOf("touchColor") ?? p.P.Danger,
            1 => night ? p.P.Warn : o.ColorOf("closeColor") ?? p.P.Warn,
            _ => night ? p.P.Good : o.ColorOf("farColor") ?? p.P.Good,
        };
    }

    public static Color For(HudPainter p, HudOptions o, double gap) => Of(p, o, Step(gap, o.Number("closeAt"), o.Number("touchAt")));
}
