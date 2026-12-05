using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal sealed record FriendsSetting() : HudSetting("friendsList")
{
    public override IReadOnlyList<string> Keys => Array.Empty<string>();
}

internal static class RowLooksSettings
{
    public const string Page = "Row looks";

    private static Func<HudOptions, bool> And(Func<HudOptions, bool> a, string key) => o => a(o) && o.Bool(key);

    public static HudGroup[] Groups(Func<HudOptions, bool> table) => new HudGroup[]
    {
        new("moves", "Position changes", HudTab.Layout, true,
            O(RowLooks.Slide.Key) with { ShowIf = table },
            O(RowLooks.SlideSpeed.Key) with { ShowIf = And(table, RowLooks.Slide.Key) },
            O(RowLooks.PassFlash.Key) with { ShowIf = table },
            O(RowLooks.FlashSeconds.Key) with { ShowIf = And(table, RowLooks.PassFlash.Key) },
            O(RowLooks.PlaceBadge.Key) with { ShowIf = o => table(o) && o.Columns("columns").Contains("name") },
            O(RowLooks.BadgeSeconds.Key) with { ShowIf = o => table(o) && o.Columns("columns").Contains("name") && o.Bool(RowLooks.PlaceBadge.Key) },
            O(RowLooks.PitFade.Key) with { ShowIf = table },
            O(RowLooks.BestSweep.Key) with { ShowIf = table }) { Page = Page },
        new("rowcolors", "Row colors", HudTab.Layout, true,
            O(RowLooks.RowTint.Key) with { ShowIf = table },
            O(RowLooks.PitRows.Key) with { ShowIf = table },
            O(RowLooks.Friends.Key) with { ShowIf = table },
            new FriendsSetting { ShowIf = And(table, RowLooks.Friends.Key), Label = "Friends", Help = "Car numbers or names, separated by commas. One list for the whole overlay: maps, relative, standings and horizontal standings" },
            O(RowLooks.FriendColor.Key) with { ShowIf = And(table, RowLooks.Friends.Key) }) { Page = Page },
        new("lapped", "Lapped cars", HudTab.Layout, true,
            O(RowLooks.LapColors.Key),
            O(RowLooks.LapLook.Key) with { ShowIf = And(table, RowLooks.LapColors.Key) },
            O(RowLooks.LapPattern.Key) with { ShowIf = And(table, RowLooks.LapColors.Key) },
            O(RowLooks.LapAheadColor.Key) with { ShowIf = o => o.Bool(RowLooks.LapColors.Key) && !(table(o) && o.Choice(RowLooks.LapLook.Key) == RowLooks.LapDim) },
            O(RowLooks.LapBehindColor.Key) with { ShowIf = o => o.Bool(RowLooks.LapColors.Key) && !(table(o) && o.Choice(RowLooks.LapLook.Key) == RowLooks.LapDim) }) { Page = Page },
        new("gapcolors", "Gap colors", HudTab.Layout, true,
            O(RowLooks.GapFade.Key),
            O(RowLooks.GapNear.Key) with { ShowIf = o => o.Bool(RowLooks.GapFade.Key) },
            O(RowLooks.GapFar.Key) with { ShowIf = o => o.Bool(RowLooks.GapFade.Key) }) { Page = Page },
        new("myrowlook", "Your row", HudTab.Layout, true,
            FieldSettings.MyRow,
            O(RowLooks.MyColor.Key) with { ShowIf = o => table(o) && o.Bool("highlightMe") },
            O(RowLooks.MyGlow.Key) with { ShowIf = table },
            O(RowLooks.MyText.Key) with { ShowIf = table }) { Page = Page },
    };
}
