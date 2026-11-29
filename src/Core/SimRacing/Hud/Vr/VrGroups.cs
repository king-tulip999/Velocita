using Core.Config;

namespace Core.SimRacing.Hud.Vr;

internal static class VrGroups
{
    public const int Count = 4;

    public static string Name(int group) => group is > 0 and <= Count ? ((char)('A' + group - 1)).ToString() : "None";

    public static int Next(int group) => (Math.Clamp(group, 0, Count) + 1) % (Count + 1);

    public static bool Grouped(HudWidgetConfig w) => w.VrGroup > 0 && w.Vr != HudVrPlacement.Off;

    public static bool Mates(HudWidgetConfig a, HudWidgetConfig b) =>
        !ReferenceEquals(a, b) && Grouped(a) && a.VrGroup == b.VrGroup && a.Vr == b.Vr && b.VrWidth > 0;

    public static List<HudWidgetConfig> MatesOf(HudWidgetConfig me, IEnumerable<HudWidgetConfig>? widgets) =>
        widgets is null ? new() : widgets.Where(o => Mates(me, o)).ToList();

    public static void Shift(HudWidgetConfig me, IEnumerable<HudWidgetConfig>? widgets, double dx, double dy, double dDistance)
    {
        if (dx == 0 && dy == 0 && dDistance == 0) return;
        foreach (var o in MatesOf(me, widgets))
        {
            o.VrX += dx;
            o.VrY += dy;
            o.VrDistance += dDistance;
            o.Clamp();
        }
    }

    public static void Rotate(HudWidgetConfig me, IEnumerable<HudWidgetConfig>? widgets, double oldTurn, double oldTilt)
    {
        var mates = MatesOf(me, widgets);
        if (mates.Count == 0) return;
        var all = mates.Prepend(me).ToList();
        var c = Middle(all);
        var from = VrPlacement.Matrix(0, 0, 0, oldTurn, oldTilt);
        var to = VrPlacement.Matrix(0, 0, 0, me.VrTurn, me.VrTilt);
        foreach (var w in all)
        {
            var p = Position(w);
            double vx = p.X - c.X, vy = p.Y - c.Y, vz = p.Z - c.Z;
            double lx = from[0] * vx + from[4] * vy + from[8] * vz;
            double ly = from[1] * vx + from[5] * vy + from[9] * vz;
            double lz = from[2] * vx + from[6] * vy + from[10] * vz;
            w.VrX = c.X + to[0] * lx + to[1] * ly + to[2] * lz;
            w.VrY = c.Y + to[4] * lx + to[5] * ly + to[6] * lz;
            w.VrDistance = -(c.Z + to[8] * lx + to[9] * ly + to[10] * lz);
            w.VrTurn = me.VrTurn;
            w.VrTilt = me.VrTilt;
            w.Clamp();
        }
    }

    public static bool FaceTogether(HudWidgetConfig me, IEnumerable<HudWidgetConfig>? widgets)
    {
        var mates = MatesOf(me, widgets);
        if (mates.Count == 0) return false;
        var all = mates.Prepend(me).ToList();
        var c = Middle(all);
        var (turn, tilt) = VrPlacement.FacingHead(c.X, c.Y, -c.Z);
        var m = VrPlacement.Matrix(0, 0, 0, turn, tilt);
        double nx = m[2], ny = m[6], nz = m[10];
        double plane = c.X * nx + c.Y * ny + c.Z * nz;
        foreach (var w in all)
        {
            var p = Position(w);
            double along = p.X * nx + p.Y * ny + p.Z * nz;
            if (Math.Abs(along) > 1e-6 && plane / along > 0)
            {
                double k = plane / along;
                w.VrX = p.X * k;
                w.VrY = p.Y * k;
                w.VrDistance = -p.Z * k;
            }
            w.VrTurn = turn;
            w.VrTilt = tilt;
            w.Clamp();
        }
        return true;
    }

    public static string Members(HudWidgetConfig me, IEnumerable<HudWidgetConfig>? widgets, Func<HudWidgetConfig, string> name)
    {
        if (!Grouped(me)) return "Not in a group";
        var names = MatesOf(me, widgets).Select(name).Distinct().ToList();
        string g = "Group " + Name(me.VrGroup);
        if (names.Count == 0) return g + ": pick the same group on another widget";
        return g + " with " + string.Join(" and ", names.Take(2)) + (names.Count > 2 ? $" + {names.Count - 2}" : "");
    }

    private static (double X, double Y, double Z) Position(HudWidgetConfig w) => (w.VrX, w.VrY, -w.VrDistance);

    private static (double X, double Y, double Z) Middle(List<HudWidgetConfig> all)
    {
        double x = 0, y = 0, z = 0;
        foreach (var w in all)
        {
            var p = Position(w);
            x += p.X;
            y += p.Y;
            z += p.Z;
        }
        return (x / all.Count, y / all.Count, z / all.Count);
    }
}
