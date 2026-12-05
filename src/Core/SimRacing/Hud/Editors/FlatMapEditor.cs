using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class FlatMapEditor
{
    private static Func<HudOptions, bool> Is(params string[] styles) => o => styles.Contains(o.Choice("style"));

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true,
                O("style"),
                O("turns") with { ShowIf = Is(FlatMapWidget.Strip, FlatMapWidget.Profile, FlatMapWidget.Ring) },
                O("sectors") with { ShowIf = Is(FlatMapWidget.Strip, FlatMapWidget.Profile, FlatMapWidget.Ring) },
                O("pit") with { ShowIf = Is(FlatMapWidget.Strip) },
                O("positions") with { ShowIf = Is(FlatMapWidget.Strip, FlatMapWidget.Lanes, FlatMapWidget.Ring) },
                O("dotText") with { ShowIf = o => o.Choice("style") is FlatMapWidget.Strip or FlatMapWidget.Ring && o.Bool("positions") },
                O("range") with { ShowIf = Is(FlatMapWidget.Around) },
                O("gaps") with { ShowIf = Is(FlatMapWidget.Strip, FlatMapWidget.Around, FlatMapWidget.Ring) },
                O("rivalRings") with { ShowIf = Is(FlatMapWidget.Strip, FlatMapWidget.Around, FlatMapWidget.Lanes, FlatMapWidget.Profile, FlatMapWidget.Ring) },
                O("youTag") with { ShowIf = Is(FlatMapWidget.Around) },
                O("legend") with { ShowIf = Is(FlatMapWidget.Around) },
                O("driven") with { ShowIf = Is(FlatMapWidget.Strip, FlatMapWidget.Lanes, FlatMapWidget.Profile, FlatMapWidget.Bar, FlatMapWidget.Ring) },
                O("pulse"),
                O("lapColors") with { ShowIf = Is(FlatMapWidget.Around) },
                O("bend") with { ShowIf = Is(FlatMapWidget.Profile) },
                O("bendBy") with { ShowIf = Is(FlatMapWidget.Profile) },
                O("upright") with { ShowIf = Is(FlatMapWidget.Bar) },
                O("dotSize") with { ShowIf = Is(FlatMapWidget.Bar) }),
            new("you", "Your car", HudTab.Layout, true, O("myColor"), O("trail"), O("trailLength") with { ShowIf = o => o.Bool("trail") }, O("trailColor") with { ShowIf = o => o.Bool("trail") }),
            MapColorRules.CarColors(o => o.Choice("style") != FlatMapWidget.Around),
            MapColorRules.Rules,
            MapColorRules.FriendsGroup,
            new("track", "Track", HudTab.Layout, true, O("trackWidth"), O("edgeWidth"), O("trackLook"),
                O("trackColor") with { ShowIf = MapTrackLook.Picking }, O("edgeColor") with { ShowIf = o => MapTrackLook.Picking(o) && o.Number("edgeWidth") > 0 }, O("startLine")),
            new("cars", "Classes shown", HudTab.Content, true, new ClassFilterSetting() { ShowIf = Is(FlatMapWidget.Lanes) }),
        },
    };
}
