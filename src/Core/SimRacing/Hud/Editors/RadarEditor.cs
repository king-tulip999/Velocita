using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class RadarEditor
{
    private static bool Round(HudOptions o) => Widgets.RadarWidget.Round(o);

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("range"), O("distances") with { ShowIf = o => !Round(o) },
                O("tickLabels") with { ShowIf = o => !Round(o) }, O("rings") with { ShowIf = Round }, O("sideMarks"), O("word")),
            new("cars", "Cars", HudTab.Content, true, O("sideLanes") with { ShowIf = Round }, O("offTrack") with { ShowIf = Round }, O("carColors") with { ShowIf = Round },
                O("glow") with { ShowIf = Round }, O("arrows") with { ShowIf = Round }),
        },
    };
}
