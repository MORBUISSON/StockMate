using Stockmate.BoardDetection;
using Stockmate.Core;
using Stockmate.Engine;
using Stockmate.Settings;

namespace Stockmate.UI;

/// <summary>
/// What the application is doing, without any interface: where the position comes from, whether it may be analysed, and the
/// current recommendation. Everything runs on one thread; <paramref name="post"/> brings background events back to it.
/// </summary>
public sealed class Session(AppSettings settings, Action<Action> post, Func<BoardWatcher>? createWatcher = null) : IAsyncDisposable
{
    private readonly Dictionary<string, Recommendation> _finished = [];     // going back and forth in a game must not analyse twice
    private Analyzer? _analyzer;
    private BoardWatcher? _watcher;
    private string? _request;
    private PieceMemory? _memory;
    private string? _finishedKey;                                           // moves of the game taken from the site's list of finished games
    private string? _reportKey;                                             // game whose report is wanted; null outside of the report
    private GameReport? _report;                                            // kept after closing: opening it again is immediate
    private string? _reportedKey;
    private CancellationTokenSource? _reporting;
    private Task _reportWork = Task.CompletedTask;

    public AppSettings Settings { get; set; } = settings;
    public GameTracker Game { get; } = new();
    /// <summary>The user wants recommendations.</summary>
    public bool Active { get; private set; }
    public bool HasRun { get; private set; }
    /// <summary>The position is read from the browser; false for an imported one.</summary>
    public bool FromScreen { get; private set; } = true;
    /// <summary>A finished game: imported, or on a review page.</summary>
    public bool Review { get; private set; }
    public WatchUpdate? Screen { get; private set; }
    public bool Watching => _watcher is not null;
    public bool Blocked => Screen?.State == WatchState.Blocked;
    public Recommendation? Best { get; private set; }
    public EngineState Engine { get; private set; }
    public string? EngineError { get; private set; }
    /// <summary>The game report replaces the recommendations while it is being computed and shown.</summary>
    public bool InReport => _reportKey is not null;
    /// <summary>Null until the report is ready, and while <see cref="Halted"/>.</summary>
    public GameReport? Report => InReport && !Halted && _reportedKey == _reportKey ? _report : null;
    /// <summary>A live game is open and stops everything, except the report of a game that the site itself declares finished.</summary>
    public bool Halted => Blocked && !Finished;
    private bool Finished => InReport && _reportKey == _finishedKey;
    public double ReportProgress { get; private set; }
    public string EnginePath => Settings.EnginePath is { Length: > 0 } chosen ? chosen : Path.Combine(AppContext.BaseDirectory, "stockfish", "stockfish-windows-x86-64-universal.exe");

    public event Action? Changed;

    public void Activate()
    {
        (Active, HasRun, EngineError) = (true, true, null);
        Watch();
        Refresh();
    }

    public void Stop()
    {
        Active = false;
        _reportKey = null;
        _watcher?.Dispose();
        (_watcher, Screen) = (null, null);
        Refresh();
    }

    /// <summary>Opens the report of the current game; false when no move has been played. A game followed on screen is no longer followed.</summary>
    public bool OpenReport()
    {
        if (Game.Moves.Count == 0) return false;
        if (FromScreen)
        {
            var white = Game.WhiteAtBottom;
            Import(Game.ToPgn());
            Game.WhiteAtBottom = white;
        }
        (_reportKey, Review, HasRun, EngineError, ReportProgress) = (GameKey, true, true, null, 0);
        Watch();
        Game.GoTo(0);
        Refresh();
        return true;
    }

    /// <summary>Report of a game taken from Chess.com's public list of finished games.</summary>
    /// <param name="pgn">Must come from that list, never from the user: it is analysed even while a playing page is open.</param>
    public bool OpenFinishedGame(string pgn, bool whiteAtBottom)
    {
        if (Import(pgn) != FenError.None || Game.Moves.Count == 0) return false;
        Game.WhiteAtBottom = whiteAtBottom;
        _finishedKey = GameKey;
        return OpenReport();
    }

    public void CloseReport()
    {
        _reportKey = null;
        if (!Active) Stop();
        else Refresh();
    }

    /// <summary>Follows the screen, starting with the board in front.</summary>
    public void Search(BrowserWindow? window = null, BoardRect board = default)
    {
        (FromScreen, Review, Screen, _reportKey) = (true, false, null, null);
        Game.ForgetScreen();
        Watch();
        _watcher!.Follow = true;
        _watcher.Restart(window, board);
        Refresh();
    }

    /// <summary>Loads a FEN position or a PGN game, which replaces the board on screen.</summary>
    public FenError Import(string text)
    {
        // A position being followed must be forgotten first, or the import would be taken for a correction of the picture.
        _reportKey = _finishedKey = null;
        var error = Rules.TryNormalize(text, out _);
        var isGame = error == FenError.Format && Rules.ReadPgn(text) is not null;
        if (error != FenError.None && !isGame) return error;
        Game.ForgetScreen();
        if (isGame) Game.LoadPgn(text);
        else Game.Load(text);
        (FromScreen, Review) = (false, isGame);
        _watcher?.Follow = false;
        Refresh();
        return FenError.None;
    }

