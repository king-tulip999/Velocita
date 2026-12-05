using System.Drawing;
using System.Drawing.Drawing2D;

namespace Core.SimRacing.Hud.Widgets;

internal static class ElementIcons
{
    public const float W = 60, H = 30;

    public static bool Has(string kind) => HudElements.Is(kind);

    public static void Draw(HudPainter p, string kind)
    {
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        try { Paint(new Ink(p), kind[(kind.IndexOf('.') + 1)..]); }
        finally { p.G.Restore(state); }
    }

    private sealed class Ink(HudPainter p)
    {
        public readonly HudPainter P = p;
        public Color Dark => P.Raised(0.14);
        public Color Light => P.P.Heading;
        public Color Mid => P.P.Muted;
        public Color Accent => P.P.Accent;
        public Color Good => P.P.Good;
        public Color Warn => P.P.Warn;
        public Color Bad => P.P.Danger;
        public Color Purple => P.P.Fastest;
        public Color Blue => P.P.Slate;
        public Color Me => P.Solid(P.P.Player);

        public void Box(float x, float y, float w, float h, Color c, float r = 1.5f) => P.Fill(new RectangleF(x, y, w, h), c, r);

        public void Ring(float cx, float cy, float r, Color c, float width) => P.G.DrawEllipse(P.FlatPen(c, width), cx - r, cy - r, r * 2, r * 2);

        public void Dot(float cx, float cy, float r, Color c) => P.G.FillEllipse(P.Brush(c), cx - r, cy - r, r * 2, r * 2);

