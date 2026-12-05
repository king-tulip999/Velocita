using System.Drawing;

namespace Core.SimRacing.Hud.Widgets;

internal static class MapSectorColors
{
    public static HudOption Best { get; } = HudOption.Color("sectorBestColor", "Best sector color", "Until one is picked, purple");
    public static HudOption Faster { get; } = HudOption.Color("sectorFasterColor", "Faster color", "Until one is picked, green");
    public static HudOption Slower { get; } = HudOption.Color("sectorSlowerColor", "Slower color", "Until one is picked, yellow");
    public static HudOption Now { get; } = HudOption.Color("sectorNowColor", "Current sector color", "Until one is picked, the accent color");
    public static HudOption Lines { get; } = HudOption.Color("sectorLineColor", "Divider color", "Until one is picked, grey");

    public static IEnumerable<HudOption> All
    {
        get
        {
            yield return Best;
            yield return Faster;
            yield return Slower;
            yield return Now;
            yield return Lines;
        }
    }

    private static Color? Picked(HudPainter p, HudOptions o, string key) => p.P.Night ? null : o.ColorOf(key);

    public static Color? PickedFor(HudPainter p, HudOptions o, MapWidget.SectorGrade grade) => Picked(p, o, grade switch
    {
        MapWidget.SectorGrade.Best => "sectorBestColor",
        MapWidget.SectorGrade.Faster => "sectorFasterColor",
        _ => "sectorSlowerColor",
    });

    public static Color Of(HudPainter p, HudOptions o, MapWidget.SectorGrade grade) => PickedFor(p, o, grade) ?? grade switch
    {
        MapWidget.SectorGrade.Best => p.P.Fastest,
        MapWidget.SectorGrade.Faster => p.P.Good,
        _ => p.P.Warn,
    };

    public static Color Current(HudPainter p, HudOptions o) => Picked(p, o, "sectorNowColor") ?? p.P.Accent;

    public static Color? CurrentPicked(HudPainter p, HudOptions o) => Picked(p, o, "sectorNowColor");

    public static Color Divider(HudPainter p, HudOptions o) => Picked(p, o, "sectorLineColor") ?? p.P.Muted;
}
