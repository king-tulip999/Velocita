using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class MapColorRules
{
    private static bool OwnClass(HudOptions o) => o.Bool("classColors") && o.ColorOf("carColor") is null;

    public static HudGroup CarColors(Func<HudOptions, bool>? classes = null) => new("carColors", "Car colors", HudTab.Layout, true,
        O("carColor"),
        O("classColors") with { ShowIf = o => o.ColorOf("carColor") is null && (classes?.Invoke(o) ?? true) },
        O("class1Color") with { ShowIf = o => OwnClass(o) && (classes?.Invoke(o) ?? true) },
        O("class2Color") with { ShowIf = o => OwnClass(o) && (classes?.Invoke(o) ?? true) },
        O("class3Color") with { ShowIf = o => OwnClass(o) && (classes?.Invoke(o) ?? true) },
        O("class4Color") with { ShowIf = o => OwnClass(o) && (classes?.Invoke(o) ?? true) });

    public static readonly HudGroup Rules = new("colorRules", "Color rules", HudTab.Layout, false,
        O("battleRule"),
        O("battleGap") with { ShowIf = o => o.Bool("battleRule") },
        O("battleColor") with { ShowIf = o => o.Bool("battleRule") },
        O("lapRule"),
        O("lappingColor") with { ShowIf = o => o.Bool("lapRule") },
        O("lappedColor") with { ShowIf = o => o.Bool("lapRule") },
        O("pitRule"),
        O("pitCarColor") with { ShowIf = o => o.Bool("pitRule") });

    public static readonly HudGroup FriendsGroup = new("friends", "Friends", HudTab.Layout, false,
        O("friendRule"),
        O("friendColor") with { ShowIf = o => o.Bool("friendRule") },
        new FriendsSetting { ShowIf = o => o.Bool("friendRule"), Label = "Friends", Help = "Car numbers or names, separated by commas. One list for the whole overlay: maps, relative, standings and horizontal standings" });
}
