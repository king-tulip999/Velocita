using System.Collections.Concurrent;
using Core.Config;

namespace Core.SimRacing.Hud.Widgets;

internal static class CustomPages
{
    public static readonly (string Id, string Label)[] Situations =
    {
        ("key", "Only by keybind"),
        ("garage", "In the garage"),
        ("pits", "In the pits"),
        ("track", "On track"),
        ("yellow", "Under yellow"),
        ("off", "After going off"),
        ("last", "In the last laps"),
    };

    private static readonly ConcurrentDictionary<string, int> Flips = new(StringComparer.Ordinal);

    private static volatile string? _editingId;
    private static volatile int _editingPage;

    public static void Flip(string widgetId) => Flips.AddOrUpdate(widgetId, 1, (_, n) => n + 1);

    public static int FlipsOf(string widgetId) => Flips.TryGetValue(widgetId, out var n) ? n : 0;

    public static void Editing(string? widgetId, int page)
    {
        _editingPage = page;
        _editingId = widgetId;
    }

    public static int EditingPage(string widgetId) => _editingId == widgetId ? _editingPage : 0;

    public static int Count(HudWidgetConfig w) => w.Pages is { Count: > 1 } pages ? pages.Count : 1;

    public static bool OnPage(HudWidgetConfig part, int shown) => part.Page <= 0 || part.Page == shown + 1;

    public static string Name(HudWidgetConfig w, int index) =>
        w.Pages is { } pages && index < pages.Count && pages[index].Name.Length > 0 ? pages[index].Name : $"Page {index + 1}";

    public struct State
    {
        public int Manual;
        public int LastAuto;
        public int FlipsSeen;
        public bool Started;

        public int Step(int auto, int flips, int count)
        {
            if (count <= 1) return 0;
            if (!Started)
            {
                Started = true;
                Manual = -1;
                LastAuto = auto;
                FlipsSeen = flips;
            }
            if (auto != LastAuto)
            {
                LastAuto = auto;
                Manual = -1;
            }
            int shown = Shown(auto, count);
            if (flips != FlipsSeen)
            {
                int steps = flips - FlipsSeen;
                FlipsSeen = flips;
                Manual = ((shown + steps) % count + count) % count;
                shown = Manual;
            }
            return shown;
        }

        private readonly int Shown(int auto, int count) => Manual >= 0 && Manual < count ? Manual : auto >= 0 && auto < count ? auto : 0;
    }

    public static int AutoPage(HudWidgetConfig w, HudView v)
    {
        if (w.Pages is not { Count: > 1 } pages) return -1;
        for (int i = 0; i < pages.Count; i++)
            if (pages[i].When is { } when && PartRules.Test(when, "", false, 0, v)) return i;
        return -1;
    }
}
