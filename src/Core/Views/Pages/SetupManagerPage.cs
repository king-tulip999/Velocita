using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Core.Services;

namespace Core.Views.Pages;

internal sealed class SetupManagerPage : UserControl, IPage, IScreenshotStates, IRevealAnchor
{
    private const string SectionId = "setups";

    private readonly AppServices _app;
    private readonly MainWindow _window;
    private readonly StackPanel _body = new() { Margin = new Thickness(23, 0, 23, 23) };
    private readonly ScrollViewer _scroll;
    private readonly SectionView _view;
    private readonly ContentControl _tools = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    private SetupManagerSection? _setups;

    public SetupManagerPage(AppServices app, MainWindow window)
    {
        _app = app;
        _window = window;
        _scroll = new ScrollViewer { Style = Ui.Res<Style>("PageScroll"), Content = Ui.PageFrame(_body), Focusable = false };
        Ui.ChainWheel(_scroll);
        Content = _scroll;
        _view = new SectionView(() => _scroll);
        _view.Heading.Margin = Ui.HeaderMargin;
        _body.Children.Add(_view.Heading);
        _body.Children.Add(_view.Content);
        _view.Add(new SectionDef(SectionId, "iRacing Setup Manager", "", "I.Folder", Build, "simracing.setups",
            () => _setups?.OnShown(), () => _setups?.OnHidden(), _tools));
        _view.Show(SectionId, animate: false);
    }

    private UIElement Build()
    {
        _setups = new SetupManagerSection(_app, _window);
        _tools.Content = _setups.TitleTools;
        return _setups;
    }

    public void OnShown()
    {
        _view.SetActive(true);
        _view.BuildLater(new[] { SectionId });
    }

    public void OnHidden() => _view.SetActive(false);

    public bool Reveal(string anchor)
    {
        bool built = !_view.Built(SectionId);
        if (built) _view.Build(SectionId);
        return built;
    }

    private void WheelCheck()
    {
        _view.Build(SectionId);
        var setups = _view.Host(SectionId)!;
        setups.UpdateLayout();
        var inner = Descendants(setups).OfType<ScrollViewer>().Where(v => v.IsVisible && v.ActualHeight > 40).ToList();
        if (inner.Count == 0) throw new InvalidOperationException("wheel check: no scroll areas in the Setup Manager");
        foreach (var v in inner)
        {
            _scroll.ScrollToTop();
            v.ScrollToTop();
            _scroll.UpdateLayout();
            bool own = v.ScrollableHeight > 0.5;
            double page = _scroll.VerticalOffset, before = v.VerticalOffset;
            var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = PreviewMouseWheelEvent, Source = v };
            v.RaiseEvent(args);
            if (!args.Handled) v.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = MouseWheelEvent, Source = v });
            _scroll.UpdateLayout();
            bool pageMoved = _scroll.VerticalOffset > page + 1, innerMoved = v.VerticalOffset > before + 1;
            if (own ? pageMoved || !innerMoved : !pageMoved && _scroll.ScrollableHeight > 1)
                throw new InvalidOperationException($"wheel check: {(own ? "scrollable" : "non-scrollable")} area {v.ActualWidth:0}x{v.ActualHeight:0}: page moved {pageMoved}, area moved {innerMoved}");
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    public IEnumerable<(string Name, Func<Task> Enter)> ScreenshotStates()
    {
        _view.Build(SectionId);
        yield return ("setups", () => { _scroll.ScrollToTop(); return Task.CompletedTask; });
        foreach (var state in _setups?.ScreenshotStates() ?? Enumerable.Empty<(string, Func<Task>)>())
            yield return state;
        yield return ("setups-narrow", () => { _body.MaxWidth = 616; _body.HorizontalAlignment = HorizontalAlignment.Left; _scroll.ScrollToTop(); return Task.CompletedTask; });
        yield return ("setups-wide", () => { _body.ClearValue(MaxWidthProperty); _body.ClearValue(HorizontalAlignmentProperty); return Task.CompletedTask; });
        yield return ("wheel", () => { WheelCheck(); return Task.CompletedTask; });
    }
}
