using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Core.Services;

namespace Core.Views.Pages;

internal sealed class IracingControllerPage : UserControl, IPage, IScreenshotStates, IRevealAnchor
{
    private const string SectionId = "iracing";

    private readonly AppServices _app;
    private readonly MainWindow _window;
    private readonly StackPanel _body = new() { Margin = new Thickness(23, 0, 23, 23) };
    private readonly ScrollViewer _scroll;
    private readonly SectionView _view;
    private readonly ContentControl _tools = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    private IracingControllerSection? _controller;

    public IracingControllerPage(AppServices app, MainWindow window)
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
        _view.Add(new SectionDef(SectionId, "iRacing Controller", "", "I.Keyboard", Build, "simracing.iracing",
            () => _controller?.OnShown(), null, _tools));
        IracingControllerSection.Preload(app);
        _view.Show(SectionId, animate: false);
    }

    private UIElement Build()
    {
        _controller = new IracingControllerSection(_app, _window);
        _tools.Content = _controller.TitleTools;
        return _controller;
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
        return built || _controller?.ShowTabFor(anchor) == true;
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
        foreach (var (name, enter) in _controller?.ScreenshotStates() ?? Enumerable.Empty<(string, Func<Task>)>())
            yield return ("controller-" + name, async () => { await enter(); _scroll.ScrollToTop(); });
        yield return ("controller-narrow", () => { _body.MaxWidth = 616; _body.HorizontalAlignment = HorizontalAlignment.Left; _scroll.ScrollToTop(); return Task.CompletedTask; });
        yield return ("controller-wide", () => { _body.ClearValue(MaxWidthProperty); _body.ClearValue(HorizontalAlignmentProperty); return Task.CompletedTask; });
        ComboBox? dropdown = null;
        yield return ("dropdown-open", async () =>
        {
            dropdown = Descendants(_view.Host(SectionId)!).OfType<ComboBox>().FirstOrDefault(c => c.IsVisible);
            if (dropdown is not null) { dropdown.Focus(); dropdown.IsDropDownOpen = true; }
            await Task.Delay(400);
        });
        yield return ("menus-closed", () => { if (dropdown is not null) dropdown.IsDropDownOpen = false; return Task.CompletedTask; });
    }
}
