using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Stockmate.Settings;

namespace Stockmate.UI;

/// <summary>Settings are applied and saved as soon as they change; there is nothing to confirm.</summary>
internal sealed class SettingsPage : UserControl
{
    private static readonly string[] Colours = ["#2ECC71", "#27AE60", "#1ABC9C", "#3498DB", "#F1C40F", "#E67E22", "#E74C3C"];
    private readonly Action _apply;
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(300) };

    public SettingsPage(AppSettings settings, Action apply, Action reset, Action reopen, Action close)
    {
        _apply = apply;
        // Dragging a slider goes through many values: only the one it stops at is applied.
        void ApplyPending() { if (_soon.IsEnabled) { _soon.Stop(); apply(); } }
        _soon.Tick += (_, _) => ApplyPending();
        Unloaded += (_, _) => ApplyPending();
        SetResourceReference(BackgroundProperty, "Back");
        var back = new Button { Style = (Style)Application.Current.Resources["IconButton"], Content = "\uE72B", ToolTip = Texts.Get("GoBack"), Margin = new(0, 0, 14, 0) };
        AutomationProperties.SetName(back, Texts.Get("GoBack"));
        back.Click += (_, _) => close();
        var defaults = Button("Reset", reset);
        DockPanel.SetDock(defaults, Dock.Right);
        var header = new DockPanel { Margin = new(0, 0, 0, 16), Children = { back, defaults, new TextBlock { Text = Texts.Get("SettingsTitle"), FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center } } };
        DockPanel.SetDock(header, Dock.Top);

        var engine = Section("Engine",
            Slider("MaxDepth", 1, 60, 1, "", settings.MaxDepth, v => settings.MaxDepth = v),
            Slider("Seconds", 1, 120, 1, " s", settings.AnalysisSeconds, v => settings.AnalysisSeconds = v),
            Slider("Threads", 1, Environment.ProcessorCount, 1, "", settings.Threads, v => settings.Threads = v),
            Slider("Hash", 16, 4096, 16, " MB", settings.HashMb, v => settings.HashMb = v),
            Engine(settings));
        var display = Section("Display",
            Colour("ArrowColor", settings.ArrowColor, v => settings.ArrowColor = v),
            Slider("Thickness", 5, 40, 1, " %", settings.ArrowThickness, v => settings.ArrowThickness = v),
            Slider("Opacity", 20, 100, 5, " %", settings.ArrowOpacity, v => settings.ArrowOpacity = v),
            Slider("Head", 20, 80, 1, " %", settings.ArrowHead, v => settings.ArrowHead = v),
            Colour("SquareColor", settings.SquareColor, v => settings.SquareColor = v),
            Slider("Refresh", 50, 1000, 50, " ms", settings.RefreshMilliseconds, v => settings.RefreshMilliseconds = v));
        var general = Section("Interface",
            Switch("DarkTheme", settings.DarkTheme, v => settings.DarkTheme = v),
            Switch("Startup", settings.StartWithWindows, v => settings.StartWithWindows = v),
            Languages(settings, reopen),
            Shortcut("ShortcutAnalysis", settings.AnalysisShortcut, v => settings.AnalysisShortcut = v),
            Shortcut("ShortcutOverlay", settings.OverlayShortcut, v => settings.OverlayShortcut = v),
            Shortcut("ShortcutSearch", settings.SearchShortcut, v => settings.SearchShortcut = v));

        var sections = new StackPanel { MaxWidth = 720, Children = { engine, display, general } };
        Content = new DockPanel { Margin = new(20, 14, 20, 20), Children = { header, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = sections } } };
        Loaded += (_, _) => back.Focus();
    }

    private static Border Section(string title, params UIElement[] rows)
    {
        var panel = new StackPanel { Children = { new TextBlock { Text = Texts.Get(title), FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, 8) } } };
        foreach (var row in rows) panel.Children.Add(row);
        var section = new Border { CornerRadius = new(10), Padding = new(20, 16, 20, 12), Margin = new(0, 0, 0, 12), Child = panel };
        section.SetResourceReference(Border.BackgroundProperty, "Panel");
        return section;
    }

    private static Grid Row(string label, params FrameworkElement[] controls)
    {
        var row = new Grid { MinHeight = 42, ColumnDefinitions = { new() { Width = new(240) }, new(), new() { Width = GridLength.Auto } } };
        row.Children.Add(new TextBlock { Text = Texts.Get(label), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 12, 0) });
        for (var i = 0; i < controls.Length; i++)
        {
            controls[i].VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(controls[i], Texts.Get(label));
            Grid.SetColumn(controls[i], i + 1);
            row.Children.Add(controls[i]);
        }
        return row;
    }

    private static Button Button(string label, Action action)
    {
        var button = new Button { Content = Texts.Get(label) };
        button.Click += (_, _) => action();
        return button;
    }

    private Grid Slider(string label, int min, int max, int step, string unit, int value, Action<int> set)
    {
        var number = new TextBlock { Text = value + unit, Width = 76, TextAlignment = TextAlignment.Right, FontWeight = FontWeights.SemiBold };
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step, TickFrequency = step, Value = value };
        slider.ValueChanged += (_, e) =>
        {
            var rounded = (int)Math.Clamp(Math.Round(e.NewValue / step) * step, min, max);
            if (number.Text == rounded + unit) return;
            number.Text = rounded + unit;
            set(rounded);
            _soon.Stop();
            _soon.Start();
        };
        return Row(label, slider, number);
    }

    private Grid Switch(string label, bool value, Action<bool> set)
    {
        var box = new CheckBox { IsChecked = value };
        void Changed(object sender, RoutedEventArgs e) { set(box.IsChecked == true); _apply(); }
        box.Checked += Changed;                              // not Click, which screen readers do not raise
        box.Unchecked += Changed;
        return Row(label, box);
    }

    private Grid Colour(string label, string value, Action<string> set)
    {
        var text = new TextBox { Text = value, Width = 86, MaxLength = 7 };
        var swatches = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var colour in Colours)
        {
            var swatch = new RadioButton { Style = (Style)Application.Current.Resources["Swatch"], GroupName = label, IsChecked = colour == value, Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour)) };
            AutomationProperties.SetName(swatch, colour);
            swatch.Checked += (_, _) => text.Text = colour;
            swatches.Children.Add(swatch);
        }
        text.TextChanged += (_, _) =>
        {
            if (!AppSettings.IsColor(text.Text)) return;
            foreach (RadioButton swatch in swatches.Children) swatch.IsChecked = AutomationProperties.GetName(swatch).Equals(text.Text, StringComparison.OrdinalIgnoreCase);
            set(text.Text);
            _apply();
        };
        return Row(label, swatches, text);
    }

    private Grid Languages(AppSettings settings, Action reopen)
    {
        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (code, name) in new[] { ("fr", "Français"), ("en", "English") })
        {
            var choice = new RadioButton { Style = (Style)Application.Current.Resources["Segment"], GroupName = "Language", Content = name, IsChecked = settings.Language == code };
            choice.Checked += (_, _) => { settings.Language = code; _apply(); reopen(); };
            choices.Children.Add(choice);
        }
        return Row("Language", choices);
    }

    private Grid Engine(AppSettings settings)
    {
        string Name() => settings.EnginePath == "" ? Texts.Get("Bundled") : System.IO.Path.GetFileName(settings.EnginePath);
        var name = new TextBlock { Text = Name(), TextTrimming = TextTrimming.CharacterEllipsis };
        var bundled = new Button { Content = Texts.Get("UseBundled"), Margin = new(0, 0, 6, 0), IsEnabled = settings.EnginePath != "" };
        void Use(string path) { settings.EnginePath = path; name.Text = Name(); bundled.IsEnabled = path != ""; _apply(); }
        bundled.Click += (_, _) => Use("");
        var browse = Button("Browse", () =>
        {
            var dialog = new OpenFileDialog { Filter = "Stockfish (*.exe)|*.exe" };
            if (dialog.ShowDialog() == true) Use(dialog.FileName);
        });
        return Row("EnginePath", name, new StackPanel { Orientation = Orientation.Horizontal, Children = { bundled, browse } });
    }

    private Grid Shortcut(string label, string value, Action<string> set)
    {
        var box = new TextBox { Text = value == "" ? Texts.Get("None") : value, IsReadOnly = true, Width = 180, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = Texts.Get("ShortcutTip") };
        box.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.Tab) return;                      // keyboard users must be able to leave the field
            e.Handled = true;
            var text = key is Key.Delete or Key.Back ? "" : Shortcuts.Format(Keyboard.Modifiers, key);
            if (text is null) return;
            box.Text = text == "" ? Texts.Get("None") : text;
            set(text);
            _apply();
        };
        return Row(label, box);
    }
}
