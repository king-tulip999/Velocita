using System.Windows;
using System.Windows.Controls;
using Core.SimRacing.Hud.Editors;
using Core.SimRacing.Hud.Widgets;

namespace Core.Views.HudSettings;

internal static class TableLooksRows
{
    private const double BoxWidth = 140;

    public static FrameworkElement Presets(ColumnPresetSetting s, HudSettingContext c)
    {
        var host = new ContentControl { Focusable = false };
        void Render()
        {
            host.Content = Ui.Segmented(s.Presets.Select(x => x.Label).ToList(), s.Index(c.Options), i =>
            {
                c.SetOne("columns", s.Presets[i].Columns);
                host.Dispatcher.BeginInvoke(() => { if (c.Rebuild is { } rebuild) rebuild(); else Render(); }, System.Windows.Threading.DispatcherPriority.Background);
            }, "colpreset" + c.W.Id, s.Presets.Select(x => (string?)x.Tip).ToList());
        }
        Render();
        return SettingRows.Row(s.Label ?? "Columns", s.Help, true, host);
    }

    public static FrameworkElement Headings(HudSettingContext c)
    {
        var panel = new StackPanel();
        var option = c.Def.Option("columns");
        var shown = c.Options.Columns("columns").Where(id => !TableLooks.NoHeading.Contains(id)).ToList();
        if (shown.Count == 0)
        {
            panel.Children.Add(Ui.Text("No columns with headings are shown.", "Caption"));
            return panel;
        }
        foreach (var id in shown)
        {
            string key = TableLooks.HeadingKey(id);
            string label = option?.Choices.FirstOrDefault(ch => ch.Id == id)?.Label ?? id;
            var box = new TextBox { Width = BoxWidth, Text = c.W.Options.GetValueOrDefault(key) ?? "", MaxLength = TableLooks.HeadingLength, VerticalContentAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(box, "Heading for " + label);
            box.LostKeyboardFocus += (_, _) =>
            {
                string now = TableLooks.CleanHeading(box.Text);
                string before = c.W.Options.GetValueOrDefault(key) ?? "";
                if (now == before) return;
                if (now.Length == 0) c.W.Options.Remove(key); else c.W.Options[key] = now;
                c.Set(new Dictionary<string, string?>());
            };
            box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) System.Windows.Input.Keyboard.ClearFocus(); };
            System.Windows.Input.MouseButtonEventHandler away = (_, e) =>
            {
                if (e.OriginalSource is DependencyObject hit && (hit == box || box.IsAncestorOf(hit))) return;
                System.Windows.Input.Keyboard.ClearFocus();
            };
            box.GotKeyboardFocus += (_, _) => { if (Window.GetWindow(box) is { } w) w.PreviewMouseDown += away; };
            box.LostKeyboardFocus += (_, _) => { if (Window.GetWindow(box) is { } w) w.PreviewMouseDown -= away; };
            panel.Children.Add(SettingRows.Row(label, null, true, box));
        }
        panel.Children.Add(Ui.Text("Empty: the normal heading.", "Caption"));
        return panel;
    }
}
