namespace Core.SimRacing.Hud.Widgets;

internal static class MapDotOutline
{
    public static HudOption Width { get; } = HudOption.Int("dotEdge", "Outline width", 100, 0, 400, "%", "Compared with the normal outline. 0 for none");
    public static HudOption Color { get; } = HudOption.Color("dotEdgeColor", "Outline color", "Until one is picked, the background color");

    public static float Scale(HudOptions o) => o.Int("dotEdge") / 100f;

    public static System.Drawing.Color Ink(HudPainter p, HudOptions o) => p.P.Night ? p.P.Bg : o.ColorOf("dotEdgeColor") ?? p.P.Bg;

    public static bool Shown(HudOptions o) => o.Int("dotEdge") > 0;
}
