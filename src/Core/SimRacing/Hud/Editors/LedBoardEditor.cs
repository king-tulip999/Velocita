using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class LedBoardEditor
{
    private static bool Flags(HudOptions o) => o.Choice("show") == "flag";

    private static bool Numbers(HudOptions o) => !Flags(o);

    private static bool Dotted(HudOptions o) => Flags(o) || o.Choice("look") is Widgets.LedBoardWidget.DotsLook or Widgets.LedBoardWidget.FlipLook || o.Choice("frame") != "off" || o.Bool("word");

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("show"),
                O("look") with { ShowIf = Numbers },
                O("dotShape") with { ShowIf = Dotted, Unavailable = (o, id) => id == Widgets.LedBoardWidget.Diamond && Numbers(o) && o.Choice("look") == Widgets.LedBoardWidget.FlipLook ? "Flip dots are round or square" : null },
                O("frame") with { ShowIf = Numbers },
                O("frameColor") with { Label = "Custom color", ShowIf = o => Numbers(o) && o.Choice("frame") == "custom" },
                O("word") with { ShowIf = Numbers }),
            new("numbers", "Animations", HudTab.Layout, true,
                O("change") with { ShowIf = o => Numbers(o) && o.Choice("look") is Widgets.LedBoardWidget.DotsLook or Widgets.LedBoardWidget.SegmentLook },
                O("rev") with { ShowIf = o => o.Choice("show") == "gear" },
                O("limiter") with { ShowIf = o => o.Choice("show") == "gear" },
                O("placeColors") with { ShowIf = o => o.Choice("show") == "pos" },
                O("lastLaps") with { ShowIf = o => o.Choice("show") == "left" }),
            new("flags", "Flags", HudTab.Layout, true, FlagSettings()),
        },
    };

    private static HudSetting[] FlagSettings()
    {
        var list = new List<HudSetting> { O("previewFlag") with { ShowIf = Flags }, O("animate") with { ShowIf = Flags } };
        foreach (var kind in LedFlags.All) list.Add(O(kind.Key) with { ShowIf = Flags, Dropdown = true });
        return list.ToArray();
    }
}
