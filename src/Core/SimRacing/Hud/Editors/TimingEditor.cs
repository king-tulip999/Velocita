using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class TimingEditor
{
    private static bool Look(HudOptions o, params string[] looks) => Array.IndexOf(looks, o.Choice("look")) >= 0;

    private static bool Colored(HudOptions o) => Look(o, "column", "board", "ribbon", "full") || o.Bool("mini") || o.Bool(Widgets.TimingWidget.SectorFlashKey);

    public static readonly HudEditorDef Def = new()
    {
        ContentTitle = "Times",
        Groups = new HudGroup[]
        {
            new("delta", "Delta", HudTab.Layout, true, O("look"), O("titleRow") with { ShowIf = o => Look(o, "trace", "full", "column", "board", "ribbon", "thermo", "ring", "line") }, O("reference"), O("pill") with { ShowIf = o => Look(o, "pill") },
                O("bar") with { ShowIf = o => Look(o, "full", "compact") }, O("range") with { ShowIf = o => Look(o, "thermo", "ring") || Look(o, "compact") && o.Bool("bar") }),
            new("shows", "Shows", HudTab.Layout, true,
                O("words") with { ShowIf = o => Look(o, "trace", "strip", "full", "compact", "thin", "pill", "thermo") },
                O("predicted") with { ShowIf = o => Look(o, "trace", "thin", "thermo") },
                O("lapTiles") with { ShowIf = o => Look(o, "trace") },
                O("graphTags") with { ShowIf = o => Look(o, "trace", "strip") },
                O("metres") with { ShowIf = o => Look(o, "trace", "full", "column", "board", "ribbon", "compact", "thermo", "ring", "line") },
                O("mini"), O(Widgets.TimingWidget.LastGraphKey), O("lapFlash"), O("lapPop") with { ShowIf = o => o.Bool("lapFlash") }),
            Widgets.BestPulseEditor.Group,
            new("sectors", "Sectors", HudTab.Layout, true, O("sectors") with { ShowIf = o => Look(o, "full") },
                O("split") with { ShowIf = o => !Look(o, "compact", "pill", "thermo", "ring") }),
            new("sectorColors", "Sector colors", HudTab.Layout, true, O(Widgets.TimingWidget.SectorFlashKey),
                O(Widgets.TimingWidget.SlowSectorsKey) with { ShowIf = Colored }, O(Widgets.TimingWidget.SectorBestKey) with { ShowIf = Colored },
                O(Widgets.TimingWidget.SectorFasterKey) with { ShowIf = Colored }, O(Widgets.TimingWidget.SectorSlowerKey) with { ShowIf = Colored }),
            new("target", "Target lap", HudTab.Layout, true, O(Widgets.TimingWidget.TargetKey)),
            new("times", "Times", HudTab.Content, true, new PickerSetting("fields", new HudCategory[]
            {
                new("Your laps", "current", "last", "best", "predicted", "theoretical", "consistency", "target"),
                new("Field", "sessionBest", "classBest"),
            }) { ShowIf = o => Look(o, "full") }),
        },
        Regions = new Dictionary<string, string> { ["delta"] = "reference", ["bar"] = "bar", ["sectors"] = "sectors", ["graph"] = "look" },
    };
}
