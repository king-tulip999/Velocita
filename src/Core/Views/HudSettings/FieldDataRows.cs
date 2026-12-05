using System.Windows;
using System.Windows.Controls;
using Core.Services;
using Core.SimRacing.Hud.Editors;
using Core.SimRacing.Hud.Widgets;
using Core.Views.Pages;

namespace Core.Views.HudSettings;

internal static class FieldDataRows
{
    public static FrameworkElement PinnedDrivers(PinnedDriversSetting s, HudSettingContext c)
    {
        string key = PinnedRows.Drivers.Key;
        var pinned = c.Options.Columns(key).ToList();
        var stack = new StackPanel();
        var list = new StackPanel();
        void Save() => c.SetOne(key, string.Join(",", pinned));
        static string Clean(string text) => text.Replace(",", " ").Trim();
        void Fill()
        {
            list.Children.Clear();
            for (int i = 0; i < pinned.Count; i++)
            {
                int at = i;
                var box = new TextBox { Text = pinned[i], MaxLength = Ui.NameLength, VerticalContentAlignment = VerticalAlignment.Center };
                System.Windows.Automation.AutomationProperties.SetName(box, "Pinned driver name");
                box.LostKeyboardFocus += (_, _) =>
                {
                    string now = Clean(box.Text);
                    if (at >= pinned.Count || now == pinned[at]) return;
                    if (now.Length == 0) pinned.RemoveAt(at); else pinned[at] = now;
                    Save();
                    Fill();
                };
                box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) System.Windows.Input.Keyboard.ClearFocus(); };
                var delete = new Button { Content = "Delete", Style = Ui.Res<Style>("GhostButton"), Margin = new Thickness(6, 0, 0, 0) };
                System.Windows.Automation.AutomationProperties.SetName(delete, "Delete " + pinned[i]);
                delete.Click += (_, _) =>
                {
                    if (at >= pinned.Count) return;
                    pinned.RemoveAt(at);
                    Save();
                    Fill();
                };
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                DockPanel.SetDock(delete, Dock.Right);
                row.Children.Add(delete);
                row.Children.Add(box);
                list.Children.Add(row);
            }
        }
        var add = new TextBox { MinWidth = 200, MaxLength = Ui.NameLength, VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(add, "New pinned driver name");
        var addButton = new Button { Content = "Add", Style = Ui.Res<Style>("SoftButton"), Margin = new Thickness(6, 0, 0, 0) };
        void Add()
        {
            string name = Clean(add.Text);
            if (name.Length == 0) return;
            if (!pinned.Contains(name, StringComparer.OrdinalIgnoreCase)) pinned.Add(name);
            add.Text = "";
            Save();
            Fill();
        }
        addButton.Click += (_, _) => Add();
        add.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Add(); };
        var addRow = new DockPanel();
        DockPanel.SetDock(addButton, Dock.Right);
        addRow.Children.Add(addButton);
        addRow.Children.Add(add);
        Fill();
        stack.Children.Add(list);
        stack.Children.Add(addRow);
        string help = string.Join(" ", new[] { s.Help, "Type the name exactly as iRacing shows it." }.OfType<string>());
        return SettingRows.Row(s.Label ?? "Pinned drivers", help, false, stack);
    }

    public static FrameworkElement ClassSwitchKey(HudSettingContext c)
    {
        if (AppIdentity.SimHub || c.Overlay is not { } overlay || AppServices.Current is not { } app) return new Border { Visibility = Visibility.Collapsed };
        var box = RaceHudSection.KeyBox(app, ClassSwitch.HotkeyId, () => overlay.ClassSwitchHotkey, k => overlay.ClassSwitchHotkey = k, "Class switch keybind");
        return SettingRows.Row("Class switch keybind", "Swaps every relative and standings between your class and all classes. Press again to go back", false, box);
    }
}
