namespace Core.SimRacing.Hud.Widgets;

internal static class RadarRingLook
{
    public const int AutoCount = 0, DefaultOpacity = 47;

    public static HudOption Count { get; } = HudOption.Int("ringCount", "Number of rings", AutoCount, 0, 8, null, "0 for one every 5 m, or every 10 m past 30 m of range");
    public static HudOption Opacity { get; } = HudOption.Int("ringOpacity", "Ring opacity", DefaultOpacity, 5, 100, "%");

    public static int Alpha(HudOptions o) => (int)Math.Round(Math.Clamp(o.Int("ringOpacity"), 5, 100) * 2.55);

    public static double Step(double range, int count) => count > 0 ? range / (count + 1) : range <= 30 ? 5 : 10;
}