    /// <summary>Runs an action on the game (navigation, move, correction...) and analyses the result.</summary>
    public T Do<T>(Func<GameTracker, T> action)
    {
        var result = action(Game);
        Refresh();
        return result;
    }

    /// <summary>Takes new settings into account.</summary>
    public void Apply()
    {
        _watcher?.Interval = TimeSpan.FromMilliseconds(Settings.RefreshMilliseconds);
        Refresh();
    }

    public async ValueTask DisposeAsync()
    {
        Stop();
        await _reportWork;
        if (_analyzer is not null) await _analyzer.DisposeAsync();
    }

    private void Watch()
    {
        if (_watcher is not null) return;
        var watcher = _watcher = createWatcher?.Invoke() ?? new BoardWatcher(_memory ??= new PieceMemory(AppSettings.PieceMemoryPath));
        watcher.Follow = FromScreen;
        watcher.Interval = TimeSpan.FromMilliseconds(Settings.RefreshMilliseconds);
        watcher.Updated += update => post(() => { if (_watcher == watcher) OnWatch(update); });
        watcher.Start();
    }

    internal void OnWatch(WatchUpdate update)
    {
        // Sent just before an import or a new search: no longer what the user asked for.
        if (FromScreen ? update.State == WatchState.Guarding : update.State is WatchState.Following or WatchState.Searching) return;
        Screen = update;
        if (update is { State: WatchState.Following, Reading: { } reading })
        {
            Game.Observe(reading, update.StableFor);
            Review = update.Access == PageAccess.Review;
        }
        Refresh();
    }

    private string GameKey => $"{Game.StartFen}|{string.Join(' ', Game.Moves.Select(m => m.Uci))}";

    private void RefreshReport()
    {
        if (_reportKey is not null && _reportKey != GameKey) _reportKey = null;          // another game, or a move changed
        // As for the recommendations: nothing runs before the first check for live games, nor while one is open.
        var run = _reportKey is not null && _reportedKey != _reportKey && (Finished || (Screen is not null && !Blocked));
        if (!run)
        {
            _reporting?.Cancel();
            _reporting = null;
        }
        else if (_reporting is null) _reportWork = WriteReportAsync(_reportWork, _reportKey!, _reporting = new());
    }

    private async Task WriteReportAsync(Task previous, string key, CancellationTokenSource cancel)
    {
        ReportProgress = 0;
        var (start, moves, options) = (Game.StartFen, Game.Moves.ToList(), new EngineOptions(EnginePath, Settings.Threads, Settings.HashMb));
        void Finish(Action action) => post(() =>
        {
            if (_reporting != cancel) return;                                              // closed or restarted meanwhile
            action();
            Refresh();
        });
        try
        {
            await previous.ConfigureAwait(false);
            var report = await Task.Run(() => GameReviewer.RunAsync(start, moves, options, done => Finish(() => ReportProgress = done / (moves.Count + 1.0)), cancel.Token)).ConfigureAwait(false);
            Finish(() => (_report, _reportedKey, _reporting) = (report, key, null));
        }
        catch (OperationCanceledException) { /* closed by the user, or a live game was opened */ }
        catch (EngineException e) { Finish(() => (_reportKey, _reporting, Engine, EngineError) = (null, null, EngineState.Failed, e.Message)); }
    }

    private void Refresh()
    {
        RefreshReport();
        var limits = new SearchLimits(Settings.MaxDepth, TimeSpan.FromSeconds(Settings.AnalysisSeconds));
        var options = new EngineOptions(EnginePath, Settings.Threads, Settings.HashMb);
        // Screen is null until the first check for live games has come back: nothing is analysed before that.
        var allowed = Active && !InReport && Screen is not null && !Blocked && (!FromScreen || (Screen.State == WatchState.Following && Game.MatchesScreen))
            && Game.Status is not (GameStatus.Checkmate or GameStatus.Stalemate or GameStatus.InsufficientMaterial);
        var request = allowed ? $"{Game.UciPosition}|{limits}|{options}" : null;
        if (request != _request)
        {
            _request = request;
            Best = request is null ? null : _finished.GetValueOrDefault(request);
            if (request is null || Best is not null) _analyzer?.Stop();
            else StartAnalyzer().Analyze(Game.UciPosition, Game.Fen, options, limits);
        }
        Changed?.Invoke();
    }

    private Analyzer StartAnalyzer()
    {
        if (_analyzer is not null) return _analyzer;
        _analyzer = new Analyzer();
        _analyzer.Recommended += best => post(() =>
        {
            if (_request is null || best.Fen != Game.Fen) return;      // late answer about a position already left
            Best = best;
            Changed?.Invoke();
        });
        _analyzer.StateChanged += (state, error) => post(() =>
        {
            (Engine, EngineError) = (state, error);
            if (state == EngineState.Idle && _request is not null && Best?.Fen == Game.Fen) _finished[_request] = Best;
            Changed?.Invoke();
        });
        return _analyzer;
    }
}
