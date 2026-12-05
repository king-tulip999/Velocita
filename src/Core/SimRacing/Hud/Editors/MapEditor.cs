using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class MapEditor
{
    public static readonly HudEditorDef Def = new()
    {
        Groups = TablePages.Arrange(new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("titleRow"), O("zoom"), O("nextTurn"), O("cornerZoom"), O("gaps"), O("pit")),
            new("track", "Track", HudTab.Layout, true, O("trackStyle"), O("trackWidth"), O("edgeWidth") with { ShowIf = o => o.Choice("trackStyle") != MapWidget.NeonTrack }, O("trackLook") with { Unavailable = (o, id) => o.Choice("trackStyle") == MapWidget.NeonTrack && id is MapTrackLook.BlackWhite or MapTrackLook.WhiteBlack ? "Neon uses the accent color or your own" : null },
                O("trackColor") with { ShowIf = MapTrackLook.Picking }, O("edgeColor") with { ShowIf = o => MapTrackLook.Picking(o) && o.Number("edgeWidth") > 0 && o.Choice("trackStyle") != MapWidget.NeonTrack }, O("pitLane"), O("pitColor") with { ShowIf = o => o.Bool("pitLane") }, O("startLine")),
            new("background", "Background", HudTab.Layout, true, O("mapBack")),
            new("corners", "Corner names", HudTab.Layout, true, O("turns"), O("turnSize") with { ShowIf = o => o.Bool("turns") }),
            new("sectors", "Sectors", HudTab.Layout, true, O("sectors"),
                O("sectorBestColor") with { ShowIf = Timed }, O("sectorFasterColor") with { ShowIf = Timed }, O("sectorSlowerColor") with { ShowIf = Timed },
                O("sectorNowColor") with { ShowIf = Timed }, O("sectorLineColor") with { ShowIf = o => o.Choice("sectors") != MapWidget.SectorsOff }),
            new("bestLap", "From my best lap", HudTab.Layout, true, O("speedHeat"), O("brakeMarks"), O("brakeColor") with { ShowIf = o => o.Bool("brakeMarks") }),
            new("rotation", "Rotation", HudTab.Layout, true, O("rotate"), O("mapAngle") with { ShowIf = o => !o.Bool("rotate") }),
            new("dots", "Dots", HudTab.Layout, true, O("dotStyle"), O("dotSize"), O("positions") with { ShowIf = o => o.Value("dotStyle") != MapWidget.ArrowDots }, O("dotText") with { ShowIf = o => o.Bool("positions") && o.Value("dotStyle") != MapWidget.ArrowDots },
                O("spread") with { ShowIf = o => Badges(o) && o.Bool("positions") }, O("maxMove") with { ShowIf = o => Badges(o) && o.Bool("positions") && o.Bool("spread") }, O("lapColors"), O("rivalRings"), O("closeGap"), O("incidents")),
            new("dotOutline", "Dot outline", HudTab.Layout, true, O("dotEdge"), O("dotEdgeColor") with { ShowIf = MapDotOutline.Shown }),
            new("you", "Your car", HudTab.Layout, true, O("myDotSize"), O("myColor"), O("trail"), O("trailLength") with { ShowIf = Trail }, O("trailColor") with { ShowIf = Trail }),
            MapColorRules.CarColors(),
            MapColorRules.Rules,
            MapColorRules.FriendsGroup,
            new("safetyCar", "Safety car", HudTab.Layout, false, O("paceCar"), O("paceGap") with { ShowIf = o => o.Bool("paceCar") }),
            new("radar", "Radar", HudTab.Layout, false, O("radar"), O("radarAt") with { ShowIf = o => o.Bool("radar") }, O("radarRange") with { ShowIf = o => o.Bool("radar") },
                O("radarRings") with { ShowIf = o => o.Bool("radar") }),
        }, ("main", TablePages.Shows, true), ("corners", TablePages.Shows, true), ("sectors", TablePages.Shows, true), ("bestLap", TablePages.Shows, true), ("safetyCar", TablePages.Shows, false), ("radar", TablePages.Shows, false), ("track", TablePages.Look, true), ("background", TablePages.Look, true), ("rotation", TablePages.Look, true), ("dots", TablePages.Look, true), ("dotOutline", TablePages.Look, false), ("you", TablePages.Look, true), ("carColors", TablePages.Look, true), ("friends", TablePages.Look, false), ("colorRules", TablePages.More, false)),
    };

    private static bool Timed(HudOptions o) => o.Choice("sectors") == MapWidget.SectorTimes;

    private static bool Trail(HudOptions o) => o.Bool("trail");

    private static bool Badges(HudOptions o) => o.Value("dotStyle") is "pill" or "circle";
}
