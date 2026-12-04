using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Core.Theme;

namespace Core.Views;

internal sealed class TopographyBackdrop : Grid
{
    public const string LineKey = "TextMuted";

    private static BitmapSource? _picture;
    private static int _pictureWidth;
    private static Color _pictureLine;
    private static double _pictureAlpha = -1;
    private static readonly object PictureGate = new();
    private static BitmapSource? _pixels;
    private static int _pixelsWidth;
    private static Color _pixelsLine;
    private const int PixelCell = 4;
    private const double PixelAlpha = 0.10;
    private const byte PixelThreshold = 31;
    private const double BootMs = 1600;
    private const double BootFadeMs = 450;
    private static int[] _pixelCells = [];
    private static bool _booted;
    private System.Windows.Threading.DispatcherTimer? _boot;

    public static void Preload(Config.WindowBounds? saved) => LoadInBackground(StartWidth(saved), null);

    private static void LoadInBackground(int width, Action? done)
    {
        var thread = new Thread(() =>
        {
            lock (PictureGate)
                if (_picture is null || _pictureWidth != width) Decode(width);
            done?.Invoke();
            System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();
        }) { IsBackground = true, Name = "Backdrop" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private static int StartWidth(Config.WindowBounds? saved)
    {
        var primary = System.Windows.Forms.Screen.PrimaryScreen;
        if (primary is not { Bounds.Width: > 0 } screen || SystemParameters.PrimaryScreenWidth <= 0) return BackdropLook.MaxDecodeWidth;
        if (saved is { Maximized: true }) return BackdropLook.DecodeWidthFor(screen.Bounds.Width, screen.Bounds.Height);
        double toPixels = screen.Bounds.Width / SystemParameters.PrimaryScreenWidth;
        double width = saved is { Width: > 0 } ? Math.Max(saved.Width, MainWindow.MinWindowWidth) : 1472;
        double height = saved is { Height: > 0 } ? Math.Max(saved.Height, MainWindow.MinWindowHeight) : 820;
        return BackdropLook.DecodeWidthFor(width * toPixels, height * toPixels);
    }

    private readonly Image _image = new() { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly System.Windows.Threading.DispatcherTimer _resized = new(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
    private int _width;

    public TopographyBackdrop()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        SetResourceReference(BackgroundProperty, "WindowBg");
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        Children.Add(_image);
        _resized.Tick += (_, _) => { _resized.Stop(); Refit(); };
        SizeChanged += (_, _) => { _resized.Stop(); _resized.Start(); };
        Loaded += (_, _) => { ThemeManager.Changed -= Apply; ThemeManager.Changed += Apply; _width = WantedWidth(); Apply(); };
        Unloaded += (_, _) => { ThemeManager.Changed -= Apply; _resized.Stop(); _boot?.Stop(); _boot = null; };
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _resized.Stop();
        _resized.Start();
    }

    public static Color Bg => ThemeManager.ColorOf("Bg", Colors.Black);

    public static Color Line => ThemeManager.ColorOf(LineKey, Colors.Gray);

    private ResourceDictionary? _theme;

    public bool Pixel
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (IsLoaded) Apply();
        }
    }

    public void UseTheme(ResourceDictionary? theme)
    {
        if (ReferenceEquals(theme, _theme)) return;
        _theme = theme;
        if (theme?["WindowBg"] is Brush ground) Background = ground;
        else SetResourceReference(BackgroundProperty, "WindowBg");
        if (IsLoaded) Apply();
    }

    private Color Own(string key, Color fallback) => _theme?[key] is SolidColorBrush brush ? brush.Color : fallback;

    private int WantedWidth()
    {
        if (Window.GetWindow(this) is not { ActualWidth: > 0 } window || PresentationSource.FromVisual(this)?.CompositionTarget is not { } target)
            return BackdropLook.MaxDecodeWidth;
        var pixels = target.TransformToDevice.Transform(new Point(window.ActualWidth, window.ActualHeight));
        return BackdropLook.DecodeWidthFor(pixels.X, pixels.Y);
    }

    private void Refit()
    {
        if (!IsLoaded) return;
        int wanted = WantedWidth();
        if (wanted == _width) return;
        _width = wanted;
        var ui = Dispatcher;
        LoadInBackground(wanted, () => ui.BeginInvoke(new Action(() => { if (IsLoaded && _width == wanted) Apply(); })));
    }

    private void Apply()
    {
        int width = _width > 0 ? _width : BackdropLook.MaxDecodeWidth;
        RenderOptions.SetBitmapScalingMode(_image, Pixel ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        if (Pixel)
        {
            var pixels = Pixels(width, Own("NavAccent", ThemeManager.ColorOf("NavAccent", Line)));
            if (pixels is not null && !_booted && Motion.Flourish)
            {
                _booted = true;
                Boot(pixels);
                return;
            }
            if (_boot is null) _image.Source = pixels;
            return;
        }
        var bg = Own("Bg", Bg);
        var line = Own(LineKey, Line);
        double alpha = BackdropLook.LineAlpha(line, bg);
        _image.Source = Picture(width, line, alpha);
    }

    private static BitmapSource? Picture(int width, Color line, double alpha)
    {
        lock (PictureGate)
        {
            if ((_picture is null || _pictureWidth != width) && !Decode(width)) return null;
            if (_picture is { } picture && (_pictureLine != line || _pictureAlpha != alpha))
            {
                _picture = Indexed(picture, line, alpha);
                (_pictureLine, _pictureAlpha) = (line, alpha);
            }
            return _picture;
        }
    }

    private static BitmapSource? Pixels(int width, Color line)
    {
        lock (PictureGate)
        {
            if (_pixels is not null && _pixelsWidth == width && _pixelsLine == line) return _pixels;
            if ((_picture is null || _pictureWidth != width) && !Decode(width)) return null;
            if (_picture is not { } picture) return null;
            int w = picture.PixelWidth, h = picture.PixelHeight;
            var gray = new byte[w * h];
            picture.CopyPixels(gray, w, 0);
            var mask = new byte[w * h];
            var cells = new List<int>();
            for (int cy = 0; cy + PixelCell <= h; cy += PixelCell)
                for (int cx = 0; cx + PixelCell <= w; cx += PixelCell)
                {
                    int sum = 0;
                    for (int y = cy; y < cy + PixelCell; y++)
                        for (int x = cx; x < cx + PixelCell; x++) sum += gray[y * w + x];
                    if (sum / (PixelCell * PixelCell) <= PixelThreshold) continue;
                    cells.Add(cy * w + cx);
                    for (int y = cy; y < cy + PixelCell - 1; y++)
                        for (int x = cx; x < cx + PixelCell - 1; x++) mask[y * w + x] = 255;
                }
            var source = BitmapSource.Create(w, h, 96, 96, PixelFormats.Gray8, null, mask, w);
            _pixels = Indexed(source, line, PixelAlpha);
            _pixelCells = [.. cells];
            (_pixelsWidth, _pixelsLine) = (width, line);
            return _pixels;
        }
    }

    private void Boot(BitmapSource final)
    {
        int w = final.PixelWidth, h = final.PixelHeight;
        var cells = _pixelCells;
        var delays = new double[cells.Length];
        for (int k = 0; k < delays.Length; k++)
        {
            double r = Random.Shared.NextDouble();
            delays[k] = BootMs * (r * r * 0.35 + r * 0.65);
        }
        var levels = new byte[cells.Length];
        var frame = new byte[w * h];
        var bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Indexed8, final.Palette);
        var whole = new Int32Rect(0, 0, w, h);
        _image.Source = bitmap;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) =>
        {
            double t = clock.Elapsed.TotalMilliseconds;
            bool changed = false;
            for (int k = 0; k < cells.Length; k++)
            {
                double x = Math.Clamp((t - delays[k]) / BootFadeMs, 0, 1);
                byte level = (byte)Math.Round(x * x * (3 - 2 * x) * 255);
                if (level == levels[k]) continue;
                levels[k] = level;
                changed = true;
                int top = cells[k];
                for (int y = 0; y < PixelCell - 1; y++)
                    for (int dx = 0; dx < PixelCell - 1; dx++) frame[top + y * w + dx] = level;
            }
            if (changed) bitmap.WritePixels(whole, frame, w, 0);
            if (t < BootMs + BootFadeMs) return;
            timer.Stop();
            if (!ReferenceEquals(_boot, timer)) return;
            _boot = null;
            Apply();
        };
        _boot = timer;
        timer.Start();
    }

    private static BitmapSource Indexed(BitmapSource source, Color line, double alpha)
    {
        var colors = new Color[256];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = Color.FromArgb((byte)Math.Round(i * alpha), line.R, line.G, line.B);
        int width = source.PixelWidth, height = source.PixelHeight;
        var bytes = new byte[width * height];
        source.CopyPixels(bytes, width, 0);
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Indexed8, new BitmapPalette(colors), bytes, width);
        picture.Freeze();
        return picture;
    }

    private static bool Decode(int width)
    {
        try
        {
            var source = new BitmapImage();
            source.BeginInit();
            source.UriSource = new Uri("pack://application:,,,/Core;component/Assets/BackdropLines.png");
            source.DecodePixelWidth = width;
            source.CacheOption = BitmapCacheOption.OnLoad;
            source.EndInit();
            var gray = new FormatConvertedBitmap(source, PixelFormats.Gray8, null, 0);
            gray.Freeze();
            _picture = Indexed(gray, Colors.Black, 0);
            (_pictureWidth, _pictureLine, _pictureAlpha) = (width, Colors.Black, 0);
            return true;
        }
        catch (Exception ex)
        {
            App.LogError(ex);
            return false;
        }
    }
}