        public void Lines(Color c, float width, params float[] xy)
        {
            var pts = new PointF[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
            P.G.DrawLines(P.FlatPen(c, width), pts);
        }

        public void Shape(Color c, params float[] xy)
        {
            var pts = new PointF[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
            P.G.FillPolygon(P.Brush(c), pts);
        }

        public void Word(string text, float cx, float cy, float size, Color c)
        {
            var font = P.Font(size, true);
            float w = P.Measure(text, font) + 4;
            P.Text(text, font, c, new RectangleF(cx - w / 2, cy - size, w, size * 2), HAlign.Center, ellipsis: false);
        }
    }

    private static void Paint(Ink k, string kind)
    {
        switch (kind)
        {
            case "value": k.Word("23.1", 30, 15, 13, k.Light); break;
            case "title":
                k.Box(2, 9, 56, 12, k.Dark, 2); k.Box(5, 12, 2, 6, k.Accent, 1); k.Box(10, 13, 18, 4, k.Light, 1); k.Box(40, 13, 14, 4, k.Mid, 1); break;
            case "text": k.Word("Aa", 30, 15, 12, k.Light); break;
            case "panel": k.Box(10, 5, 40, 20, k.Dark, 4); break;
            case "line": k.Box(4, 14, 52, 2, k.Mid, 1); break;
            case "session":
                k.Box(2, 10, 56, 10, k.Dark, 2); k.Box(5, 12, 2, 6, k.Accent, 1); k.Box(10, 13, 14, 4, k.Light, 1); k.Box(36, 13, 18, 4, k.Mid, 1); break;
            case "clock": k.Word("30:59", 30, 15, 12, k.Light); break;
            case "delta":
                k.Box(4, 10, 52, 8, k.Dark, 2); k.Box(18, 10, 12, 8, k.Good, 0); k.Box(29, 7, 2, 14, k.Light, 0); break;
            case "graph":
                k.Lines(k.Mid, 1, 2, 15, 58, 15); k.Lines(k.Good, 2, 2, 15, 14, 12, 26, 18, 38, 10, 50, 13, 58, 9); break;
            case "laptimes":
                for (int i = 0; i < 3; i++) { k.Box(4, 5 + i * 8, 12, 4, k.Mid, 1); k.Box(32, 5 + i * 8, 24, 4, i == 2 ? k.Purple : k.Light, 1); }
                break;
            case "sectors":
                k.Box(3, 9, 16, 12, k.Purple, 2); k.Box(22, 9, 16, 12, k.Good, 2); k.Box(41, 9, 16, 12, k.Dark, 2); break;
            case "laphistory":
                for (int i = 0; i < 4; i++) { k.Box(4, 3 + i * 6.5f, 10, 4, k.Mid, 1); k.Box(18, 3 + i * 6.5f, 24, 4, i == 1 ? k.Purple : k.Light, 1); }
                break;
            case "spread":
                k.Lines(k.Dark, 1, 4, 21, 56, 21); k.Box(4, 5, 14, 4, k.Purple, 1); k.Box(23, 5, 14, 4, k.Light, 1); k.Box(42, 5, 14, 4, k.Warn, 1);
                k.Dot(12, 21, 2.5f, k.Purple); k.Dot(22, 21, 2.5f, k.Accent); k.Dot(30, 21, 2.5f, k.Accent); k.Dot(44, 21, 2.5f, k.Accent); break;
            case "gear":
                k.P.G.DrawArc(k.P.FlatPen(k.Accent, 3), 17, 2, 26, 26, 135, 270); k.Word("4", 30, 15, 11, k.Light); break;
            case "shift":
                for (int i = 0; i < 8; i++) k.Box(3 + i * 7, 11, 5, 8, i < 4 ? k.Good : i < 6 ? k.Warn : k.Bad, 1);
                break;
            case "pedals":
                k.Box(14, 4, 7, 22, k.Dark, 1); k.Box(26, 4, 7, 22, k.Dark, 1); k.Box(26, 16, 7, 10, k.Bad, 1); k.Box(38, 4, 7, 22, k.Good, 1); break;
            case "trace":
                k.Lines(k.Good, 2, 2, 24, 14, 6, 26, 6, 32, 24, 44, 8, 58, 8); k.Lines(k.Bad, 2, 2, 26, 26, 26, 30, 12, 34, 26, 58, 26); break;
            case "steer":
                k.Ring(30, 15, 12, k.Mid, 3); k.Lines(k.Mid, 2.5f, 18, 15, 42, 15); k.Lines(k.Mid, 2.5f, 30, 15, 30, 27); k.Dot(30, 15, 3.5f, k.Mid);
                k.P.G.DrawArc(k.P.FlatPen(k.Accent, 3), 18, 3, 24, 24, 255, 30); break;
            case "tyres":
                k.Box(14, 3, 13, 11, k.Good, 2); k.Box(33, 3, 13, 11, k.Warn, 2); k.Box(14, 17, 13, 11, k.Good, 2); k.Box(33, 17, 13, 11, k.Blue, 2); break;
            case "gforce":
                k.Ring(30, 15, 13, k.Mid, 1); k.Ring(30, 15, 6, k.Dark, 1); k.Dot(36, 11, 3, k.Accent); break;
            case "fuelbar":
                k.Box(4, 6, 14, 4, k.Mid, 1); k.Box(36, 6, 20, 4, k.Light, 1); k.Box(4, 15, 52, 9, k.Dark, 2); k.Box(4, 15, 34, 9, k.Good, 2); break;
            case "controls":
                for (int i = 0; i < 4; i++) k.Box(4 + i * 13.5f, 8, 11, 14, i == 1 ? k.Accent : k.Dark, 2);
                break;
            case "ers":
                k.P.G.DrawRectangle(k.P.FlatPen(k.Mid, 2), 6, 9, 44, 12); k.Box(9, 12, 26, 6, k.Warn, 0); k.Box(50, 12, 3, 6, k.Mid, 0); break;
            case "radar":
                k.Box(6, 4, 6, 22, k.Bad, 2); k.Box(48, 4, 6, 22, k.Dark, 2); k.Box(26, 7, 8, 16, k.Accent, 3); break;
            case "position": k.Word("P2", 30, 15, 13, k.Light); break;
            case "gaps":
            case "battle":
                k.Box(4, 5, 52, 8, k.Dark, 2); k.Box(4, 5, 3, 8, k.P.P.Attack, 1); k.Box(10, 7, 22, 4, k.Light, 1); k.Box(44, 7, 9, 4, k.P.P.Attack, 1);
                k.Box(4, 17, 52, 8, k.Dark, 2); k.Box(4, 17, 3, 8, k.P.P.Defend, 1); k.Box(10, 19, 22, 4, k.Light, 1); k.Box(44, 19, 9, 4, k.P.P.Defend, 1);
                if (kind == "battle") { k.Shape(k.Good, 38, 11, 42, 11, 40, 7); k.Shape(k.Bad, 38, 19, 42, 19, 40, 23); }
                break;
            case "nearby":
                for (int i = 0; i < 4; i++) { k.Box(4, 3 + i * 6.5f, 52, 5, i == 2 ? k.Me : k.Dark, 1); k.Box(4, 3 + i * 6.5f, 2, 5, k.Blue, 0); }
                break;
            case "standings":
                k.Box(4, 2, 20, 3, k.Mid, 1);
                for (int i = 0; i < 3; i++) { k.Box(4, 8 + i * 7, 3, 5, k.Good, 0); k.Box(9, 8 + i * 7, 47, 5, i == 1 ? k.Me : k.Dark, 1); }
                break;
            case "hstandings":
                k.Box(2, 9, 56, 12, k.Dark, 2);
                for (int i = 0; i < 4; i++) { k.Box(4 + i * 14, 11, 11, 8, i == 1 ? k.Me : k.Dark, 1); k.Box(4 + i * 14, 19, 11, 1.5f, i < 2 ? k.Warn : k.Blue, 0); }
                break;
            case "traffic":
                k.Box(2, 8, 56, 14, k.Dark, 2); k.Box(4, 10, 12, 10, k.Warn, 2); k.Box(20, 13, 24, 4, k.Light, 1); k.Box(48, 13, 7, 4, k.Light, 1); break;
            case "incidents":
                k.Box(14, 3, 32, 4, k.Mid, 1); k.Word("4x", 30, 15, 9, k.Warn); k.Box(4, 22, 52, 4, k.Dark, 2); k.Box(4, 22, 14, 4, k.Warn, 2); break;
            case "alerts":
                k.Box(2, 8, 56, 14, k.Dark, 2); k.Box(2, 8, 3, 14, k.Warn, 1); k.Box(9, 13, 34, 4, k.Light, 1); break;
            case "overtake":
                k.Box(4, 8, 52, 14, k.Bad, 2); k.Shape(k.Light, 8, 15, 14, 11, 14, 19); k.Box(20, 13, 26, 4, k.Light, 1); break;
            case "rejoin":
                k.Box(8, 6, 44, 18, k.Good, 3); k.Word("GO", 30, 15, 9, k.P.P.Bg); break;
            case "flag":
                k.Lines(k.Mid, 2, 18, 4, 18, 27); k.Shape(k.Warn, 18, 5, 42, 5, 42, 17, 18, 17); break;
            case "limiter":
                k.Box(6, 8, 48, 14, k.Dark, 3); k.Dot(13, 15, 3, k.Warn); k.Box(19, 13, 30, 4, k.Light, 1); break;
            case "wind":
                k.Ring(30, 15, 12, k.Mid, 1.5f); k.Lines(k.Accent, 2, 36, 9, 24, 21); k.Shape(k.Accent, 22, 23, 23, 17, 28, 22); break;
            case "weather":
                k.Dot(24, 12, 6, k.Warn); k.Shape(k.Light, 18, 26, 44, 26, 46, 21, 41, 17, 34, 15, 28, 18, 20, 20); break;
            case "image":
                k.Box(14, 4, 32, 22, k.Dark, 2); k.Shape(k.Mid, 16, 24, 26, 12, 34, 24); k.Shape(k.Light, 28, 24, 36, 16, 44, 24); k.Dot(38, 10, 2.5f, k.Warn); break;
            case "stopwatch":
                k.Ring(30, 16, 10, k.Mid, 2); k.Box(28, 2, 4, 3, k.Mid, 1); k.Lines(k.Accent, 2, 30, 16, 30, 9); break;
            case "countdown":
                k.Ring(30, 15, 11, k.Dark, 3); k.P.G.DrawArc(k.P.FlatPen(k.Warn, 3), 19, 4, 22, 22, -90, 250); k.Word("3", 30, 15, 9, k.Light); break;
            case "target":
                k.Ring(30, 15, 11, k.Mid, 1.5f); k.Ring(30, 15, 6, k.Mid, 1.5f); k.Dot(30, 15, 2.5f, k.Good); k.Dot(37, 10, 2, k.Bad); break;
            case "ghost":
                k.Word("212", 18, 15, 10, k.Light); k.Word("214", 43, 15, 10, k.Purple); break;
            case "badge":
                k.Box(3, 9, 16, 12, k.Light, 2); k.Box(3, 9, 2, 12, k.Accent, 1); k.Box(22, 11, 16, 8, k.Blue, 4); k.Box(41, 11, 16, 8, k.Good, 2); break;
            case "ticker":
                k.Box(2, 10, 56, 10, k.Dark, 2); k.Box(4, 13, 8, 4, k.Light, 1); k.Box(16, 13, 18, 4, k.Light, 1); k.Box(39, 13, 16, 4, k.Mid, 1); break;
            case "gauge":
                k.P.G.DrawArc(k.P.FlatPen(k.Dark, 3), 16, 2, 28, 28, 135, 270); k.P.G.DrawArc(k.P.FlatPen(k.Accent, 3), 16, 2, 28, 28, 135, 170);
                k.P.G.DrawArc(k.P.FlatPen(k.Bad, 3), 16, 2, 28, 28, 365, 40); k.Lines(k.Bad, 2, 30, 16, 37, 7); k.Dot(30, 16, 2.5f, k.Bad); break;
            case "bar":
                for (int i = 0; i < 8; i++) k.Box(4 + i * 6.6f, 11, 5, 8, i < 4 ? k.Good : i < 6 ? k.Warn : i < 7 ? k.Bad : k.Dark, 1);
                break;
            case "formula": k.Word("a+b", 30, 15, 12, k.Accent); break;
            case "record":
                k.Box(3, 8, 16, 14, k.Dark, 2); k.Box(22, 8, 16, 14, k.Dark, 2); k.Box(41, 8, 16, 14, k.Dark, 2);
                k.Box(6, 13, 10, 4, k.Blue, 1); k.Box(25, 13, 10, 4, k.Light, 1); k.Box(44, 13, 10, 4, k.Warn, 1); break;
            case "plot":
                k.Lines(k.Accent, 2, 2, 20, 12, 12, 22, 16, 34, 6, 46, 12, 58, 8); k.Lines(k.Warn, 1.5f, 2, 26, 16, 22, 30, 25, 44, 19, 58, 22); break;
            case "lapchart":
                k.Lines(k.Purple, 1.5f, 2, 22, 10, 8, 20, 8, 26, 24, 38, 6, 50, 6, 56, 20); k.Lines(k.Accent, 2, 2, 23, 10, 10, 20, 10, 27, 25, 36, 9); k.Lines(k.Mid, 1, 36, 3, 36, 27); break;
            case "histogram":
                { float[] hs = { 4, 9, 16, 22, 14, 7, 3 }; for (int i = 0; i < hs.Length; i++) k.Box(6 + i * 7, 27 - hs[i], 6, hs[i], k.Accent, 1); }
                break;
            case "icon":
                k.Shape(k.Warn, 30, 4, 43, 26, 17, 26); k.Lines(k.P.P.Bg, 2, 30, 11, 30, 19); k.Dot(30, 22.5f, 1.3f, k.P.P.Bg); break;
            case "lights":
                for (int i = 0; i < 8; i++) k.Dot(6 + i * 6.9f, 15, 2.8f, i < 5 ? k.Accent : k.Dark);
                break;
            default: k.Box(10, 5, 40, 20, k.Dark, 4); break;
        }
    }
}
