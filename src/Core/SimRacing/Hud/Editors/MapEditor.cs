using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class MapEditor
{
    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("titleRow"), O("zoom"), O("rotate"), O("turns"), O("nextTurn"), O("gaps"), O("pit")),
            new("track", "Track", HudTab.Layout, true, O("trackWidth"), O("edgeWidth"), O("trackLook"),
                O("trackColor") with { ShowIf = MapTrackLook.Picking }, O("edgeColor") with { ShowIf = o => MapTrackLook.Picking(o) && o.Number("edgeWidth") > 0 }, O("pitLane"), O("pitColor") with { ShowIf = o => o.Bool("pitLane") }, O("startLine"), O("sectors")),
            new("dots", "Dots", HudTab.Layout, true, O("dotStyle"), O("dotSize"), O("myDotSize"), O("myColor"), O("carColor"), O("positions"), O("dotText") with { ShowIf = o => o.Bool("positions") },
                O("spread") with { ShowIf = Badges }, O("maxMove") with { ShowIf = o => Badges(o) && o.Bool("spread") }, O("lapColors"), O("rivalRings"), O("closeGap"), O("incidents")),
            new("radar", "Radar", HudTab.Layout, false, O("radar"), O("radarAt") with { ShowIf = o => o.Bool("radar") }, O("radarRange") with { ShowIf = o => o.Bool("radar") },
                O("radarRings") with { ShowIf = o => o.Bool("radar") }),
        },
    };

    private static bool Badges(HudOptions o) => o.Value("dotStyle") is "pill" or "circle";
}
