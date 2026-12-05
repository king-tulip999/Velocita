namespace Core.SimRacing.Hud.Widgets;

internal static class MapCornerLabels
{
    public const float BaseSize = 10f;

    public static HudOption Size { get; } = HudOption.Int("turnSize", "Size", 100, 60, 250, "%");

    public static float Px(HudOptions o) => BaseSize * Math.Clamp(o.Int("turnSize"), 60, 250) / 100f;
}
