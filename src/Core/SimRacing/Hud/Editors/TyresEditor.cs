using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class TyresEditor
{
    private static bool Look(HudOptions o, params string[] looks) => looks.Contains(o.Choice("look"));

    private static bool Window(HudOptions o) => o.Bool("pressure") && o.Bool("window");

    private static bool Outline(HudOptions o) => Look(o, TyresWidget.OutlineLook);

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("look"), O("titleRow"),
                O("tireColor") with { ShowIf = o => Look(o, TyresWidget.OutlineLook) && o.Bool("temps") && o.Bool("wear") },
                O("tempShape") with { ShowIf = o => Look(o, TyresWidget.RingsLook, TyresWidget.StripLook) && o.Bool("temps") }),
            new("shows", "Shows", HudTab.Layout, true, new TogglesSetting("shows", "Each corner shows", new[] { "pressure", "temps", "wear" }), O("source"), O("key") with { ShowIf = o => o.Bool("temps") },
                O("stint")),
            new("car", "Car outline", HudTab.Layout, false, O("carPaint") with { ShowIf = Outline }, O("carColor") with { ShowIf = o => Outline(o) && o.Choice("carPaint") == TyresWidget.PaintPick },
                O("outlineTemps") with { ShowIf = o => Outline(o) && o.Bool("temps") && !(o.Bool("wear") && o.Choice("tireColor") == "wear") }),
            new("scale", "Temperature colors", HudTab.Layout, false, O("tempScale") with { ShowIf = o => o.Bool("temps") },
                O("tempColor") with { ShowIf = o => o.Bool("temps") && o.Choice("tempScale") == TyreHeat.One }),
            new("limits", "Temperature limits", HudTab.Layout, false, O("low") with { ShowIf = o => o.Bool("temps") }, O("high") with { ShowIf = o => o.Bool("temps") }),
            new("tread", "Tread", HudTab.Layout, false, O("wearShow") with { ShowIf = o => o.Bool("wear") }),
            new("window", "Pressure targets", HudTab.Layout, false, O("window") with { ShowIf = o => o.Bool("pressure") },
                O("windowLow") with { ShowIf = Window }, O("windowHigh") with { ShowIf = Window },
                O("rearWindow") with { ShowIf = Window },
                O("rearLow") with { ShowIf = o => Window(o) && o.Bool("rearWindow") }, O("rearHigh") with { ShowIf = o => Window(o) && o.Bool("rearWindow") },
                O("windowFar") with { ShowIf = Window }),
        },
    };
}
