using Stockmate.Core;

namespace Stockmate.Engine;

public enum EngineState { Off, Starting, Analyzing, Idle, Failed }

/// <param name="Score">From White's point of view.</param>
/// <param name="Confidence">See <see cref="Core.Confidence"/>; not a probability of winning.</param>
public sealed record Recommendation(string Fen, LegalMove Move, Score Score, int Depth, TimeSpan Elapsed, int Confidence);

/// <summary>
/// Keeps one engine alive and always works on the latest position requested: a new request cancels the previous one, and a
/// crashed engine is restarted. Events are raised on background threads.
/// </summary>
public sealed class Analyzer : IAsyncDisposable
{
    // The first iterations take a few milliseconds and change their mind constantly: showing them would make the arrow flicker.
    private const int FirstDepthShown = 8;
    private static readonly TimeSpan LongestSilence = TimeSpan.FromMilliseconds(150);

    private readonly Lock _lock = new();
    private CancellationTokenSource _cancel = new();
    private Task _work = Task.CompletedTask;
    private UciEngine? _engine;

    public event Action<Recommendation>? Recommended;
    public event Action<EngineState, string?>? StateChanged;

    public string EngineName => _engine?.Name ?? "";
    internal int? EngineProcessId => _engine?.ProcessId;

    /// <param name="position">UCI "position" command, with the moves already played.</param>
    /// <param name="fen">The same position as a FEN, used to check every move the engine proposes.</param>
    public void Analyze(string position, string fen, EngineOptions options, SearchLimits limits) =>
        Replace((previous, cancel) => RunAsync(previous, position, fen, options, limits, cancel));

    public void Stop() => Replace(async (previous, _) =>
    {
        await previous;
        StateChanged?.Invoke(_engine is null ? EngineState.Off : EngineState.Idle, null);
    });

    public async ValueTask DisposeAsync()
    {
        Replace((previous, _) => previous);
        await _work;
        if (_engine is not null) await _engine.DisposeAsync();
        _engine = null;
    }

    private void Replace(Func<Task, CancellationToken, Task> next)
    {
        lock (_lock)
        {
            _cancel.Cancel();
            _cancel = new CancellationTokenSource();
            var (previous, token) = (_work, _cancel.Token);
            _work = Task.Run(() => next(previous, token), CancellationToken.None);
        }
    }

    private async Task RunAsync(Task previous, string position, string fen, EngineOptions options, SearchLimits limits, CancellationToken cancel)
    {
        await previous;
        for (var attempt = 1; !cancel.IsCancellationRequested; attempt++)
        {
            try
            {
                if (_engine is not null && _engine.Options.Path != options.Path) await ShutDownAsync();
                if (_engine is null)
                {
                    StateChanged?.Invoke(EngineState.Starting, null);
                    _engine = await UciEngine.StartAsync(options, cancel);
                }
                else if (_engine.Options != options) await _engine.ConfigureAsync(options, cancel);

                await SearchAsync(_engine, position, fen, limits, cancel);
                return;
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                await ShutDownAsync();       // interrupted halfway through a handshake: the engine's replies are out of step
                return;
            }
            catch (EngineException e)
            {
                await ShutDownAsync();
                if (attempt < 3) continue;
                StateChanged?.Invoke(EngineState.Failed, e.Message);
                return;
            }
        }
    }

    private async Task SearchAsync(UciEngine engine, string position, string fen, SearchLimits limits, CancellationToken cancel)
    {
        var legal = Rules.LegalMoves(fen).ToDictionary(m => m.Uci);
        if (legal.Count > 0)
        {
            StateChanged?.Invoke(EngineState.Analyzing, null);
            var whiteToMove = fen.Split(' ')[1] == "w";
            var iterations = new List<Iteration>();
            Recommendation? latest = null;
            var shown = false;
            await foreach (var info in engine.AnalyzeAsync(position, limits, cancel))
            {
                if (!legal.TryGetValue(info.BestMove, out var move)) continue;      // never show a move the rules do not allow
                iterations.Add(new Iteration(info.Depth, info.BestMove, info.Score.Comparable, info.Elapsed));
                latest = new Recommendation(fen, move, whiteToMove ? info.Score : info.Score.Negate(), info.Depth, info.Elapsed, Confidence.Estimate(iterations));
                shown = info.Depth >= FirstDepthShown || info.Elapsed >= LongestSilence;
                if (shown) Recommended?.Invoke(latest);
            }
            if (cancel.IsCancellationRequested) return;
            if (latest is not null && !shown) Recommended?.Invoke(latest);
        }
        if (!cancel.IsCancellationRequested) StateChanged?.Invoke(EngineState.Idle, null);
    }

    private async Task ShutDownAsync()
    {
        if (_engine is not null) await _engine.DisposeAsync();
        _engine = null;
    }
}
