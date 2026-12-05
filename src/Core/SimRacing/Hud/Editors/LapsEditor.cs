using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class LapsEditor
{
    private static bool Look(HudOptions o, string look) => o.Choice("look") == look;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("look"), O("titleRow"), O("count"),
                O("fuel") with { ShowIf = o => Look(o, Widgets.LapsWidget.BarsLook) || Look(o, Widgets.LapsWidget.LastLook) || Look(o, Widgets.LapsWidget.SectorsLook) },
                O("stats") with { ShowIf = o => !Look(o, Widgets.LapsWidget.SparkLook) && (!(Look(o, Widgets.LapsWidget.LapBarsLook) || Look(o, Widgets.LapsWidget.DotsLook)) || o.Bool("top")) },
                O("window") with { ShowIf = o => o.Bool("stats") || o.Bool("band") }),
            new("shows", "Shows", HudTab.Layout, true,
                O("top") with { ShowIf = o => Look(o, Widgets.LapsWidget.BarsLook) || Look(o, Widgets.LapsWidget.LapBarsLook) || Look(o, Widgets.LapsWidget.DotsLook) },
                O("live") with { ShowIf = o => Look(o, Widgets.LapsWidget.BarsLook) },
                O("tags") with { ShowIf = o => Look(o, Widgets.LapsWidget.BarsLook) || Look(o, Widgets.LapsWidget.TrendLook) || Look(o, Widgets.LapsWidget.LastLook) },
                O("band") with { ShowIf = o => Look(o, Widgets.LapsWidget.TrendLook) || Look(o, Widgets.LapsWidget.LapBarsLook) || Look(o, Widgets.LapsWidget.SparkLook) || Look(o, Widgets.LapsWidget.DotsLook) },
                O("optimal") with { ShowIf = o => Look(o, Widgets.LapsWidget.SectorsLook) },
                O("legend") with { ShowIf = o => Look(o, Widgets.LapsWidget.SectorsLook) }),
            Widgets.BestPulseEditor.Group,
        },
    };
}
