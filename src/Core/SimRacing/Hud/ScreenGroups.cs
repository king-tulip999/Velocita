using System.Drawing;
using Core.Config;

namespace Core.SimRacing.Hud;

internal static class ScreenGroups
{
    public const int Count = 4;

    public static string Name(int group) => group is > 0 and <= Count ? ((char)('A' + group - 1)).ToString() : "None";

    public static bool Mates(HudWidgetConfig me, HudWidgetConfig other) =>
        !ReferenceEquals(me, other) && me.ScreenGroup > 0 && me.ScreenGroup == other.ScreenGroup && other.Enabled && !other.Locked;

    public static RectangleF Follow(RectangleF leadBefore, RectangleF leadAfter, RectangleF mate)
    {
        if (leadBefore.Width <= 0) return mate;
        float k = leadAfter.Width / leadBefore.Width;
        if (!float.IsFinite(k) || k <= 0) k = 1;
        return new RectangleF(leadAfter.X + (mate.X - leadBefore.X) * k, leadAfter.Y + (mate.Y - leadBefore.Y) * k, mate.Width * k, mate.Height * k);
    }

    public static string Members(HudWidgetConfig me, IEnumerable<HudWidgetConfig> widgets, Func<HudWidgetConfig, string> name)
    {
        if (me.ScreenGroup <= 0) return "";
        var names = new List<string>();
        bool locked = false;
        foreach (var o in widgets)
        {
            if (ReferenceEquals(o, me) || o.ScreenGroup != me.ScreenGroup || !o.Enabled) continue;
            if (o.Locked) locked = true;
            else names.Add(name(o));
        }
        string group = "Group " + Name(me.ScreenGroup);
        if (names.Count == 0) return locked ? $"{group}: the others in it are locked" : $"{group}: pick the same group on another widget";
        return $"{group} with {string.Join(", ", names)}" + (locked ? ". Locked widgets stay put" : "");
    }
}
