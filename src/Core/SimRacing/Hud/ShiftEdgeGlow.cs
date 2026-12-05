using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Hud.Widgets;

namespace Core.SimRacing.Hud;

internal sealed class ShiftEdgeGlow : IDisposable
{
    private const double PulseHz = 4;
    private readonly HudWindow?[] _strips = new HudWindow?[4];
    private readonly Rectangle[] _rects = new Rectangle[4];
    private RectangleF _screen;
    private Color _color;
    private int _width;
    private bool _shown;
    private readonly long _start = Stopwatch.GetTimestamp();

    public static byte Opacity(double seconds, bool still, bool calm)
    {
        double wave = still ? 0.75 : 0.55 + 0.45 * Math.Sin(seconds * Math.PI * 2 * PulseHz);
        return (byte)Math.Clamp(Math.Round(255 * wave * (calm ? 0.5 : 1)), 0, 255);
    }

    public static void Layout(RectangleF screen, int width, Rectangle[] into)
    {
        int x = (int)Math.Round(screen.X), y = (int)Math.Round(screen.Y), w = (int)Math.Round(screen.Width), h = (int)Math.Round(screen.Height);
        width = Math.Clamp(width, 1, Math.Max(1, Math.Min(w, h) / 4));
        into[0] = new Rectangle(x, y, w, width);
        into[1] = new Rectangle(x, y + h - width, w, width);
        into[2] = new Rectangle(x, y + width, width, Math.Max(1, h - width * 2));
        into[3] = new Rectangle(x + w - width, y + width, width, Math.Max(1, h - width * 2));
    }

    public void Show(HudMonitor monitor, in EdgeGlow glow, Action<HudWindow> stack)
    {
        int width = Math.Max(1, (int)Math.Round(glow.Width * monitor.Scale));
        bool redraw = !_shown || _screen != monitor.Bounds || _color != glow.Color || _width != width;
        if (redraw)
        {
            _screen = monitor.Bounds;
            _color = glow.Color;
            _width = width;
            Layout(_screen, width, _rects);
        }
        byte alpha = Opacity(Stopwatch.GetElapsedTime(_start).TotalSeconds, glow.Still, glow.Calm);
        for (int i = 0; i < _strips.Length; i++)
        {
            var window = _strips[i] ??= new HudWindow("Velocita · shift glow") { ClickThrough = true };
            var rect = _rects[i];
            if (redraw) Paint(window.Surface(rect.Size), rect.Size, i, glow.Color);
            if (!window.Visible) { window.Show(); stack(window); }
            window.Present(rect.Location, alpha);
        }
        _shown = true;
    }

    internal static void Paint(Graphics g, Size size, int side, Color color)
    {
        g.ResetTransform();
        g.Clear(Color.Transparent);
        var area = new Rectangle(Point.Empty, size);
        var (from, to) = side switch
        {
            0 => (new PointF(0, 0), new PointF(0, size.Height)),
            1 => (new PointF(0, size.Height), new PointF(0, 0)),
            2 => (new PointF(0, 0), new PointF(size.Width, 0)),
            _ => (new PointF(size.Width, 0), new PointF(0, 0)),
        };
        using var brush = new LinearGradientBrush(from, to, Color.FromArgb(0, color), Color.FromArgb(230, color));
        brush.SetSigmaBellShape(0, 1);
        g.FillRectangle(brush, area);
    }

    public void Hide()
    {
        if (!_shown) return;
        _shown = false;
        foreach (var w in _strips)
            if (w is { Visible: true }) w.Hide();
    }

    public void Dispose()
    {
        for (int i = 0; i < _strips.Length; i++)
        {
            _strips[i]?.Dispose();
            _strips[i] = null;
        }
        _shown = false;
    }
}
