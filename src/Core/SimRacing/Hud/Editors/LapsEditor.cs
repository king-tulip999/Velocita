using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class LapsEditor
{
    private static bool Look(HudOptions o, string look) => o.Choice("look") == look;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("look"), O("titleRow"), O("count"), O("fuel"), O("stats"), O("window") with { ShowIf = o => o.Bool("stats") }),
            new("shows", "Shows", HudTab.Layout, true,
                O("top") with { ShowIf = o => Look(o, Widgets.LapsWidget.BarsLook) },
                O("live") with { ShowIf = o => Look(o, Widgets.LapsWidget.BarsLook) },
                O("tags") with { ShowIf = o => !Look(o, Widgets.LapsWidget.SectorsLook) },
                O("optimal") with { ShowIf = o => Look(o, Widgets.LapsWidget.SectorsLook) },
                O("legend") with { ShowIf = o => Look(o, Widgets.LapsWidget.SectorsLook) }),
        },
    };
}
