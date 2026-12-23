using System.Diagnostics;
using Stockmate.Core;

namespace Stockmate.BoardDetection;

public enum WatchState
{
    /// <summary>No browser window shows a board that may be read.</summary>
    Searching,
    /// <summary>A browser window shows a page that is, or could be, a game in progress: nothing may be analysed.</summary>
    Blocked,
    /// <summary>Not looking for a board, only making sure that no live game is open.</summary>
    Guarding,
    Following,
}

/// <param name="Board">In client coordinates of the window.</param>
/// <param name="Visible">False while another window covers the board.</param>
/// <param name="Reading">Null until two pictures in a row show the same pieces (nothing is moving).</param>
/// <param name="StableFor">How long these pieces have been standing there.</param>
public sealed record WatchUpdate(WatchState State, PageAccess Access, BrowserWindow? Window = null, BoardRect Board = default,
    bool Visible = false, BoardReading? Reading = null, TimeSpan StableFor = default);

/// <summary>
/// Looks for a board in the open browser windows, then follows it. Works on its own thread and raises <see cref="Updated"/>
/// from there. The addresses of all browser windows are checked before anything is captured, once a second, and again before
/// a new position is reported: a live game in any of them blocks everything.
/// </summary>
public sealed class BoardWatcher : IDisposable
{
    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan AddressInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    private readonly CancellationTokenSource _stop = new();
    private readonly Func<IReadOnlyList<BrowserWindow>> _windows;
    private readonly Func<BrowserWindow, PageAccess> _judge;
    private readonly PieceMemory _memory;
    private BoardReader _reader;
    private Frame? _frame;
    private BrowserWindow? _window;
    private BoardRect? _board;
    private Dictionary<BrowserWindow, PageAccess> _pages = [];
    private long _judgedAt, _searchedAt, _changedAt, _locatedAt;
    private BoardReading? _latest, _confirmed;
    private volatile bool _restart;

    public event Action<WatchUpdate>? Updated;

    public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(150);

    /// <summary>False when the position does not come from the screen; live games are still watched for.</summary>
    public bool Follow { get; set; } = true;

    /// <summary>Board placed by hand, in client coordinates of its window; null to find it automatically.</summary>
    public (BrowserWindow Window, BoardRect Board)? Manual { get; private set; }

    public BoardWatcher(PieceMemory memory) : this(BrowserWindow.FindAll, window => FairPlay.Judge(PageAddress.ReadAll(window.Handle)), memory) { }

    internal BoardWatcher(Func<IReadOnlyList<BrowserWindow>> windows, Func<BrowserWindow, PageAccess> judge, PieceMemory? memory = null)
    {
        (_windows, _judge, _memory) = (windows, judge, memory ?? new());
        _reader = new(_memory);
    }

    public void Start() => new Thread(Run) { IsBackground = true, Name = "Board watcher" }.Start();

    /// <summary>Forgets the board being followed and looks for one again, front-most window first.</summary>
    public void Restart(BrowserWindow? window = null, BoardRect board = default)
    {
        Manual = window is null ? null : (window, board);
        _restart = true;
    }

    public void Dispose() => _stop.Cancel();

