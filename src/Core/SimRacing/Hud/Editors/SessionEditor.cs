using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class SessionEditor
{
    public static readonly HudEditorDef Def = new()
    {
        ContentTitle = "Shows",
        Groups = new HudGroup[]
        {
            new("style", "Style", HudTab.Layout, true, O("style")),
            new("main", null, HudTab.Layout, true, O("titleRow"), O("progress") with { ShowIf = o => o.Choice("style") is not (Widgets.SessionWidget.RingStyle or Widgets.SessionWidget.TrackStyle) }, O("status")),
            new("fields", "Shows", HudTab.Content, true, new PickerSetting("fields", new HudCategory[]
            {
                new("Time", "remain", "lapsleft", "elapsed", "clock", "finish", "start"),
                new("Race", "lap", "pos", "cpos", "phase", "inc", "irchange", "pitwindow"),
                new("Driving", "offtracks", "consistency"),
                new("Track", "track", "temps", "trend"),
            })),
            new("clock", "Clock", HudTab.Content, true,
                O(Widgets.SessionWidget.ClockFromKey) with { ShowIf = o => o.Columns("fields").Contains("clock") },
                O(Widgets.SessionWidget.ClockHoursKey) with { ShowIf = o => o.Columns("fields").Contains("clock") || o.Columns("fields").Contains("finish") }),
        },
        Regions = new Dictionary<string, string> { ["progress"] = "progress" },
    };
}
