using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Stockmate.BoardDetection;
using Stockmate.Engine;
using Stockmate.Overlay;
using Stockmate.Settings;
using Stockmate.UI;

namespace Stockmate.Tests;

public sealed class SessionTests : IAsyncDisposable
{
    private const string Fen = "r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R w KQkq - 2 3";
    private static readonly BrowserWindow Window = new(1, "Test");
    private readonly BlockingCollection<Action> _queue = [];
    private readonly Session _session;
    private volatile PageAccess _page = PageAccess.Training;
    private readonly ManualResetEvent _mute = new(true);                  // reset: the watcher stays silent and the test plays its part

    public SessionTests() => _session = new Session(new AppSettings { MaxDepth = 12, AnalysisSeconds = 5, Threads = 1, HashMb = 16 }, _queue.Add,
        () => new BoardWatcher(() => { _mute.WaitOne(); return [Window]; }, _ => _page));

    public ValueTask DisposeAsync() => _session.DisposeAsync();

    private bool Until(Func<bool> condition, int milliseconds = 10_000)
    {
        var clock = Stopwatch.StartNew();
        while (!condition() && clock.ElapsedMilliseconds < milliseconds)
            if (_queue.TryTake(out var action, 20)) action();
        return condition();
    }

    private void Show(string fen, bool white = true, PageAccess access = PageAccess.Training)
    {
        var cells = Cells.FromFen(fen);
        _session.OnWatch(new(WatchState.Following, access, Window, new(0, 0, 400), true, new(white ? cells : Cells.Rotate(cells), white, []), TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public void Nothing_is_analysed_before_the_check_for_live_games()
    {
        Assert.Equal(FenError.None, _session.Import(Fen));
        _session.Activate();
        Assert.Equal(EngineState.Off, _session.Engine);
        Assert.True(Until(() => _session.Best is not null));             // the watcher has reported that no live game is open
        Assert.Contains(Rules.LegalMoves(Fen), m => m == _session.Best!.Move);
    }

    [Fact]
    public void A_live_game_stops_the_engine_and_removes_the_recommendation()
    {
        _session.Import(Fen);
        _session.Activate();
        Assert.True(Until(() => _session.Best is not null));
        _page = PageAccess.LivePlay;
        Assert.True(Until(() => _session.Blocked, 3000));
        Assert.Null(_session.Best);
        Until(() => false, 400);
        Assert.Null(_session.Best);                                      // no late answer either
        Assert.Equal(EngineState.Idle, _session.Engine);
        _page = PageAccess.Training;
        Assert.True(Until(() => _session.Best is not null));
    }

    [Fact]
    public void The_recommendation_always_belongs_to_the_board_on_screen()
    {
        _mute.Reset();
        _session.Activate();
        Show(Rules.StartFen);
        Assert.True(Until(() => _session.Best?.Fen == Rules.StartFen));
        Show("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR", white: false);
        Assert.True(_session.Best is null);
        Assert.False(_session.Game.WhiteAtBottom);
        Assert.True(Until(() => _session.Best is not null));
        Assert.Contains(" b ", _session.Best!.Fen);
        _session.OnWatch(new(WatchState.Searching, PageAccess.Training));
        Assert.Null(_session.Best);
    }

    [Fact]
    public void A_finished_analysis_is_not_done_twice()
    {
        _session.Import("1. e4 e5 2. Nf3 Nc6 *");
        Assert.True(_session.Review);
        _session.Activate();
        Assert.True(Until(() => _session is { Best: not null, Engine: EngineState.Idle }));
        var first = _session.Best;
        _session.Do(g => g.GoTo(1));
        Assert.True(Until(() => _session.Best is not null && _session.Best != first));
        _session.Do(g => g.GoTo(0));
        Assert.Same(first, _session.Best);
    }

    [Fact]
    public void A_wrong_import_changes_nothing_and_a_mate_is_not_analysed()
    {
        Assert.NotEqual(FenError.None, _session.Import("not a position"));
        Assert.True(_session.FromScreen);
        _session.Import("rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3");
        _session.Activate();
        Until(() => false, 400);
        Assert.Equal((GameStatus.Checkmate, EngineState.Off), (_session.Game.Status, _session.Engine));
    }
}

public class OverlayTests
{
    [StructLayout(LayoutKind.Sequential)] private struct Rectangle { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rectangle rectangle);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Rectangle rectangle);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref System.Drawing.Point point);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLong(nint window, int index);

    private static readonly OverlayStyle Style = new(Colors.LimeGreen, .17, .8, .4, Colors.LimeGreen);

    [Fact]
    public void It_covers_the_board_exactly_follows_its_window_and_lets_clicks_through() => OnWindowsThread(() =>
    {
        // Far outside the screens, so that running the tests shows nothing.
        var host = new Window { Width = 700, Height = 700, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        host.Show();
        var overlay = new BoardOverlay();
        try
        {
            var (window, layer) = (new WindowInteropHelper(host).Handle, new WindowInteropHelper(overlay).Handle);
            void Check(BoardRect board)
            {
                Pump();
                var origin = new System.Drawing.Point();
                ClientToScreen(window, ref origin);
                GetWindowRect(layer, out var r);
                Assert.True(overlay.IsVisible);
                Assert.Equal((origin.X + (int)board.X, origin.Y + (int)board.Y, (int)board.Size, (int)board.Size), (r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
            }

            Assert.False(overlay.IsVisible);
            foreach (var board in new[] { new BoardRect(40, 60, 480), new BoardRect(10, 20, 233), new BoardRect(5, 5, 640) })
            {
                overlay.Attach(window, board);
                overlay.Point(Cells.Index("g1"), Cells.Index("f3"), true, "94 %", Style);
                Check(board);
            }
            SetWindowPos(window, 0, -19000, -18500, 0, 0, 0x1 | 0x10);                // moved, same size
            Check(new BoardRect(5, 5, 640));

            const nint transparent = 0x20, neverActive = 0x08000000;
            Assert.Equal(transparent | neverActive, GetWindowLong(layer, -20) & (transparent | neverActive));

            SetWindowPos(window, 0, 0, 0, 500, 500, 0x2 | 0x10);                      // resized: the board is no longer where it was
            Pump();
            Assert.False(overlay.IsVisible);
            overlay.Attach(window, new BoardRect(5, 5, 300));
            Check(new BoardRect(5, 5, 300));
            overlay.Clear();
            Assert.False(overlay.IsVisible);
        }
        finally
        {
            overlay.Close();
            host.Close();
        }
    });

    [Fact]
    public void The_frame_placed_by_hand_is_reported_then_disappears() => OnWindowsThread(() =>
    {
        var overlay = new BoardOverlay();
        try
        {
            var placed = new List<BoardRect?>();
            overlay.Edited += placed.Add;
            void Press(System.Windows.Input.Key key) => overlay.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(overlay), 0, key) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            foreach (var key in new[] { System.Windows.Input.Key.Enter, System.Windows.Input.Key.Escape })
            {
                overlay.Edit(new BoardRect(-20000, -19000, 420), "help");
                Pump();
                Assert.True(overlay.IsVisible);
                Press(key);
                Assert.False(overlay.IsVisible);
            }
            Assert.Equal([new BoardRect(-20000, -19000, 420), null], placed);
        }
        finally { overlay.Close(); }
    });

    [Fact]
    public void A_board_in_a_real_window_is_found_followed_and_can_be_placed_by_hand() => OnWindowsThread(() =>
    {
        var truth = new BoardRect(90, 50, 480);
        var picture = new System.Windows.Controls.Image { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        void Draw(string fen)
        {
            var frame = TestPage.Draw(800, 600, truth, Cells.FromFen(fen));
            picture.Source = System.Windows.Media.Imaging.BitmapSource.Create(800, 600, 96, 96, PixelFormats.Bgr32, null, frame.Pixels, 800 * 4);
            Pump();
        }
        // Windows draws nothing outside the screens: this one is on it, but behind every other window.
        var host = new Window { Content = picture, Width = 820, Height = 640, Left = 0, Top = 0, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        SetWindowPos(new WindowInteropHelper(host).EnsureHandle(), 1, 0, 0, 0, 0, 0x3 | 0x10);
        host.Show();
        SetWindowPos(new WindowInteropHelper(host).Handle, 1, 0, 0, 0, 0, 0x3 | 0x10);
        try
        {
            var window = new BrowserWindow(new WindowInteropHelper(host).Handle, "Test");
            var access = PageAccess.Training;
            using var watcher = new BoardWatcher(() => [window], _ => access);
            Draw(Rules.StartFen);

            Assert.Null(watcher.Step().Reading);                                      // one picture is not enough to trust it
            var found = watcher.Step();
            Assert.Equal((WatchState.Following, Cells.FromFen(Rules.StartFen)), (found.State, found.Reading?.Cells));
            var scale = found.Board.Size / truth.Size;                                // Windows' display scaling
            Assert.InRange(found.Board.X, truth.X * scale - 1.5, truth.X * scale + 1.5);

            Draw("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR");
            Assert.Null(watcher.Step().Reading);
            Assert.Equal('P', watcher.Step().Reading!.Cells[Cells.Index("e4")]);

            watcher.Restart(window, found.Board);
            watcher.Step();
            var manual = watcher.Step();
            Assert.Equal((found.Board, 'P'), (manual.Board, manual.Reading!.Cells[Cells.Index("e4")]));

            access = PageAccess.LivePlay;                                             // refused before the new position is reported
            Draw("rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR");
            watcher.Step();
            Assert.Equal(WatchState.Blocked, watcher.Step().State);
        }
        finally { host.Close(); }
    });

    private static void Pump()
    {
        for (var i = 0; i < 5; i++) System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => Thread.Sleep(10), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private static void OnWindowsThread(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { test(); }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
    }
}

public sealed class SettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"stockmate-{Guid.NewGuid():N}", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(Path.GetDirectoryName(_path))) Directory.Delete(Path.GetDirectoryName(_path)!, true);
    }

    [Fact]
    public void Settings_survive_a_restart()
    {
        new AppSettings { MaxDepth = 31, ArrowColor = "#123ABC", Language = "en", DarkTheme = false, OverlayShortcut = "" }.Save(_path);
        var loaded = AppSettings.Load(_path);
        Assert.Equal((31, "#123ABC", "en", false, ""), (loaded.MaxDepth, loaded.ArrowColor, loaded.Language, loaded.DarkTheme, loaded.OverlayShortcut));
    }

    [Theory]
    [InlineData("{ damaged")]
    [InlineData("null")]
    [InlineData("""{"MaxDepth":9999,"HashMb":-5,"Threads":0,"ArrowColor":"red","Language":"xx","EnginePath":null}""")]
    public void Damaged_or_absurd_files_never_prevent_the_application_from_starting(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, content);
        var settings = AppSettings.Load(_path);
        Assert.InRange(settings.MaxDepth, 1, 60);
        Assert.InRange(settings.HashMb, 16, 8192);
        Assert.InRange(settings.Threads, 1, Environment.ProcessorCount);
        Assert.True(AppSettings.IsColor(settings.ArrowColor));
        Assert.NotNull(settings.EnginePath);
    }

    [Theory]
    [InlineData("Ctrl+Alt+A", true)]
    [InlineData("Ctrl+Shift+F5", true)]
    [InlineData("", false)]
    [InlineData("A", false)]
    [InlineData("Ctrl+", false)]
    [InlineData("Bogus+A", false)]
    public void Shortcuts_need_a_modifier_and_a_key(string text, bool valid) => Assert.Equal(valid, Shortcuts.Parse(text) is not null);
}
