using System.Windows;
using Stockmate.Settings;

namespace Stockmate.UI;

public partial class App : Application
{
    private Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Two copies would fight over the shortcuts and draw two arrows: the second one only brings the first to the front.
        _single = new Mutex(true, "Stockmate.SingleInstance", out var first);
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Stockmate.Wake");
        if (!first)
        {
            wake.Set();
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, error) =>
        {
            error.Handled = true;
            MessageBox.Show(error.Exception.Message, "Stockmate", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        var settings = AppSettings.Load();
        UseTheme(settings.DarkTheme);
        Texts.Use(settings.Language);
        var window = new MainWindow(settings) { WindowState = e.Args.Contains("--minimized") ? WindowState.Minimized : WindowState.Normal };
        window.Show();

        var signal = EventWaitHandle.OpenExisting("Stockmate.Wake");
        ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }), null, Timeout.Infinite, false);
    }

    public static void UseTheme(bool dark) =>
        Current.Resources.MergedDictionaries[0] = new ResourceDictionary { Source = new Uri($"Themes/{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative) };
}
