using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Core.Config;
using Core.Controls;
using Core.Services;
using Core.SimRacing.Setups;
using Core.Theme;

namespace Core.Views.Pages;

internal sealed class SetupManagerSection : StackPanel
{
    private readonly AppServices _app;
    private readonly MainWindow _window;
    private readonly SetupStore _store;
    private readonly Border _intro = new(), _inbox = new();
    private readonly Button _downloads = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _classCol = new(), _carCol = new(), _folderCol = new(), _setupCol = new(), _detailCol = new();
    private readonly TextBlock _path = TextFit.TipWhenTrimmed(new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 10, 0, 0) });
    private Tile _split = null!;
    private ScrollViewer? _page;
    private readonly TextBox _search;
    private readonly Button _import;

    private string? _cls;
    private const string FavKey = "\u0001favorites";
    private readonly HashSet<string> _selected = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _target = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Border, double> _offsets = new();
    private readonly Dictionary<Border, TextBlock> _heads = new();
    private string? _anchor;
    private bool _loaded;

    public SetupManagerSection(AppServices app, MainWindow window)
    {
        _app = app;
        _window = window;
        _store = new SetupStore(S, app.Demo);
        _store.Changed += () => { Prune(); RenderAll(); };

        Children.Add(_intro);

        var card = new Tile { Style = Ui.Res<Style>("Card"), Padding = new Thickness(13) };
        var stack = new StackPanel();
        card.Child = stack;
        Children.Add(card);

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _search = Ui.Search(new TextBox { Tag = "Search cars, folders or setups…", MinWidth = 178 });
        _search.TextChanged += (_, _) => RenderColumns();
        top.Children.Add(_search);
        var downloads = BuildTitleTools();
        downloads.Margin = new Thickness(Ui.ButtonGap, 0, 0, 0);
        Grid.SetColumn(downloads, 1);
        top.Children.Add(downloads);
        _import = Ui.LabeledButton("I.Download", "Import", () => { if (CurrentCar() is { } car) PickImport(Target(car)); }, "PrimaryButton");
        _import.Margin = new Thickness(Ui.ButtonGap, 0, 0, 0);
        Grid.SetColumn(_import, 2);
        top.Children.Add(_import);
        stack.Children.Add(top);

        _path.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        _path.Style = Ui.Res<Style>("Caption");
        stack.Children.Add(_path);

        _inbox.Margin = new Thickness(0, 10, 0, 0);
        _inbox.Visibility = Visibility.Collapsed;
        stack.Children.Add(_inbox);

        var split = new Grid();
        foreach (var w in new[] { ClassWidth, CarWidth, FolderWidth, 0, DetailWidth })
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w), MinWidth = w == 0 ? 160 : 0 });
        var cols = new[] { _classCol, _carCol, _folderCol, _setupCol, _detailCol };
        for (int i = 0; i < cols.Length; i++)
        {
            cols[i].Margin = new Thickness(i == 0 ? 0 : Ui.PanelSpacing, 0, 0, 0);
            Grid.SetColumn(cols[i], i);
            split.Children.Add(cols[i]);
            if (i == 0) continue;
            if (i == cols.Length - 1) continue;
            var arrow = new Icon { Data = Ui.Res<Geometry>("I.ChevronRight"), Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-3, 19, 0, 0), IsHitTestVisible = false };
            arrow.SetResourceReference(Control.ForegroundProperty, "AccentText");
            Panel.SetZIndex(arrow, 5);
            Grid.SetColumn(arrow, i);
            split.Children.Add(arrow);
        }
        split.MinWidth = ClassWidth + CarWidth + FolderWidth + 160 + DetailWidth + 4 * Ui.PanelSpacing;
        _split = new Tile { Child = new ScrollViewer { Content = split, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled }, Margin = new Thickness(0, 10, 0, 0), Height = 616 };
        stack.Children.Add(_split);
        _split.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(FitSplit, System.Windows.Threading.DispatcherPriority.Loaded);
        Loaded += (_, _) => AttachPage();
        _inbox.SizeChanged += (_, e) => { if (e.HeightChanged) FitSplit(); };
        _intro.SizeChanged += (_, e) => { if (e.HeightChanged) FitSplit(); };
        _inbox.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(FitSplit, System.Windows.Threading.DispatcherPriority.Loaded);
        _intro.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(FitSplit, System.Windows.Threading.DispatcherPriority.Loaded);
        Unloaded += (_, _) => { if (_page is not null) _page.SizeChanged -= OnPageSize; _page = null; };

        Focusable = true;
        FocusVisualStyle = null;
        PreviewKeyDown += OnKey;
        AcceptFileDrops();
    }

    private SetupManagerSettings S => _app.Config.SimRacing.Setups;

    private const double SplitMin = 380, SplitMax = 3000, PageBottom = 23, ClassWidth = 165, CarWidth = 375, FolderWidth = 190, DetailWidth = 210, RowHeight = 32;

    private void AttachPage()
    {
        DependencyObject? p = this;
        while (p is not null && p is not ScrollViewer) p = VisualTreeHelper.GetParent(p);
        if (p is not ScrollViewer page || page == _page) return;
        if (_page is not null) _page.SizeChanged -= OnPageSize;
        _page = page;
        _page.SizeChanged += OnPageSize;
        Dispatcher.BeginInvoke(FitSplit, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OnPageSize(object sender, SizeChangedEventArgs e)
    {
        if (e.HeightChanged) FitSplit();
    }

    private void FitSplit()
    {
        if (_page is null || !_split.IsVisible || _page.Content is not UIElement content) return;
        double target = _split.ActualHeight > 0 && _page.ExtentHeight > 0
            ? _split.ActualHeight + _page.ViewportHeight - _page.ExtentHeight
            : _page.ViewportHeight - _split.TranslatePoint(new Point(0, 0), content).Y - 13 - PageBottom;
        double want = Math.Floor(Math.Clamp(target, SplitMin, SplitMax));
        if (Math.Abs(want - _split.Height) >= 0.5) _split.Height = want;
    }

    private static Tile Pane(UIElement child)
    {
        var pane = Hairline.Frame(new Tile { Style = Ui.Res<Style>("Inset"), Child = child, Padding = new Thickness(4, 6, 4, 6) });
        pane.SetResourceReference(Border.BorderBrushProperty, "InputEdge");
        return pane;
    }

    public void OnShown()
    {
        _shown = true;
        if (_loaded) _store.Watch(true);
        _ = LoadAsync();
        if (!_loaded) RenderAll();
    }

    public void OnHidden()
    {
        _shown = false;
        _store.Watch(false);
    }

    private bool _shown;

    private async Task LoadAsync()
    {
        bool changed = await _store.LoadAsync();
        if (!_shown) return;
        bool first = !_loaded;
        _loaded = true;
        if (first) _store.Watch(true);
        if (!changed && !first) return;
        Prune();
        RenderAll();
    }

    private void Prune()
    {
        _selected.RemoveWhere(k => _store.Find(k) is null);
        _open.RemoveWhere(k => _store.Find(k) is null);
        foreach (var dir in _target.Keys.ToList())
            if (_store.Find(_target[dir]) is not { IsFolder: true }) _target.Remove(dir);
    }

    private void Save() => _app.Save();

    private void RenderAll()
    {
        RenderIntro();
        RenderInbox();
        RenderColumns();
    }

    private void RenderExplorer() => RenderColumns();

    private void RenderCars() => RenderColumns();

    private const string SetupDrag = "VelocitaSetupNodes";

    private Border DragFrom(Border row, SetupNode file, List<SetupNode> shown)
    {
        Point? down = null;
        row.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(row);
        row.PreviewMouseLeftButtonUp += (_, _) => down = null;
        row.PreviewMouseMove += (_, e) =>
        {
            if (down is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
            var at = e.GetPosition(row);
            if (Math.Abs(at.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(at.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            down = null;
            var nodes = _selected.Contains(file.Key) ? shown.Where(n => _selected.Contains(n.Key)).ToList() : new List<SetupNode> { file };
            DragDrop.DoDragDrop(row, new DataObject(SetupDrag, nodes), DragDropEffects.Move);
        };
        return row;
    }

    private Border DropInto(Border row, SetupNode folder)
    {
        var tile = (Border)row.Child;
        Brush? before = null;
        row.AllowDrop = true;
        void Lit(bool on)
        {
            if (on) { before ??= tile.Background; tile.Background = Ui.Res<Brush>("AccentSoft"); }
            else if (before is not null) { tile.Background = before; before = null; }
        }
        DragDropEffects Effect(DragEventArgs e) =>
            e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy
            : e.Data.GetData(SetupDrag) is List<SetupNode> nodes && SetupStore.Movable(nodes, folder).Count > 0 ? DragDropEffects.Move
            : DragDropEffects.None;
        row.DragEnter += (_, e) => { e.Effects = Effect(e); Lit(e.Effects != DragDropEffects.None); e.Handled = true; };
        row.DragOver += (_, e) => { e.Effects = Effect(e); e.Handled = true; };
        row.DragLeave += (_, e) => { Lit(false); e.Handled = true; };
        row.Drop += (_, e) =>
        {
            Lit(false);
            e.Handled = true;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) { ImportFiles(files, folder); return; }
            if (e.Data.GetData(SetupDrag) is not List<SetupNode> nodes || SetupStore.Movable(nodes, folder).Count == 0) return;
            var (moved, error) = _store.Move(nodes, folder);
            if (error is not null) _app.Notify("Couldn't move everything", error, NoticeKind.Warning);
            else if (moved > 0) _app.Notify("Moved", $"{SetupTree.Plural(moved, "item")} moved to {Label(folder)}.", NoticeKind.Success);
            if (!folder.IsRoot) _open.Add(folder.Key);
            AfterMove();
        };
        return row;
    }

    private void AcceptFileDrops()
    {
        AllowDrop = true;
        Background ??= Brushes.Transparent;
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && CurrentCar() is not null ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) =>
        {
            if (e.Handled || e.Data.GetData(DataFormats.FileDrop) is not string[] files || CurrentCar() is not { } car) return;
            e.Handled = true;
            ImportFiles(files, Target(car));
        };
    }

    private void AfterMove()
    {
        _selected.Clear();
        _anchor = null;
        Prune();
        RenderColumns();
    }

    private void RenderIntro()
    {
        if (S.IntroSeen) { _intro.Child = null; _intro.Visibility = Visibility.Collapsed; return; }
        _intro.Visibility = Visibility.Visible;
        _intro.Margin = new Thickness(0, 0, 0, Ui.PanelSpacing);
        string detail = string.Join("\n", new[]
        {
            "• Pick a class, a car and a folder from left to right. Search finds cars, folders and setup names.",
            "• Rename, move, import and share here: the changes happen to the real files in Documents\\iRacing\\setups, so iRacing sees them right away.",
            "• Share folder saves a whole folder as one share pack for league mates. Deletes go to the Recycle Bin.",
        });
        _intro.Child = Ui.Notice("Accent", "I.Info", "Your iRacing setups, without File Explorer", detail, ("Got it", () => { S.IntroSeen = true; Save(); RenderIntro(); }));
    }

    private bool Fav(SetupCar car) => SetupManagerSettings.Has(S.Favorites, car.Dir);

    private SetupSearch? Search(SetupCar car) => SetupSearch.For(car, _search.Text);

    private List<string> ClassOrder => SetupCars.Order(S.ClassOrder);

    private List<SetupCar> SearchedCars() => _store.Cars.Where(c => Search(c) is not { } m || m.Matches).ToList();

    private List<SetupCar> VisibleCars()
    {
        var cars = SearchedCars().Where(c => _cls is null || (_cls == FavKey ? Fav(c) : c.Class == _cls));
        return cars.OrderBy(c => c.Name, Natural.Comparer).ToList();
    }

    private SetupCar? CurrentCar()
    {
        var visible = VisibleCars();
        var car = _store.Car(S.SelectedCar);
        return car is not null && visible.Contains(car) ? car : visible.FirstOrDefault();
    }

    private SetupNode Target(SetupCar car) =>
        _target.TryGetValue(car.Dir, out var key) && car.Root.Find(key) is { IsFolder: true } folder ? folder : car.Root;

    private List<SetupNode> SelectedNodes(SetupCar car) =>
        _selected.Select(k => car.Root.Find(k)).OfType<SetupNode>().ToList();

    private void RenderColumns()
    {
        _import.IsEnabled = _loaded && CurrentCar() is not null && !(_store.Root is null && !_store.Demo);
        if (!_loaded)
        {
            _classCol.Child = Pane(new Border { Margin = new Thickness(13), Child = Shimmer.Bars(4) });
            _carCol.Child = Pane(Empty("Reading your setups…", "Documents\\iRacing\\setups"));
            _folderCol.Child = Pane(new Border());
            _setupCol.Child = Pane(new Border());
            _detailCol.Child = new Border();
            _path.Text = "";
            return;
        }
        if (_store.Root is null && !_store.Demo)
        {
            _classCol.Child = Pane(new Border());
            _carCol.Child = Pane(Empty("iRacing's setups folder wasn't found", "Velocita looks in Documents\\iRacing\\setups. Start iRacing once and save a setup in the garage, then come back."));
            _folderCol.Child = Pane(new Border());
            _setupCol.Child = Pane(new Border());
            _detailCol.Child = new Border();
            _path.Text = "";
            return;
        }
        if (_cls is not null && _cls != FavKey && !_store.Cars.Any(c => c.Class == _cls)) _cls = null;
        var car = CurrentCar();
        RenderClasses();
        RenderCarList(car);
        RenderFolders(car);
        RenderSetups(car);
        RenderDetails(car);
        string cls = _cls is null ? "All cars" : _cls == FavKey ? "Favorites" : _cls;
        _path.Text = car is null ? cls : $"{cls}  ›  {car.Name}  ›  {(Target(car).IsRoot ? "All setups" : string.Join("  ›  ", Target(car).Segments()))}";
    }

    private FrameworkElement Column(Border host, string title, UIElement list, UIElement? foot = null)
    {
        var dock = new DockPanel { Margin = new Thickness(2, 6, 2, 6) };
        if (_heads.TryGetValue(host, out var head))
        {
            if (head.Parent is Panel old) old.Children.Remove(head);
            if (head.Text != title) head.Text = title;
        }
        else
        {
            head = TextFit.TipWhenTrimmed(new TextBlock { Text = title, Style = Ui.Res<Style>("Eyebrow"), Margin = new Thickness(9, 4, 6, 6), TextTrimming = TextTrimming.CharacterEllipsis });
            _heads[host] = head;
        }
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        if (foot is not null) { DockPanel.SetDock(foot, Dock.Bottom); dock.Children.Add(foot); }
        double offset = _offsets.TryGetValue(host, out var o) ? o : 0;
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Ui.NoSearch(scroll);
        scroll.ScrollChanged += (_, _) => _offsets[host] = scroll.VerticalOffset;
        scroll.Loaded += (_, _) => scroll.ScrollToVerticalOffset(offset);
        dock.Children.Add(scroll);
        return Pane(dock);
    }

    private static Border ListRow(UIElement content, bool selected, Action click, string? tip = null, double height = RowHeight)
    {
        var row = new Tile
        {
            Child = content, CornerRadius = ThemeManager.Round(6), Cursor = Cursors.Hand, Padding = new Thickness(6, double.IsNaN(height) ? 3 : 0, 4, double.IsNaN(height) ? 3 : 0), Height = height, MinHeight = double.IsNaN(height) ? RowHeight : 0, ToolTip = tip,
            Background = selected ? Ui.Res<Brush>("AccentSoft") : Brushes.Transparent,
            BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = selected ? Ui.Res<Brush>("Accent") : Brushes.Transparent,
        };
        row.MouseEnter += (_, _) => { if (!selected) row.Background = Ui.Res<Brush>("Hover"); };
        row.MouseLeave += (_, _) => { if (!selected) row.Background = Brushes.Transparent; };
        if (!selected) TerminalFx.HoverMark(row);
        row.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is DependencyObject d && IsInButton(d)) return; click(); };
        var edge = new Border { Child = row, BorderThickness = Hairline.Edges(Sides.Bottom), Padding = new Thickness(0, 0, 0, 1) };
        edge.SetResourceReference(Border.BorderBrushProperty, "Line");
        return edge;
    }

    private static Grid Line(string? lead, string name, bool strong, IEnumerable<UIElement> tail, double indent = 0, bool wrap = false)
    {
        var grid = new Grid { Margin = new Thickness(indent, 0, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = lead is null ? new GridLength(0) : new GridLength(84) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (lead is not null)
            grid.Children.Add(TextFit.TipWhenTrimmed(new TextBlock { Text = lead, Style = Ui.Res<Style>("Caption"), Foreground = Ui.Res<Brush>("TextMuted"), TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }));
        var text = TextCase.Verbatim(TextFit.TipWhenTrimmed(new TextBlock { Text = name, Style = Ui.Res<Style>("Body"), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal }));
        if (wrap) { text.TextWrapping = TextWrapping.Wrap; text.TextTrimming = TextTrimming.None; }
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var t in tail) right.Children.Add(t);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        return grid;
    }

    private static TextBlock Count(int n, string word)
    {
        var count = Small(n.ToString(System.Globalization.CultureInfo.CurrentCulture));
        count.Margin = new Thickness(8, 0, 0, 0);
        count.MinWidth = 18;
        count.TextAlignment = TextAlignment.Right;
        count.ToolTip = SetupTree.Plural(n, word);
        return count;
    }

    private void PickClass(string? cls)
    {
        _cls = cls;
        _selected.Clear();
        RenderColumns();
    }

    private void RenderClasses()
    {
        var cars = SearchedCars();
        var list = new StackPanel();
        list.Children.Add(ListRow(Line(null, "All cars", false, new[] { Count(cars.Sum(c => c.Root.Files), "setup") }), _cls is null, () => PickClass(null)));
        var favs = cars.Where(Fav).ToList();
        list.Children.Add(ListRow(Line(null, "Favorites", false, new[] { Count(favs.Sum(c => c.Root.Files), "setup") }), _cls == FavKey, () => PickClass(FavKey),
            favs.Count == 0 ? "Star a car in the car list to add it here" : null));
        var rule = Hairline.Rule(new Border { Margin = new Thickness(6, 5, 6, 5) });
        rule.SetResourceReference(Border.BackgroundProperty, "Line");
        list.Children.Add(rule);
        foreach (var cls in ClassOrder.Where(k => cars.Any(c => c.Class == k)))
        {
            int setups = cars.Where(c => c.Class == cls).Sum(c => c.Root.Files);
            list.Children.Add(ListRow(Line(null, cls, false, new[] { Count(setups, "setup") }, wrap: true), _cls == cls, () => PickClass(cls), height: double.NaN));
        }
        _classCol.Child = Column(_classCol, "Class", list);
    }

    private void RenderCarList(SetupCar? selected)
    {
        var cars = VisibleCars();
        string title = _cls is null ? "All cars · A–Z" : _cls == FavKey ? "Favorites" : _cls;
        if (cars.Count == 0)
        {
            _carCol.Child = Column(_carCol, title, Empty(_store.Cars.Count == 0 ? "No cars yet" : _cls == FavKey && _search.Text.Trim().Length == 0 ? "No favorites yet" : "No cars match",
                _store.Cars.Count == 0 ? "iRacing makes a folder for a car the first time you save a setup for it in the garage."
                : _cls == FavKey && _search.Text.Trim().Length == 0 ? "Point at a car in All cars and click its star." : "Try another search or class."));
            return;
        }
        var since = _store.NewSince;
        bool tags = _cls is null || _cls == FavKey;
        var list = new StackPanel();
        foreach (var car in cars)
        {
            bool fav = Fav(car), isSel = car == selected;
            var tail = new List<UIElement>();
            if (Search(car) is { Hits.Count: > 0 } m) tail.Add(Small(SetupTree.Plural(m.Hits.Count, "match"), "AccentText"));
            int fresh = car.Root.NewCount(since);
            if (fresh > 0) tail.Add(Small($"{fresh} new", "AccentText"));
            tail.Add(Count(car.Root.Files, "setup"));
            var star = Ui.IconButton("I.Star", fav ? "Remove from favorites" : "Add to favorites", () =>
            {
                SetupManagerSettings.Set(S.Favorites, car.Dir, !fav);
                Save();
                RenderColumns();
            }, "QuietIconButton");
            if (fav && star.Content is Icon starIcon) { starIcon.Foreground = Ui.Res<Brush>("Accent"); starIcon.Fill = Ui.Res<Brush>("Accent"); }
            star.VerticalAlignment = VerticalAlignment.Center;
            star.Margin = new Thickness(4, 0, -4, 0);
            star.Opacity = fav ? 1 : 0;
            tail.Add(star);
            var line = Line(tags ? car.Class : null, car.Name, isSel, tail, wrap: true);
            if (car.Root.Files == 0 && !isSel) line.Opacity = 0.6;
            var row = ListRow(line, isSel, height: double.NaN, click: () =>
            {
                if (S.SelectedCar != car.Dir) { S.SelectedCar = car.Dir; _selected.Clear(); Save(); }
                RenderColumns();
            });
            row.MouseEnter += (_, _) => star.Opacity = 1;
            row.MouseLeave += (_, _) => star.Opacity = fav ? 1 : 0;
            list.Children.Add(row);
        }
        _carCol.Child = Column(_carCol, title, list);
    }

    private void PickFolder(SetupCar car, SetupNode folder)
    {
        _target[car.Dir] = folder.Key;
        _selected.Clear();
        RenderColumns();
    }

    private void RenderFolders(SetupCar? car)
    {
        if (car is null) { _folderCol.Child = Column(_folderCol, "Folder", new Border()); return; }
        var target = Target(car);
        var since = _store.NewSince;
        var list = new StackPanel();
        list.Children.Add(DropInto(ListRow(Line(null, "All setups", target.IsRoot, new[] { Count(car.Root.Files, "setup") }), target.IsRoot, () => PickFolder(car, car.Root),
            "Every setup of " + car.Name + ", in all folders"), car.Root));
        void Walk(SetupNode folder, int depth)
        {
            foreach (var child in SetupOrder.Of(folder, S.Orders).Where(c => c.IsFolder))
            {
                var tail = new List<UIElement>();
                int fresh = child.NewCount(since);
                if (fresh > 0) tail.Add(Small($"{fresh} new", "AccentText"));
                tail.Add(Count(child.Files, "setup"));
                list.Children.Add(DropInto(ListRow(Line(null, child.Name, child == target, tail, depth * 14, wrap: true), child == target, () => PickFolder(car, child), height: double.NaN), child));
                Walk(child, depth + 1);
            }
        }
        Walk(car.Root, 0);
        var add = new Button { Content = "New folder", Style = Ui.Res<Style>("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 6, 0, 2), ToolTip = "Make a folder inside " + Label(target) };
        add.Click += (_, _) => NewFolder(target);
        _folderCol.Child = Column(_folderCol, "Folder", list, add);
    }

    private List<SetupNode> ShownSetups(SetupCar car)
    {
        var search = Search(car);
        return Target(car).FilesBelow().Where(f => search is not { CarHit: false } || search.Show.Contains(f)).OrderByDescending(f => f.Modified).ToList();
    }

    private void RenderSetups(SetupCar? car)
    {
        if (car is null) { _setupCol.Child = Column(_setupCol, "Setups", Empty(_store.Cars.Count == 0 ? "Nothing to show yet" : "Pick a car", "Its setups show here.")); return; }
        var target = Target(car);
        string title = target.IsRoot ? "All setups" : "Setups in " + target.Name;
        var files = ShownSetups(car);
        if (files.Count == 0)
        {
            bool searching = Search(car) is { CarHit: false };
            _setupCol.Child = Column(_setupCol, title, Empty(searching ? "No matching setups" : "No setups here yet",
                searching ? "Try another search." : "Import .sto files or a share pack, or save a setup in the iRacing garage."));
            return;
        }
        var since = _store.NewSince;
        var list = new StackPanel();
        foreach (var file in files)
        {
            var parts = new List<string>();
            if (file.Parent != target && file.Parent is { IsRoot: false } p)
                parts.Add(string.Join(" › ", p.Segments().Skip(target.Segments().Count())));
            parts.Add(SetupTree.Date(file.Modified));
            bool isSel = _selected.Contains(file.Key);
            var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var top = Line(null, Path.GetFileNameWithoutExtension(file.Name), isSel, file.Modified >= since ? new UIElement[] { Small("new", "AccentText") } : Array.Empty<UIElement>());
            two.Children.Add(top);
            var sub = Small(string.Join(" · ", parts), "TextFaint");
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            TextFit.TipWhenTrimmed(sub);
            sub.Margin = new Thickness(0, 2, 0, 0);
            two.Children.Add(sub);
            list.Children.Add(DragFrom(ListRow(two, isSel, () => ClickSetup(car, file, files), height: 46), file, files));
        }
        _setupCol.Child = Column(_setupCol, title, list);
    }

    private void ClickSetup(SetupCar car, SetupNode node, List<SetupNode> shown)
    {
        var mods = Keyboard.Modifiers;
        string key = node.Key;
        if (mods.HasFlag(ModifierKeys.Shift) && _anchor is not null)
        {
            var order = shown.Select(n => n.Key).ToList();
            int a = order.IndexOf(_anchor), b = order.IndexOf(key);
            if (a >= 0 && b >= 0)
                foreach (var k in order.Skip(Math.Min(a, b)).Take(Math.Abs(a - b) + 1)) _selected.Add(k);
        }
        else if (mods.HasFlag(ModifierKeys.Control))
        {
            if (!_selected.Remove(key)) _selected.Add(key);
            _anchor = key;
        }
        else
        {
            _selected.Clear();
            _selected.Add(key);
            _anchor = key;
        }
        RenderSetups(car);
        RenderDetails(car);
        Focus();
    }

    private static Button Act(string label, Action click, string style = "GhostButton", string? tip = null)
    {
        var b = new Button { Content = label, Style = Ui.Res<Style>(style), ToolTip = tip, HorizontalAlignment = HorizontalAlignment.Stretch };
        b.Click += (_, _) => click();
        return b;
    }

    private static UIElement Pair(params Button[] buttons)
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 1, Margin = new Thickness(0, Ui.ButtonGap, 0, 0) };
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].Margin = new Thickness(0, 0, 0, i < buttons.Length - 1 ? Ui.ButtonGap : 0);
            grid.Children.Add(buttons[i]);
        }
        return grid;
    }

    private static StackPanel Card(string kicker, string title, string facts)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = kicker, Style = Ui.Res<Style>("Eyebrow") });
        stack.Children.Add(TextCase.Verbatim(new TextBlock { Text = title, Style = Ui.Res<Style>("Body"), FontWeight = FontWeights.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 2) }));
        stack.Children.Add(new TextBlock { Text = facts, Style = Ui.Res<Style>("Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        return stack;
    }

    private void RenderDetails(SetupCar? car)
    {
        if (car is null) { _detailCol.Child = new Border(); return; }
        var target = Target(car);
        var dock = new DockPanel();

        var folder = Card(target.IsRoot ? "Car setup folder" : "Folder", Label(target),
            string.Join(" · ", new[] { SetupTree.Plural(target.Files, "setup"), target.Files > 0 ? SetupTree.Size(target.TotalSize) : null, target.IsRoot ? null : car.Name }.OfType<string>()));
        var share = Act(target.IsRoot ? "Share all setups" : "Share folder", () => Export(car, new List<SetupNode> { target }), "PrimaryButton",
            "Save " + (target.IsRoot ? "every setup of " + car.Name : "this folder") + " as one share pack for league mates, or as plain copies");
        share.IsEnabled = target.Files > 0;
        folder.Children.Add(share);
        if (target.IsRoot)
            folder.Children.Add(Pair(Act("Show folder", () => OpenFolder(target), tip: "Open it in File Explorer"), Act("New folder", () => NewFolder(target))));
        else
            folder.Children.Add(Pair(Act("Rename", () => Rename(target)), Act("Show folder", () => OpenFolder(target), tip: "Open it in File Explorer"),
                Act("Move", () => PickMove(car, new List<SetupNode> { target }), tip: "Move into another folder of this car"), Act("Delete", () => Delete(new List<SetupNode> { target }), "DangerButton", "Move to the Recycle Bin")));
        var folderPane = Pane(folder);
        folderPane.Padding = new Thickness(14, 12, 14, 14);
        DockPanel.SetDock(folderPane, Dock.Top);
        dock.Children.Add(folderPane);

        var sel = SelectedNodes(car);
        UIElement setup;
        if (sel.Count == 0)
            setup = Empty("No setup picked", "Click a setup to share, rename or move it. Ctrl-click or Shift-click picks more.");
        else if (sel.Count == 1)
        {
            var n = sel[0];
            var card = Card(n.Modified >= _store.NewSince ? "Setup · new" : "Setup", Path.GetFileNameWithoutExtension(n.Name),
                SetupTree.Size(n.Size) + " · changed " + Dates.Day(n.Modified) + " " + Dates.Time(n.Modified));
            var folderLine = new TextBlock { Text = "In " + (n.Parent is { IsRoot: false } p ? string.Join(" › ", p.Segments()) : car.Name), Style = Ui.Res<Style>("Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, -6, 0, 10) };
            card.Children.Add(folderLine);
            card.Children.Add(Act("Share setup", () => Export(car, sel), tip: "Save it as a share pack for league mates, or as a plain copy"));
            card.Children.Add(Pair(Act("Rename", () => Rename(n), tip: "Rename (F2)"), Act("Move", () => PickMove(car, sel), tip: "Move into another folder of this car"),
                Act("Show file", () => Reveal(n), tip: "Show it in File Explorer"), Act("Delete", () => Delete(sel), "DangerButton", "Move to the Recycle Bin")));
            setup = card;
        }
        else
        {
            var card = Card("Selection", SetupTree.Plural(sel.Count, "setup") + " picked", SetupTree.Size(sel.Sum(n => n.TotalSize)));
            card.Children.Add(Act("Share setups", () => Export(car, sel)));
            card.Children.Add(Pair(Act("Move", () => PickMove(car, sel)), Act("Delete", () => Delete(sel), "DangerButton", "Move to the Recycle Bin")));
            setup = card;
        }
        var setupPane = Pane(new ScrollViewer { Content = setup, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        setupPane.Padding = new Thickness(14, 12, 14, 14);
        setupPane.Margin = new Thickness(0, Ui.PanelSpacing, 0, 0);
        dock.Children.Add(setupPane);
        _detailCol.Child = dock;
    }

    private static bool IsInButton(DependencyObject d)
    {
        for (var cur = d; cur is not null; cur = cur is Visual ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur))
            if (cur is System.Windows.Controls.Primitives.ButtonBase) return true;
        return false;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;
        var car = CurrentCar();
        if (car is null) return;
        var sel = SelectedNodes(car);
        switch (e.Key)
        {
            case Key.Delete when sel.Count > 0: Delete(sel); e.Handled = true; break;
            case Key.F2 when sel.Count == 1: Rename(sel[0]); e.Handled = true; break;
            case Key.Escape when sel.Count > 0: _selected.Clear(); RenderColumns(); e.Handled = true; break;
        }
    }

    public IEnumerable<(string Name, Func<Task> Enter)> ScreenshotStates()
    {
        yield return ("setups", () =>
        {
            _cls = null;
            S.SelectedCar = "porsche963gtp";
            _target["porsche963gtp"] = "porsche963gtp/IMSA";
            _selected.Clear();
            _selected.Add("porsche963gtp/IMSA/Sebring/Race.sto");
            RenderAll();
            return Task.CompletedTask;
        });
        yield return ("setups-downloads", () =>
        {
            S.InboxFolded = false;
            RenderInbox();
            if (_inbox.Visibility != Visibility.Visible) throw new InvalidOperationException("The Downloads button didn't open the files found.");
            return Task.CompletedTask;
        });
        yield return ("setups-class", () =>
        {
            S.InboxFolded = true;
            PickClass("GT3");
            if (VisibleCars().Any(c => c.Class != "GT3"))
                throw new InvalidOperationException("Another class's cars stayed in the car list.");
            return Task.CompletedTask;
        });
        yield return ("setups-all-cars", () =>
        {
            PickClass(null);
            S.SelectedCar = "porsche963gtp";
            _target.Remove("porsche963gtp");
            RenderAll();
            return Task.CompletedTask;
        });
    }

    private FrameworkElement BuildTitleTools()
    {
        _downloads.Click += (_, _) =>
        {
            S.InboxFolded = !S.InboxFolded;
            Save();
            RenderInbox();
        };
        System.Windows.Automation.AutomationProperties.SetName(_downloads, "Downloads");
        var scan = Ui.IconButton("I.Refresh", "Scan Downloads again", () =>
        {
            _store.ScanInbox();
            S.InboxFolded = false;
            Save();
            RenderInbox();
            _app.Notify("Downloads scanned", _store.Inbox.Count == 0 ? "No new setups or share packs found." : $"{SetupTree.Plural(_store.Inbox.Count, "setup file")} ready to file.", NoticeKind.Info);
        });
        scan.Margin = new Thickness(Ui.ButtonGap, 0, 0, 0);
        scan.VerticalAlignment = VerticalAlignment.Center;
        scan.ToolTipOpening += (_, _) => scan.ToolTip = TextCase.PathTip("Scan " + (_store.Downloads ?? "Downloads") + " again");
        RenderDownloadsButton();
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _downloads, scan } };
    }

    private void RenderDownloadsButton()
    {
        int count = _loaded ? _store.Inbox.Count : 0;
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.Inlines.Add(new System.Windows.Documents.Run("Downloads"));
        if (count > 0)
        {
            var fresh = new System.Windows.Documents.Run($" {count} new");
            fresh.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "AccentText");
            label.Inlines.Add(fresh);
        }
        _downloads.Content = label;
        _downloads.IsEnabled = _loaded;
        Ui.SetToggled(_downloads, _loaded && !S.InboxFolded);
        _downloads.ToolTip = !_loaded ? null
            : count > 0 ? $"{SetupTree.Plural(count, "new setup file")} found, ready to move into iRacing"
            : "No new setups or share packs found";
    }

    private void RenderInbox()
    {
        RenderDownloadsButton();
        var items = _store.Inbox;
        if (!_loaded || S.InboxFolded) { _inbox.Child = null; _inbox.Visibility = Visibility.Collapsed; return; }
        _inbox.Visibility = Visibility.Visible;
        var stack = new StackPanel();
        var head = new DockPanel();
        var close = Ui.IconButton("I.X", "Hide the files found", () => { S.InboxFolded = true; Save(); RenderInbox(); }, "QuietIconButton");
        close.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock
        {
            Text = "Setups (.sto) and share packs (.zip) found in your Downloads folder. File it moves one into that car's iRacing setups folder, so it shows up in the iRacing garage. Change the car if the guess is wrong.",
            Style = Ui.Res<Style>("Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 5), VerticalAlignment = VerticalAlignment.Center,
        });
        stack.Children.Add(head);
        if (items.Count == 0)
            stack.Children.Add(new TextBlock
            {
                Text = _store.Downloads is { } folder && Directory.Exists(folder)
                    ? $"Nothing from the last {SetupStore.InboxDays} days in {folder}. New downloads show up here on their own."
                    : "Your Downloads folder wasn't found.",
                Style = Ui.Res<Style>("Caption"), Foreground = Ui.Res<Brush>("TextFaint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
            });
        var choices = _store.Cars.OrderBy(c => c.Name, Natural.Comparer).Select(c => new Choice(c.Dir, c.Name)).Prepend(new Choice(null, "Choose the car…")).ToList();
        foreach (var item in items.ToList())
            stack.Children.Add(InboxRow(item, choices));
        int ready = items.Count(i => i.Car is not null);
        if (ready > 1)
        {
            var all = Ui.LabeledButton("I.Check", $"File all {ready} matched", () => FileDownloads(items.Where(i => i.Car is not null).ToList()));
            all.HorizontalAlignment = HorizontalAlignment.Right;
            all.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(all);
        }
        var pane = Pane(stack);
        pane.Padding = new Thickness(11, 8, 6, 8);
        _inbox.Child = pane;
    }

    private FrameworkElement InboxRow(DownloadItem item, List<Choice> choices)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(211) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new Icon { Data = Ui.Res<Geometry>(item.IsPack ? "I.Layers" : "I.FileText"), Width = 13, Height = 13, Foreground = Ui.Res<Brush>("TextMuted"), VerticalAlignment = VerticalAlignment.Center });
        var name = new StackPanel { Margin = new Thickness(8, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(TextCase.Verbatim(new TextBlock { Text = item.Name, Style = Ui.Res<Style>("Body"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = TextCase.PathTip(item.Path) }));
        string what = item.IsPack ? $"Share pack · {SetupTree.Plural(item.Entries.Count, "setup")}" : SetupTree.Size(item.Size);
        name.Children.Add(new TextBlock { Text = $"{what} · {Ago(item.Modified)}", Style = Ui.Res<Style>("Caption") });
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);

        FrameworkElement car;
        if (item.PackCars.Count > 0)
        {
            var packCars = TextFit.TipWhenTrimmed(new TextBlock
            {
                Text = string.Join(", ", item.PackCars.Select(d => _store.Car(d)?.Name ?? d)), FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            });
            var field = new Border { Height = Ui.ControlHeight, Width = 194, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 0, 10, 0), Child = packCars, ToolTip = "The pack says which car each setup is for" };
            field.SetResourceReference(Border.BackgroundProperty, "QuietBg");
            field.SetResourceReference(Border.BorderBrushProperty, "QuietEdge");
            Hairline.Frame(field);
            car = field;
        }
        else
        {
            car = Ui.Combo(choices, item.Car, c => { item.Car = c.Id; RenderInbox(); }, 194);
            car.ToolTip = item.Car is null
                ? "The file name doesn't say clearly which car this is for. Choose it here."
                : "Picked from the file name when it says clearly which car. Change it if it isn't right.";
        }
        Grid.SetColumn(car, 2);
        grid.Children.Add(car);
        var file = Ui.LabeledButton("I.Check", "File it", () => FileDownloads(new List<DownloadItem> { item }));
        file.IsEnabled = item.Car is not null;
        file.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(file, 3);
        grid.Children.Add(file);
        var ignore = Ui.IconButton("I.X", "Leave it in Downloads (not offered again)", () => { _store.Ignore(item); Save(); RenderInbox(); }, "QuietIconButton");
        ignore.Margin = new Thickness(3, 0, 0, 0);
        Grid.SetColumn(ignore, 4);
        grid.Children.Add(ignore);
        return grid;
    }

    private void FileDownloads(List<DownloadItem> items)
    {
        var added = new List<SetupNode>();
        foreach (var item in items)
        {
            var (nodes, error) = _store.FileDownload(item);
            added.AddRange(nodes);
            if (error is not null) _app.Notify("Couldn't file " + item.Name, error, NoticeKind.Warning);
        }
        Save();
        if (added.Count > 0)
        {
            Reveal(added);
            _app.Notify("Setups filed", $"{SetupTree.Plural(added.Count, "setup")} moved into iRacing's setups folder.", NoticeKind.Success);
        }
        RenderAll();
    }

    private static string Ago(DateTime t)
    {
        var span = DateTime.Now - t;
        return span.TotalHours < 1 ? "just now" : span.TotalHours < 24 ? $"{(int)span.TotalHours} h ago" : $"{(int)span.TotalDays} d ago";
    }

    private static TextBlock Small(string text, string brush = "TextMuted") =>
        new() { Text = text, Style = Ui.Res<Style>("Caption"), Foreground = Ui.Res<Brush>(brush), Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

    private static FrameworkElement Empty(string title, string text)
    {
        var stack = new StackPanel { Margin = new Thickness(13, 23, 13, 23) };
        stack.Children.Add(new TextBlock { Text = title, Style = Ui.Res<Style>("Body"), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = text, Style = Ui.Res<Style>("Caption"), HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) });
        return stack;
    }

    private static string Describe(List<SetupNode> nodes)
    {
        int folders = nodes.Count(n => n.IsFolder), files = nodes.Count - folders;
        return string.Join(", ", new[] { folders > 0 ? SetupTree.Plural(folders, "folder") : null, files > 0 ? SetupTree.Plural(files, "setup") : null }.OfType<string>());
    }

    private string Label(SetupNode folder) => folder.IsRoot ? folder.Car.Name : folder.Name;

    private void PickImport(SetupNode folder)
    {
        if (!Core.Services.External.Allowed("open dialog")) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import setups into " + Label(folder), Multiselect = true, CheckFileExists = true,
            Filter = "iRacing setups and share packs (*.sto;*.zip)|*.sto;*.zip|iRacing setups (*.sto)|*.sto|Share packs (*.zip)|*.zip",
        };
        if (dialog.ShowDialog() == true) ImportFiles(dialog.FileNames, folder);
    }

    private void ImportFiles(IEnumerable<string> files, SetupNode folder)
    {
        var (added, skipped) = _store.Import(files, folder);
        if (added.Count > 0)
        {
            Reveal(added);
            _app.Notify("Setups imported", $"{SetupTree.Plural(added.Count, "setup")} copied into iRacing's setups folder.", NoticeKind.Success);
        }
        if (skipped.Count > 0)
            _app.Notify("Some files were skipped", "Only .sto setups and .zip share packs with readable setups inside can be imported. Skipped: " + string.Join(", ", skipped), NoticeKind.Warning);
        RenderAll();
    }

    private void Reveal(List<SetupNode> added)
    {
        var car = added[0].Car;
        S.SelectedCar = car.Dir;
        _selected.Clear();
        foreach (var n in added.Where(n => n.Car == car))
        {
            _selected.Add(n.Key);
            for (var p = n.Parent; p is { IsRoot: false }; p = p.Parent) _open.Add(p.Key);
        }
        _target[car.Dir] = (added[0].Parent ?? car.Root).Key;
        if (!VisibleCars().Contains(car)) _cls = null;
    }

    private async void NewFolder(SetupNode parent)
    {
        string suggestion = SetupNames.Unique(parent.Children.Select(c => c.Name), "New folder", isFile: false);
        var name = await _window.Prompt("New folder", "Inside " + Label(parent) + ". Folders show up in the iRacing garage's setup list too.", suggestion,
            text => SetupNames.Check(text, false, parent).Error, maxLength: 0);
        if (name is null) return;
        var (folder, error) = _store.CreateFolder(parent, name);
        if (error is not null) { _app.Notify("Couldn't make the folder", error, NoticeKind.Warning); return; }
        if (!parent.IsRoot) _open.Add(parent.Key);
        _target[parent.Car.Dir] = folder!.Key;
        _selected.Clear();
        RenderExplorer();
    }

    private async void Rename(SetupNode node)
    {
        if (node.Parent is not { } parent) return;
        string current = node.IsFolder ? node.Name : Path.GetFileNameWithoutExtension(node.Name);
        var name = await _window.Prompt(node.IsFolder ? "Rename folder" : "Rename setup", node.IsFolder ? "The folder is renamed on disk too." : "The file is renamed on disk; .sto is kept.", current,
            text => SetupNames.Check(text, !node.IsFolder, parent, node).Error, maxLength: 0);
        if (name is null) return;
        bool wasOpen = _open.Remove(node.Key), wasTarget = _target.TryGetValue(node.Car.Dir, out var t) && t == node.Key;
        var error = _store.Rename(node, name);
        if (error is not null) { _app.Notify("Couldn't rename", error, NoticeKind.Warning); return; }
        Save();
        _selected.Clear();
        _selected.Add(node.Key);
        if (wasOpen) _open.Add(node.Key);
        if (wasTarget) _target[node.Car.Dir] = node.Key;
        Prune();
        RenderExplorer();
    }

    private async void Delete(List<SetupNode> nodes)
    {
        int files = nodes.Sum(n => n.Files), folders = nodes.Count(n => n.IsFolder);
        string what = nodes.Count == 1 ? $"“{nodes[0].Name}”" : Describe(nodes);
        string inside = folders > 0 && files > 0 ? $" {SetupTree.Plural(files, "setup")} inside {(folders == 1 ? "it" : "them")} go too." : "";
        if (!await _window.Confirm("Delete " + what + "?", "It goes to the Windows Recycle Bin, so it can be restored from there." + inside, "Move to Recycle Bin", danger: true)) return;
        var (deleted, error) = _store.Delete(nodes);
        if (error is not null) _app.Notify("Couldn't delete everything", error, NoticeKind.Warning);
        else if (deleted > 0) _app.Notify("Moved to the Recycle Bin", deleted == 1 ? nodes[0].Name : $"{deleted} items", NoticeKind.Success);
        _selected.Clear();
        Prune();
        RenderAll();
    }

    private void PickMove(SetupCar car, List<SetupNode> nodes)
    {
        var list = new StackPanel();
        void Add(SetupNode folder, int depth)
        {
            bool ok = SetupStore.Movable(nodes, folder).Count > 0;
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new Icon { Data = Ui.Res<Geometry>("I.Folder"), Width = 12, Height = 12, Foreground = Ui.Res<Brush>("GoldDeep") });
            content.Children.Add(new TextBlock { Text = folder.IsRoot ? car.Name : folder.Name, Margin = new Thickness(6, 0, 0, 0) });
            var row = new Button { Style = Ui.Res<Style>("QuietButton"), Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(depth * 20, 1, 0, 1), IsEnabled = ok };
            row.Click += (_, _) =>
            {
                _window.CloseModal(true);
                var (moved, error) = _store.Move(nodes, folder);
                if (error is not null) _app.Notify("Couldn't move everything", error, NoticeKind.Warning);
                else if (moved > 0) _app.Notify("Moved", $"{SetupTree.Plural(moved, "item")} moved to {Label(folder)}.", NoticeKind.Success);
                if (!folder.IsRoot) _open.Add(folder.Key);
                AfterMove();
            };
            list.Children.Add(row);
            foreach (var child in SetupOrder.Of(folder, S.Orders).Where(c => c.IsFolder)) Add(child, depth + 1);
        }
        Add(car.Root, 0);
        var buttons = new StackPanel();
        var cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => _window.CloseModal(false);
        buttons.Children.Add(cancel);
        _ = _window.ShowModal(Ui.Dialog(_window, "Move " + (nodes.Count == 1 ? $"“{nodes[0].Name}”" : Describe(nodes)), "Pick a folder of " + car.Name + ".", list, buttons, width: 389));
    }

    private void Export(SetupCar car, List<SetupNode> nodes)
    {
        bool pack = true;
        string destination = !string.IsNullOrWhiteSpace(S.ExportFolder) && Directory.Exists(S.ExportFolder)
            ? S.ExportFolder
            : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var content = new StackPanel();
        var where = new TextBlock { Text = destination, Style = Ui.Res<Style>("Caption"), FontFamily = Ui.Res<FontFamily>("MonoFont"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var describe = new TextBlock { Style = Ui.Res<Style>("Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        void Explain() => describe.Text = pack
            ? $"One file, {SetupStore.PackName(car, nodes)}, for league mates: they can import it in Velocita, or unzip it straight into Documents\\iRacing\\setups and each setup lands under the right car."
            : $"Plain copies of the .sto files in a “{car.Name}” folder, keeping the folder structure.";
        content.Children.Add(Ui.Segmented(new[] { "Share pack (.zip)", "Copy .sto files" }, 0, i => { pack = i == 0; Explain(); }, "setupexport"));
        Explain();
        content.Children.Add(describe);
        var row = new Grid { Margin = new Thickness(0, 11, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new TextBlock { Text = "Save to", Style = Ui.Res<Style>("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        Grid.SetColumn(where, 1);
        row.Children.Add(where);
        var browse = Ui.LabeledButton("I.Folder", "Choose…", () =>
        {
            if (!Core.Services.External.Allowed("folder dialog")) return;
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Where to save", InitialDirectory = destination };
            if (dialog.ShowDialog() == true) { destination = dialog.FolderName; where.Text = destination; }
        });
        browse.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(browse, 2);
        row.Children.Add(browse);
        content.Children.Add(row);
        int count = nodes.Sum(n => n.Files);
        var buttons = Ui.DialogButtons(_window, "Save", () =>
        {
            var (path, error) = _store.Export(nodes, destination, pack);
            if (error is not null) { _app.Notify("Nothing saved", error, NoticeKind.Warning); return false; }
            if (!_store.Demo && !string.Equals(S.ExportFolder, destination, StringComparison.OrdinalIgnoreCase)) { S.ExportFolder = destination; Save(); }
            _app.Notify(pack ? "Share pack saved" : "Setups copied", path!, NoticeKind.Success);
            if (path is not null) OpenPath(pack ? $"/select,\"{path}\"" : $"\"{path}\"");
            return true;
        });
        _ = _window.ShowModal(Ui.Dialog(_window, "Share or export " + SetupTree.Plural(count, "setup"), "From " + car.Name + ". The originals stay where they are.", content, buttons, width: 454));
    }

    private void OpenFolder(SetupNode folder)
    {
        string path = _store.PathOf(folder);
        if (!_store.Demo && !Directory.Exists(path)) { _app.Notify("Folder not found", path, NoticeKind.Warning); return; }
        OpenPath($"\"{path}\"");
    }

    private void Reveal(SetupNode file) => OpenPath($"/select,\"{_store.PathOf(file)}\"");

    private void OpenPath(string arguments)
    {
        if (_store.Demo) { _app.Notify("File Explorer", "Opens File Explorer there (not available with demo data).", NoticeKind.Info); return; }
        if (!Core.Services.External.Allowed("open File Explorer")) return;
        try { Process.Start(new ProcessStartInfo(App.Explorer, arguments) { UseShellExecute = true })?.Dispose(); }
        catch { _app.Notify("File Explorer", "Windows couldn't open File Explorer.", NoticeKind.Warning); }
    }
}
