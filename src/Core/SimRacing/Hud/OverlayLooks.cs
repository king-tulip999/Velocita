using System.Drawing;
using Core.Config;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud;

internal static class OverlayLooks
{
    private static string? _drivingClass;

    public static string? DrivingClass
    {
        get => Volatile.Read(ref _drivingClass);
        set => Volatile.Write(ref _drivingClass, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public static readonly Color SafeGood = Color.FromArgb(255, 0x56, 0xB4, 0xE9), SafeWarn = Color.FromArgb(255, 0xF0, 0xE4, 0x42),
        SafeDanger = Color.FromArgb(255, 0xF0, 0x8A, 0x24);

    private static readonly object Gate = new();
    private static readonly Dictionary<(HudPalette Basis, bool Safe, int Accent), HudPalette> Made = new();

    public static Color? ClassAccent(HudAppearance look, string? carClass)
    {
        if (carClass is null || look.ClassAccents is not { Count: > 0 } list) return null;
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            if (a.Class.Length > 0 && SessionNames.ClassMatches(carClass, a.Class) && HudOptions.ParseColor(a.Color) is { } rgb)
                return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }
        return null;
    }

    public static HudPalette Adjust(HudPalette basis, HudAppearance look) => Adjust(basis, look.ColorBlind, ClassAccent(look, DrivingClass));

    public static HudPalette Adjust(HudPalette basis, bool colorBlind, Color? accent)
    {
        if (basis.Night || !colorBlind && accent is null) return basis;
        var key = (basis, colorBlind, accent?.ToArgb() ?? 0);
        lock (Gate)
        {
            if (Made.TryGetValue(key, out var known)) return known;
            if (Made.Count >= 32) Made.Clear();
            var p = basis.Copy();
            if (accent is { } a) UseAccent(p, basis, a);
            if (colorBlind) UseSafeStatus(p, basis);
            Made[key] = p;
            return p;
        }
    }

    private static void UseAccent(HudPalette p, HudPalette basis, Color a)
    {
        var lift = basis.Dark ? Color.White : Color.Black;
        var text = HudPalette.Mix(a, lift, 0.2);
        var soft = HudPalette.Mix(a, basis.Bg, 0.82);
        Color Swap(Color c) => c.ToArgb() == basis.Accent.ToArgb() ? a : c.ToArgb() == basis.AccentText.ToArgb() ? text : c.ToArgb() == basis.AccentSoft.ToArgb() ? soft : c;
        p.Accent = a;
        p.AccentText = text;
        p.AccentSoft = soft;
        p.OnAccent = HudPalette.On(a);
        p.Player = Swap(basis.Player);
        p.PlayerText = basis.Player.ToArgb() == basis.Accent.ToArgb() ? HudPalette.On(a) : basis.PlayerText;
        p.Highlight = basis.Highlight is { } h ? Swap(h) : null;
        p.HighlightEdge = basis.HighlightEdge is { } e ? Swap(e) : null;
    }

    private static void UseSafeStatus(HudPalette p, HudPalette basis)
    {
        var lift = basis.Dark ? Color.White : Color.Black;
        (p.Good, p.GoodText, p.GoodSoft) = Status(SafeGood, lift, basis.Surface);
        (p.Warn, p.WarnText, p.WarnSoft) = Status(SafeWarn, lift, basis.Surface);
        (p.Danger, p.DangerText, p.DangerSoft) = Status(SafeDanger, lift, basis.Surface);
        p.Lapping = HudPalette.Mix(SafeDanger, lift, 0.15);
        p.Lapped = HudPalette.Mix(SafeGood, lift, 0.1);
    }

    private static (Color Main, Color Text, Color Soft) Status(Color c, Color lift, Color surface) =>
        (c, HudPalette.Mix(c, lift, 0.25), HudPalette.Mix(c, surface, 0.78));
}