    private void Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            var started = Stopwatch.GetTimestamp();
            var update = Step();
            if (_stop.IsCancellationRequested) return;
            if (!_restart) Updated?.Invoke(update);
            var pause = (_window is not null ? Interval : SearchInterval) - Stopwatch.GetElapsedTime(started);
            // A restart request must not wait for the end of a long pause.
            for (; pause > TimeSpan.Zero && !_restart; pause -= TimeSpan.FromMilliseconds(50))
                if (_stop.Token.WaitHandle.WaitOne(pause < TimeSpan.FromMilliseconds(50) ? pause : TimeSpan.FromMilliseconds(50))) return;
        }
    }

    internal WatchUpdate Step()
    {
        if (_restart)
        {
            _restart = false;
            Forget();
        }
        if (Stopwatch.GetElapsedTime(_judgedAt) > AddressInterval || _judgedAt == 0) JudgePages();
        if (LiveGame) return Lose(new(WatchState.Blocked, PageAccess.LivePlay));
        if (!Follow) return Lose(new(WatchState.Guarding, PageAccess.Training));
        if (_window is null && !Find()) return Lose(new(WatchState.Searching, _pages.Count > 0 && _pages.Values.All(p => p == PageAccess.Unreadable) ? PageAccess.Unreadable : PageAccess.Training));

        var window = _window!;
        if (!FairPlay.IsAllowed(Access(window))) return Lose(new(WatchState.Searching, Access(window)));
        if (!Look(window))
        {
            // A window changing size or screen is blank for an instant: do not jump to another board at once.
            var lost = new WatchUpdate(WatchState.Searching, PageAccess.Training);
            return window.IsOpen && Stopwatch.GetElapsedTime(_locatedAt) < Patience ? lost : Lose(lost);
        }
        _locatedAt = Stopwatch.GetTimestamp();

        var board = _board!.Value;
        var visible = window.Shows(board);
        // The user has moved on to another window: follow the board that is in front, if there is one.
        if (!visible && Manual is null && Stopwatch.GetElapsedTime(_searchedAt) > SearchInterval)
        {
            _searchedAt = Stopwatch.GetTimestamp();
            foreach (var other in _windows().TakeWhile(w => w != window))
            {
                if (!FairPlay.IsAllowed(Access(other)) || other.Capture() is not { } picture || BoardLocator.Locate(picture) is not { } found || !other.Shows(found)) continue;
                Forget();
                (_window, _board) = (other, found);
                return Step();
            }
        }

        var reading = _reader.Read(_frame!, board);
        if (reading.Cells != _latest?.Cells) _changedAt = Stopwatch.GetTimestamp();
        else if (reading.Cells != _confirmed?.Cells)
        {
            JudgePages();
            if (LiveGame) return Lose(new(WatchState.Blocked, PageAccess.LivePlay));
            if (!FairPlay.IsAllowed(Access(window))) return Lose(new(WatchState.Searching, Access(window)));
            _confirmed = reading;
        }
        _latest = reading;
        return new(WatchState.Following, Access(window), window, board, visible, reading.Cells == _confirmed?.Cells ? reading : null, Stopwatch.GetElapsedTime(_changedAt));
    }

    private bool LiveGame => _pages.ContainsValue(PageAccess.LivePlay);

    private PageAccess Access(BrowserWindow window) => _pages.GetValueOrDefault(window, PageAccess.Unreadable);

    private void JudgePages()
    {
        _pages = _windows().ToDictionary(w => w, _judge);
        _judgedAt = Stopwatch.GetTimestamp();
    }

    private bool Find()
    {
        if (Manual is { } manual && manual.Window.IsOpen)
        {
            (_window, _board) = manual;
            return true;
        }
        Manual = null;
        _window = _windows().FirstOrDefault(w => FairPlay.IsAllowed(Access(w)) && Look(w));
        return _window is not null;
    }

    private bool Look(BrowserWindow window)
    {
        _frame = window.Capture(_frame);
        if (_frame is null) return false;
        if (Manual is { } manual) return manual.Board is { X: >= 0, Y: >= 0 } b && b.X + b.Size <= _frame.Width && b.Y + b.Size <= _frame.Height;
        if (BoardLocator.Locate(_frame, _board) is not { } found) return false;
        // Highlights shift the fit by a fraction of a pixel; ignoring that keeps the arrow perfectly still.
        if (_board is not { } last || Math.Abs(found.X - last.X) > 1 || Math.Abs(found.Y - last.Y) > 1 || Math.Abs(found.Size - last.Size) > 1.5) _board = found;
        return true;
    }

    private WatchUpdate Lose(WatchUpdate update)
    {
        Forget();
        return update;
    }

    private void Forget()
    {
        (_window, _board, _latest, _confirmed) = (null, null, null, null);
        _reader = new(_memory);
    }
}
