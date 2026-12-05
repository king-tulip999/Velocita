using Core.SimRacing.Hud.Editors;

namespace Core.SimRacing.Hud.Widgets;

internal static class ClassSwitch
{
    public const string HotkeyId = "hud.classes";

    private static volatile bool _flipped;

    public static bool Flipped => _flipped;

    public static void Flip() => _flipped = !_flipped;

    internal static void Reset() => _flipped = false;

    public static bool Applies(string kind) => kind is "standings";

    public static string Scope(string kind, string scope) => !_flipped || !Applies(kind) ? scope : Swap(scope);

    internal static string Swap(string scope) => scope == HudClassFilter.All ? HudClassFilter.Mine : HudClassFilter.All;
}
