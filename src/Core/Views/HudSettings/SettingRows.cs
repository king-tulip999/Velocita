using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Core.Config;
using Core.Controls;
using Core.SimRacing.Hud;
using Core.SimRacing.Hud.Editors;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.Views.HudSettings;

internal sealed class HudSettingContext
{
    public required HudWidgetDef Def { get; init; }
    public required HudWidgetConfig W { get; init; }
    public required Action<IReadOnlyDictionary<string, string?>> Set { get; init; }
    public required TelemetryFrame Frame { get; init; }
    public required IReadOnlyList<string> KnownClasses { get; init; }
    public Action? Rebuild { get; init; }
    public Func<string, IReadOnlyList<IReadOnlyDictionary<string, string>>, IReadOnlyList<System.Windows.Media.ImageSource>?>? Pictures { get; init; }
    public RaceHudSettings? Overlay { get; init; }
    public Action? OverlayChanged { get; init; }
    public HudOptions Options => new(Def, W);
    public HudOption Option(string key) => Def.Option(key) ?? throw new InvalidOperationException($"{Def.Kind} has no option {key}");
    public void SetOne(string key, string? value) => Set(new Dictionary<string, string?> { [key] = value });
}

internal static class SettingRows
{
    public const double LabelWidth = 172, LabelMin = 90;
    private const double UnpickedPicture = 0.5;
    private const double ComboWidth = 194;

    public static FrameworkElement Build(HudSetting s, HudSettingContext c) => s switch
    {
        PickerSetting or LanesSetting => throw new ArgumentException("Lists of items are edited in the widget panel", nameof(s)),
        MergedSetting m => Merged(m, c),
        TogglesSetting t => Row(t.Label ?? t.Title, t.Help, true, Toggles(t.Toggles.Select(k => (k, c.Option(k).Label, c.Option(k).Help)).ToList(), k => c.Options.Bool(k), (k, on) => c.SetOne(k, on ? "true" : "false"))),
        ClassFilterSetting => ClassFilter(c),
        ColorsSetting cs => Row(cs.Label ?? cs.Title, cs.Help ?? "Click a swatch to pick its color, right-click to clear it", true, Swatches(cs, c)),
        FriendsSetting f => Friends(f, c),
        ColumnPresetSetting cp => TableLooksRows.Presets(cp, c),
        ColumnHeadingsSetting => TableLooksRows.Headings(c),
        PinnedDriversSetting pd => FieldDataRows.PinnedDrivers(pd, c),
        ClassSwitchKeySetting => FieldDataRows.ClassSwitchKey(c),
        OptionSetting o => Option(o, c),
        _ => new TextBlock { Text = s.Id },
    };

    [ThreadStatic] public static bool Stacked;

