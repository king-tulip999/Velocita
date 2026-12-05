using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class RadarEditor
{
    private static bool Round(HudOptions o) => Widgets.RadarWidget.Round(o);

    private static bool Colored(HudOptions o) => o.Choice("style") != Widgets.RadarWidget.SidesStyle;

    private static bool Steps(HudOptions o) => Colored(o) && Widgets.RadarSteps.On(o);

    private static bool Rings(HudOptions o) => Round(o) && o.Bool("rings");

    private static bool Closing(HudOptions o) => Is(o, Widgets.RadarWidget.Lanes) || Round(o);

    private static bool Is(HudOptions o, string style) => o.Choice("style") == style;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("range"),
                O("distances") with { ShowIf = o => Is(o, Widgets.RadarWidget.Lanes) || Is(o, Widgets.RadarWidget.ArcStyle) },
                O("tickLabels") with { ShowIf = o => Is(o, Widgets.RadarWidget.Lanes) },
                O("sideMarks") with { ShowIf = o => Is(o, Widgets.RadarWidget.Lanes) || Round(o) }, O("word"), O("overlap")),
            new("rings", "Distance rings", HudTab.Layout, true, O("rings") with { ShowIf = Round },
                O("ringCount") with { ShowIf = Rings }, O("ringOpacity") with { ShowIf = Rings }),
            new("cars", "Cars", HudTab.Content, true, O("sideLanes") with { ShowIf = Round }, O("offTrack") with { ShowIf = Round },
                O("glow") with { ShowIf = Round }, O("arrows") with { ShowIf = Round },
                O("carShape") with { ShowIf = o => Is(o, Widgets.RadarWidget.Lanes) || Round(o) || Is(o, Widgets.RadarWidget.ArcStyle) }),
            new("carColors", "Car colors", HudTab.Content, true, O("carColors") with { ShowIf = Colored },
                O("closeAt") with { ShowIf = Steps }, O("touchAt") with { ShowIf = Steps },
                O("farColor") with { ShowIf = Steps }, O("closeColor") with { ShowIf = Steps }, O("touchColor") with { ShowIf = Steps }),
            new("closing", "Closing cars", HudTab.Content, true, O("closingArrows") with { ShowIf = Closing },
                O("closingSpeed") with { ShowIf = o => Closing(o) && o.Bool("closingArrows") }),
        },
    };
}
