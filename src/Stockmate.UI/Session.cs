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
        _watcher?.Dispose();
        (_watcher, Screen) = (null, null);
        Refresh();
    }

    /// <summary>Follows the screen, starting with the board in front.</summary>
    public void Search(BrowserWindow? window = null, BoardRect board = default)
    {
        (FromScreen, Review, Screen) = (true, false, null);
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
        if (_analyzer is not null) await _analyzer.DisposeAsync();
    }

    private void Watch()
    {
        if (_watcher is not null) return;
        var watcher = _watcher = createWatcher?.Invoke() ?? new BoardWatcher();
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

    private void Refresh()
    {
        var limits = new SearchLimits(Settings.MaxDepth, TimeSpan.FromSeconds(Settings.AnalysisSeconds));
        var options = new EngineOptions(EnginePath, Settings.Threads, Settings.HashMb);
        // Screen is null until the first check for live games has come back: nothing is analysed before that.
        var allowed = Active && Screen is not null && !Blocked && (!FromScreen || (Screen.State == WatchState.Following && Game.MatchesScreen))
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