    public static Grid Row(string label, string? help, bool inlineHelp, FrameworkElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        Ui.NameFor(control, label);
        if (ToggleCards.IsSwitch(control))
        {
            grid.Margin = new Thickness(0, 6, 0, 6);
            grid.Children.Add(ToggleCards.Row((CheckBox)control, TitleWithTip(label, help), null));
            return grid;
        }
        inlineHelp = false;
        if (Stacked) return StackedRow(grid, label, help, inlineHelp, control);
        var labelColumn = new ColumnDefinition { Width = new GridLength(LabelWidth) };
        grid.ColumnDefinitions.Add(labelColumn);
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 28 });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        double labelSpare = help is not null && !inlineHelp ? 34 : 10;
        var labelText = new TextBlock { Text = label, Style = Ui.Res<Style>("Body"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = LabelWidth - labelSpare };
        name.Children.Add(labelText);
        void Fit(double total)
        {
            if (total <= 0) return;
            double need = Math.Max(control.DesiredSize.Width, control.ActualWidth);
            double room = Math.Floor(Math.Clamp(total - need, LabelMin, LabelWidth));
            bool tight = total - need < LabelMin;
            var width = tight ? GridLength.Auto : new GridLength(room);
            if (labelColumn.Width != width) labelColumn.Width = width;
            labelText.MaxWidth = tight ? double.PositiveInfinity : room - labelSpare;
        }
        grid.SizeChanged += (_, e) => { if (e.WidthChanged) Fit(e.NewSize.Width); };
        control.SizeChanged += (_, e) => { if (e.WidthChanged) Fit(grid.ActualWidth); };
        if (help is not null && !inlineHelp) name.Children.Add(HelpTip.For(help, label));
        grid.Children.Add(new Border { MinHeight = 28, VerticalAlignment = VerticalAlignment.Top, Child = name });
        control.HorizontalAlignment = HorizontalAlignment.Left;
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        if (help is not null && inlineHelp && HelpTip.IsList(help))
        {
            var list = HelpTip.List(help);
            list.Margin = new Thickness(0, 8, 0, 6);
            Grid.SetRow(list, 1);
            Grid.SetColumnSpan(list, 2);
            grid.Children.Add(list);
        }
        else if (help is not null && inlineHelp)
        {
            var text = new TextBlock { Text = help, Style = Ui.Res<Style>("Caption"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextFaint");
            Grid.SetColumn(text, 1);
            Grid.SetRow(text, 1);
            grid.Children.Add(text);
        }
        return grid;
    }

    private static FrameworkElement TitleWithTip(string label, string? help)
    {
        var title = ToggleCards.RowTitle(label);
        if (help is null) return title;
        title.VerticalAlignment = VerticalAlignment.Center;
        var tip = HelpTip.For(help, label);
        tip.Margin = new Thickness(6, 0, 0, 0);
        tip.PreviewMouseLeftButtonDown += (_, e) => e.Handled = true;
        tip.PreviewMouseLeftButtonUp += (_, e) => e.Handled = true;
        var line = new DockPanel { LastChildFill = false };
        line.Children.Add(title);
        line.Children.Add(tip);
        return line;
    }

    private static Grid StackedRow(Grid grid, string label, string? help, bool inlineHelp, FrameworkElement control)
    {
        grid.Margin = new Thickness(0, 4, 0, 6);
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 3; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), MinHeight = 28 };
        name.Children.Add(new TextBlock { Text = label, Style = Ui.Res<Style>("Body"), VerticalAlignment = VerticalAlignment.Center });
        if (help is not null && !inlineHelp) name.Children.Add(HelpTip.For(help, label));
        grid.Children.Add(name);
        control.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(control);
        void Place(bool inline)
        {
            Grid.SetRow(control, inline ? 0 : 1);
            Grid.SetColumn(control, inline ? 1 : 0);
            Grid.SetColumnSpan(control, inline ? 1 : 2);
            control.HorizontalAlignment = inline ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            control.Margin = new Thickness(0, inline ? 0 : 4, 0, 0);
        }
        Place(true);
        grid.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            name.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Place(name.DesiredSize.Width + control.DesiredSize.Width <= e.NewSize.Width);
        };
        if (help is not null && inlineHelp)
        {
            FrameworkElement note = HelpTip.IsList(help) ? HelpTip.List(help) : new TextBlock { Text = help, Style = Ui.Res<Style>("Caption"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            if (note is TextBlock t) t.SetResourceReference(TextBlock.ForegroundProperty, "TextFaint");
            note.Margin = new Thickness(0, 4, 0, 0);
            Grid.SetRow(note, 2);
            Grid.SetColumnSpan(note, 2);
            grid.Children.Add(note);
        }
        return grid;
    }

    private static FrameworkElement Option(OptionSetting s, HudSettingContext c)
    {
        var o = c.Option(s.Key);
        string label = s.Label ?? o.Label;
        string current = c.Options.Value(s.Key);
        switch (o.Kind)
        {
            case HudOptionKind.Columns:
                throw new ArgumentException("Lists of items are edited in the widget panel", nameof(s));
            case HudOptionKind.Set:
                var on = current.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                return Row(label, o.Help, true, Toggles(o.Choices.Select(ch => (ch.Id, ch.Label, ch.Help)).ToList(), id => on.Contains(id), (id, now) =>
                {
                    if (now) on.Add(id); else on.Remove(id);
                    c.SetOne(s.Key, string.Join(",", o.Choices.Select(ch => ch.Id).Where(on.Contains)));
                }));
            case HudOptionKind.Color:
                return Row(label, o.Help, true, Pages.RaceHudSection.HexField(() => c.Options.Value(s.Key), v => c.SetOne(s.Key, v)));
            case HudOptionKind.File:
                return Row(label, o.Help, true, FilePick(o, () => c.Options.Value(s.Key), v => c.SetOne(s.Key, v)));
            case HudOptionKind.Bool:
                return Row(label, o.Help, true, Ui.Switch(current == "true", v => c.SetOne(s.Key, v ? "true" : "false")));
            case HudOptionKind.Int:
            case HudOptionKind.Number:
                double.TryParse(current, NumberStyles.Float, CultureInfo.InvariantCulture, out var num);
                bool whole = o.Kind == HudOptionKind.Int;
                if (o.Slider)
                    return Row(label, o.Help, true, Ui.SliderWithValue(o.Min, o.Max, num, "{0:0}" + (o.Unit ?? ""), x => c.SetOne(s.Key, x.ToString(whole ? "0" : "0.###", CultureInfo.InvariantCulture)), 190, whole ? 1 : o.Step));
                var box = new NumberBox(num, o.Unit ?? "", 38) { Minimum = o.Min, Maximum = o.Max, Step = whole ? 1 : o.Step, Decimals = whole ? 0 : o.Step < 0.1 ? 2 : o.Step < 1 ? 1 : 0 };
                box.Compact(CompactHeight);
                box.ValueChanged += x => c.SetOne(s.Key, x.ToString(whole ? "0" : "0.###", CultureInfo.InvariantCulture));
                System.Windows.Automation.AutomationProperties.SetName(box, label);
                return Row(label, o.Help, true, box);
            case HudOptionKind.Choice:
                int index = Math.Max(0, o.Choices.ToList().FindIndex(ch => ch.Id == current));
                if (s.Sample is { } sample) return SampleTiles(label, o, index, sample, i => c.SetOne(s.Key, o.Choices[i].Id), "tile" + c.W.Id + s.Key);
                if (o.Choices.Any(ch => ch.Group is not null))
                {
                    var grouped = GroupedPicker.Create(o.Choices, current, ch => c.SetOne(s.Key, ch.Id), ComboWidth);
                    System.Windows.Automation.AutomationProperties.SetName(grouped, label);
                    return Row(label, o.Help, s.InlineHelp, grouped);
                }
                if (label == "Style" && o.Choices.Count > 3)
                    return Row(label, o.Help, s.InlineHelp, FlipPicker(label, o.Choices.Select(ch => ch.Label).ToList(), index, i => c.SetOne(s.Key, o.Choices[i].Id)));
                if (!s.Dropdown && o.Choices.Count <= 3 && o.Choices.All(ch => ch.Label.Length < 22)
                    && c.Pictures?.Invoke(s.Id, o.Choices.Select(ch => (IReadOnlyDictionary<string, string>)new Dictionary<string, string> { [s.Key] = ch.Id }).ToList()) is { Count: > 0 } pictures && pictures.Count == o.Choices.Count)
                    return PictureRow(label, o.Help, Tagged(PictureChoice(o.Choices.Select(ch => ch.Label).ToList(), o.Choices.Select(ch => ch.Help).ToList(), pictures, index, i => c.SetOne(s.Key, o.Choices[i].Id), "pic" + c.W.Id + s.Key), s.Key, o));
                if (!s.Dropdown && o.Choices.Count <= 3 && o.Choices.All(ch => ch.Label.Length < 22))
                    return Row(label, o.Help, true, Tagged(Compact(Ui.ChoiceButtons(o.Choices.Select(ch => (object)ch.Label).ToList(), index, i => c.SetOne(s.Key, o.Choices[i].Id), o.Choices.Select(ch => ch.Help).ToList())), s.Key, o));
                string? help = string.Join("\n", new[] { o.Help }.Concat(o.Choices.Where(ch => ch.Help is not null).Select(ch => $"{ch.Label}: {ch.Help}")).OfType<string>());
                var combo = Ui.Combo(o.Choices.Select(ch => new Choice(ch.Id, ch.Label)), current, ch => c.SetOne(s.Key, ch.Id), ComboWidth);
                if (s.Unavailable is { } off) GreyItems(combo, () => c.Options, off);
                System.Windows.Automation.AutomationProperties.SetName(combo, label);
                return Row(label, help.Length == 0 ? null : help, s.InlineHelp, combo);
            default:
                return Row(label, o.Help, s.InlineHelp, new TextBlock { Text = current });
        }
    }

    public const double CompactHeight = 22;

    internal sealed record ChoiceOf(string Key, string Id, object? Tip);

    private static T Tagged<T>(T control, string key, HudOption o) where T : FrameworkElement
    {
        var panel = control is Tile { Child: Panel inner } ? inner : control as Panel;
        if (panel is null) return control;
        int i = 0;
        foreach (var b in panel.Children.OfType<System.Windows.Controls.Primitives.ButtonBase>())
        {
            if (i >= o.Choices.Count) break;
            b.Tag = new ChoiceOf(key, o.Choices[i++].Id, b.ToolTip);
            ToolTipService.SetShowOnDisabled(b, true);
        }
        return control;
    }

    private static void GreyItems(ComboBox combo, Func<HudOptions> options, Func<HudOptions, string, string?> off)
    {
        combo.DropDownOpened += (_, _) => combo.Dispatcher.BeginInvoke(() =>
        {
            var o = options();
            foreach (var item in combo.Items.OfType<Choice>())
            {
                if (combo.ItemContainerGenerator.ContainerFromItem(item) is not ComboBoxItem box) continue;
                string? why = off(o, item.Id ?? "");
                box.IsEnabled = why is null;
                box.ToolTip = why;
                ToolTipService.SetShowOnDisabled(box, true);
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public static void MarkUnavailable(HudSetting s, FrameworkElement row, HudOptions o)
    {
        if (s.Unavailable is not { } off) return;
        foreach (var b in Descendants(row).OfType<System.Windows.Controls.Primitives.ButtonBase>())
        {
            if (b.Tag is not ChoiceOf tag) continue;
            string? why = off(o, tag.Id);
            b.IsEnabled = why is null;
            b.ToolTip = why ?? tag.Tip;
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    private static WrapPanel Compact(WrapPanel buttons)
    {
        foreach (var b in buttons.Children.OfType<Button>())
        {
            b.Height = b.MinHeight = CompactHeight;
            b.Padding = new Thickness(9, 0, 9, 0);
        }
        return buttons;
    }

    private static FrameworkElement Swatches(ColorsSetting cs, HudSettingContext c)
    {
        var panel = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var key in cs.Colors)
        {
            string k = key;
            var swatch = new Border { Width = 24, Height = 24, BorderThickness = Core.Theme.Hairline.Edges(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Pick a color" };
            swatch.SetResourceReference(Border.BorderBrushProperty, "LineStrong");
            System.Windows.Automation.AutomationProperties.SetName(swatch, $"{cs.Title} {c.Option(k).Label}");
            void Show() => swatch.Background = Core.Theme.CustomPalette.Parse(c.Options.Value(k)) is { } color ? new System.Windows.Media.SolidColorBrush(color) : System.Windows.Media.Brushes.Transparent;
            swatch.MouseEnter += (_, _) => swatch.SetResourceReference(Border.BorderBrushProperty, "Accent");
            swatch.MouseLeave += (_, _) => swatch.SetResourceReference(Border.BorderBrushProperty, "LineStrong");
            swatch.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (Pages.RaceHudSection.PickColor(swatch, c.Options.Value(k)) is not { } picked) return;
                c.SetOne(k, picked);
                Show();
            };
            swatch.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                c.SetOne(k, null);
                Show();
            };
            Show();
            var caption = new TextBlock { Text = c.Option(k).Label, Style = Ui.Res<Style>("Caption"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            panel.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 6, 4), Children = { swatch, caption } });
        }
        return panel;
    }

    private static FrameworkElement FilePick(HudOption o, Func<string> read, Action<string> write)
    {
        var name = TextFit.TipWhenTrimmed(new TextBlock { Style = Ui.Res<Style>("Caption"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 150, Margin = new Thickness(0, 0, 8, 0) });
        var pick = new Button { Content = "Pick…", Style = Ui.Res<Style>("GhostButton") };
        var clear = new Button { Content = "Clear", Style = Ui.Res<Style>("GhostButton"), Margin = new Thickness(6, 0, 0, 0) };
        void Show()
        {
            string path = read();
            name.Text = path.Length == 0 ? "None" : System.IO.Path.GetFileName(path);
            clear.Visibility = path.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        pick.Click += (_, _) =>
        {
            if (!Core.Services.External.Allowed("open dialog")) return;
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = o.Unit ?? "All files (*.*)|*.*", CheckFileExists = true };
            if (dialog.ShowDialog(Window.GetWindow(pick)) != true) return;
            write(dialog.FileName);
            Show();
        };
        clear.Click += (_, _) => { write(""); Show(); };
        Show();
        System.Windows.Automation.AutomationProperties.SetName(pick, o.Label);
        var grid = new Grid();
        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(pick, 1);
        Grid.SetColumn(clear, 2);
        grid.Children.Add(name);
        grid.Children.Add(pick);
        grid.Children.Add(clear);
        return grid;
    }

    private static FrameworkElement FlipPicker(string label, IReadOnlyList<string> names, int selected, Action<int> pick)
    {
        int at = selected;
        var prev = new Button { Content = new System.Windows.Shapes.Path { Data = Ui.Res<System.Windows.Media.Geometry>("I.ChevronLeft"), Width = 12, Height = 12, Stretch = System.Windows.Media.Stretch.Uniform }, Style = Ui.Res<Style>("GhostButton"), Width = 28, Padding = new Thickness(0), ToolTip = "Previous style" };
        var next = new Button { Content = new System.Windows.Shapes.Path { Data = Ui.Res<System.Windows.Media.Geometry>("I.ChevronRight"), Width = 12, Height = 12, Stretch = System.Windows.Media.Stretch.Uniform }, Style = Ui.Res<Style>("GhostButton"), Width = 28, Padding = new Thickness(0), ToolTip = "Next style" };
        foreach (var b in new[] { prev, next })
        {
            var p = (System.Windows.Shapes.Path)b.Content;
            p.StrokeThickness = 2;
            p.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Text");
        }
        var name = new TextBlock { Style = Ui.Res<Style>("Body"), VerticalAlignment = VerticalAlignment.Center };
        var count = new TextBlock { Style = Ui.Res<Style>("Caption"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        count.SetResourceReference(TextBlock.ForegroundProperty, "TextFaint");
        var faceGrid = new Grid();
        faceGrid.ColumnDefinitions.Add(new ColumnDefinition());
        faceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(count, 1);
        faceGrid.Children.Add(name);
        faceGrid.Children.Add(count);
        var face = new Border { Height = 28, MinWidth = 170, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(6, 0, 6, 0), BorderThickness = Core.Theme.Hairline.Edges(), CornerRadius = Core.Theme.ThemeManager.Round(8), Cursor = System.Windows.Input.Cursors.Hand, Child = faceGrid, ToolTip = "Click for the next style" };
        face.SetResourceReference(Border.BorderBrushProperty, "Accent");
        face.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
        System.Windows.Automation.AutomationProperties.SetName(face, label);
        void Show()
        {
            name.Text = names[at];
            count.Text = $"{at + 1} of {names.Count}";
        }
        void Step(int by)
        {
            at = (at + by + names.Count) % names.Count;
            Show();
            pick(at);
        }
        prev.Click += (_, _) => Step(-1);
        next.Click += (_, _) => Step(1);
        face.MouseLeftButtonUp += (_, e) => { e.Handled = true; Step(1); };
        Show();
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(prev);
        panel.Children.Add(face);
        panel.Children.Add(next);
        return panel;
    }

    private static FrameworkElement SampleTiles(string label, HudOption o, int selected, Func<string, string> sample, Action<int> pick, string group)
    {
        var tiles = Ui.ChoiceButtons(o.Choices.Select(ch => (object)sample(ch.Id)).ToList(), selected, pick, o.Choices.Select(ch => (string?)ch.Label).ToList(), o.Choices.Select(ch => ch.Label).ToList());
        tiles.Margin = new Thickness(0, 6, -6, -4);
        var title = new TextBlock { Text = label, Style = Ui.Res<Style>("Body"), Margin = new Thickness(0, 4, 0, 0) };
        return new StackPanel { Margin = new Thickness(0, 2, 0, 4), Children = { title, tiles } };
    }

    private static Grid PictureRow(string label, string? help, FrameworkElement control)
    {
        var grid = Row(label, help, true, control);
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bool? below = null;
        void Place()
        {
            var tile = ((control as ContentControl)?.Content as Tile) ?? (control as Tile);
            if (tile is not { Child: Panel panel }) return;
            double need = tile.Padding.Left + tile.Padding.Right + tile.BorderThickness.Left + tile.BorderThickness.Right;
            foreach (UIElement child in panel.Children)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                need += child.DesiredSize.Width;
            }
            bool now = grid.ActualWidth - LabelWidth < need && grid.ActualWidth >= need;
            if (now == below) return;
            below = now;
            Grid.SetRow(control, now ? 2 : 0);
            Grid.SetColumn(control, now ? 0 : 1);
            Grid.SetColumnSpan(control, now ? 2 : 1);
            control.Margin = new Thickness(0, now ? 4 : 0, 0, 0);
        }
        grid.SizeChanged += (_, e) => { if (e.WidthChanged) Place(); };
        if (control is ContentControl host)
            host.Loaded += (_, _) => { below = null; Place(); };
        return grid;
    }

    private static Tile PictureChoice(IReadOnlyList<string> labels, IReadOnlyList<string?> tips, IReadOnlyList<System.Windows.Media.ImageSource> pictures, int selected, Action<int> pick, string group)
    {
        string name = group + "-" + Guid.NewGuid().ToString("N");
        var panel = new WrapPanel { Margin = Ui.SegmentRowMargin };
        for (int i = 0; i < labels.Count; i++)
        {
            int index = i;
            var picture = new System.Windows.Controls.Image { Source = pictures[i], Stretch = System.Windows.Media.Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 4), SnapsToDevicePixels = true };
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(picture, System.Windows.Media.BitmapScalingMode.NearestNeighbor);
            var stack = new StackPanel { Children = { picture, new TextBlock { Text = labels[i], HorizontalAlignment = HorizontalAlignment.Center } } };
            var rb = new RadioButton
            {
                Content = stack, Style = Ui.Res<Style>("Segment"), GroupName = name, IsChecked = i == selected, Height = double.NaN,
                Padding = new Thickness(7, 0, 7, 5), Margin = new Thickness(2, 2, 2, 6), ToolTip = tips[i],
            };
            System.Windows.Automation.AutomationProperties.SetName(rb, labels[i]);
            void Dim() => picture.Opacity = rb.IsChecked == true ? 1 : UnpickedPicture;
            Dim();
            rb.Checked += (_, _) => { Dim(); pick(index); };
            rb.Unchecked += (_, _) => Dim();
            panel.Children.Add(rb);
        }
        return new Tile { Style = Ui.Res<Style>("Segmented"), Child = panel };
    }

    public static FitColumns Toggles(IReadOnlyList<(string Id, string Label, string? Help)> items, Func<string, bool> isOn, Action<string, bool> changed)
    {
        var panel = new FitColumns { MaxColumns = 2, Margin = new Thickness(0, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (id, label, help) in items)
        {
            var box = new CheckBox { Content = label, IsChecked = isOn(id), Margin = new Thickness(0, 5, 18, 5), ToolTip = help };
            System.Windows.Automation.AutomationProperties.SetName(box, label);
            box.Click += (_, _) => changed(id, box.IsChecked == true);
            panel.Children.Add(box);
        }
        return panel;
    }

    private static FrameworkElement Merged(MergedSetting m, HudSettingContext c)
    {
        var host = new ContentControl { Focusable = false };
        void Render()
        {
            var o = c.Options;
            var choices = m.ChoicesFor(o);
            void Pick(int i)
            {
                var pick = choices[i];
                var values = pick.Values.ToDictionary(v => v.Key, v => (string?)v.Value, StringComparer.OrdinalIgnoreCase);
                if (pick.Also?.Invoke(c.Options) is { } more) foreach (var (k, v) in more) values[k] = v;
                c.Set(values);
                host.Dispatcher.BeginInvoke(Render, System.Windows.Threading.DispatcherPriority.Background);
            }
            var labels = choices.Select(ch => ch.Label).ToList();
            var tips = choices.Select(ch => ch.Tip).ToList();
            if (choices.Count <= 4 && labels.All(l => l.Length < 22) && c.Pictures?.Invoke(m.Id, choices.Select(ch => ch.Values).ToList()) is { Count: > 0 } pictures && pictures.Count == choices.Count)
                host.Content = PictureChoice(labels, tips, pictures, m.Index(o), Pick, "merged" + c.W.Id + m.Id);
            else
                host.Content = Ui.Segmented(labels, m.Index(o), Pick, "merged" + c.W.Id + m.Id, tips);
        }
        Render();
        return PictureRow(m.Label ?? m.Title, m.Help, host);
    }

    private static FrameworkElement Friends(FriendsSetting s, HudSettingContext c)
    {
        string Shown() => string.Join(", ", c.Overlay?.Friends ?? new List<string>());
        var box = new TextBox { Text = Shown(), Width = ComboWidth + 40, MaxLength = SimRacing.Hud.Widgets.RowLooks.MaxFriends * 8, VerticalContentAlignment = VerticalAlignment.Center, IsEnabled = c.Overlay is not null };
        box.TextChanged += (_, _) =>
        {
            if (c.Overlay is not { } overlay) return;
            var list = SimRacing.Hud.Widgets.RowLooks.Parse(box.Text);
            if (list.SequenceEqual(overlay.Friends, StringComparer.Ordinal)) return;
            overlay.Friends = list;
            c.OverlayChanged?.Invoke();
        };
        box.LostKeyboardFocus += (_, _) => box.Text = Shown();
        System.Windows.Automation.AutomationProperties.SetName(box, s.Label ?? "Friends");
        return Row(s.Label ?? "Friends", s.Help, true, box);
    }

    private static FrameworkElement ClassFilter(HudSettingContext c)
    {
        var scope = HudClassFilter.Scope;
        var session = c.Frame.Session.Drivers.Where(d => d.Races && d.ClassName.Length > 0).Select(d => d.ClassName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string? mine = c.Frame.Session.Player?.ClassName is { Length: > 0 } m ? m : null;
        var shown = c.Options.Columns(HudClassFilter.ListKey).ToList();
        var known = SessionNames.Merge(null, c.KnownClasses, SessionNames.Classes).Where(k => !session.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        var others = shown.Where(k => !session.Contains(k, StringComparer.OrdinalIgnoreCase) && !known.Contains(k, StringComparer.OrdinalIgnoreCase)).Concat(known).ToList();

        var pick = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var empty = new TextBlock { Text = "Nothing ticked: no cars show.", Style = Ui.Res<Style>("Caption"), Margin = new Thickness(0, 0, 0, 5) };
        void Save()
        {
            empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            c.SetOne(HudClassFilter.ListKey, string.Join(",", shown));
        }
        FitColumns Chips(IEnumerable<string> names) => Toggles(
            names.Select(n => (n, n, string.Equals(n, mine, StringComparison.OrdinalIgnoreCase) ? "Your class" : (string?)null)).ToList(),
            n => shown.Contains(n, StringComparer.OrdinalIgnoreCase),
            (n, on) =>
            {
                shown.RemoveAll(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase));
                if (on) shown.Add(n);
                Save();
            });
        empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        pick.Children.Add(empty);
        if (session.Count > 0)
        {
            pick.Children.Add(new TextBlock { Text = c.Frame.Simulated ? "In the simulated session" : "In this session", Style = Ui.Res<Style>("Caption"), Margin = new Thickness(0, 0, 0, 5) });
            pick.Children.Add(Chips(session));
        }
        if (others.Count > 0)
        {
            var more = new SettingGroup($"Other classes ({others.Count})", session.Count == 0, null);
            more.Add(Chips(others));
            pick.Children.Add(more);
        }
        if (session.Count == 0 && others.Count == 0) pick.Children.Add(new TextBlock { Text = "Classes appear here once a session is loaded.", Style = Ui.Res<Style>("Caption") });

        var choice = c.Options.Choice(HudClassFilter.ScopeKey);
        pick.Visibility = choice == HudClassFilter.Pick ? Visibility.Visible : Visibility.Collapsed;
        var segmented = Ui.Segmented(scope.Choices.Select(ch => ch.Label).ToList(), Math.Max(0, scope.Choices.ToList().FindIndex(ch => ch.Id == choice)), i =>
        {
            string id = scope.Choices[i].Id;
            pick.Visibility = id == HudClassFilter.Pick ? Visibility.Visible : Visibility.Collapsed;
            if (id == HudClassFilter.Pick && shown.Count == 0 && session.Count > 0)
            {
                c.Set(new Dictionary<string, string?> { [HudClassFilter.ScopeKey] = id, [HudClassFilter.ListKey] = string.Join(",", session) });
                c.Rebuild?.Invoke();
                return;
            }
            c.SetOne(HudClassFilter.ScopeKey, id);
        }, "classes" + c.W.Id, new[] { "Every class in the session", mine is null ? "Your class only" : $"Only {mine}", "Tick the classes to show" });
        var stack = new StackPanel { Children = { segmented, pick } };
        return Row("Show", "Cars of classes not shown are still counted (positions, gaps).", false, stack);
    }
}
