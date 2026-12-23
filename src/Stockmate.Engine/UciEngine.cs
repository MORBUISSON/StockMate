using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Stockmate.Engine;

/// <param name="Lines">How many of the best moves to evaluate; one is enough to recommend a move.</param>
public sealed record EngineOptions(string Path, int Threads, int HashMb, int Lines = 1);

/// <param name="Time">Null for no time limit.</param>
public sealed record SearchLimits(int Depth, TimeSpan? Time);

/// <summary>One engine process driven over UCI. Runs a single search at a time.</summary>
public sealed class UciEngine : IAsyncDisposable
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(10);

    private readonly Process _process;
    private readonly Channel<string> _output = Channel.CreateUnbounded<string>();
    private bool _searching;

    private UciEngine(Process process)
    {
        _process = process;
        _ = PumpAsync();
    }

    public string Name { get; private set; } = "";
    public EngineOptions Options { get; private set; } = new("", 0, 0);        // Lines is 1 in every engine until told otherwise
    internal int ProcessId => _process.Id;

    public static async Task<UciEngine> StartAsync(EngineOptions options, CancellationToken cancel = default)
    {
        Process process;
        try
        {
            process = Process.Start(new ProcessStartInfo(options.Path)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                WorkingDirectory = Path.GetDirectoryName(options.Path),
            })!;
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            throw new EngineException(e.Message, e);
        }

        var engine = new UciEngine(process);
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;      // the browser and the interface come first
            engine.Send("uci");
            await engine.WaitForAsync("uciok", line => { if (line.StartsWith("id name ")) engine.Name = line[8..]; }, cancel);
            await engine.ConfigureAsync(options, cancel);
            return engine;
        }
        catch (Exception e)
        {
            await engine.DisposeAsync();
            if (e is InvalidOperationException or Win32Exception) throw new EngineException("The engine closed during start-up.", e);
            throw;
        }
    }

    public async Task ConfigureAsync(EngineOptions options, CancellationToken cancel = default)
    {
        if (options.Threads != Options.Threads) Send($"setoption name Threads value {options.Threads}");
        if (options.HashMb != Options.HashMb) Send($"setoption name Hash value {options.HashMb}");
        if (options.Lines != Options.Lines) Send($"setoption name MultiPV value {options.Lines}");
        Options = options;
        Send("isready");
        await WaitForAsync("readyok", null, cancel);
    }

    /// <summary>Streams deeper and deeper results. Cancelling stops the search and ends the stream normally.</summary>
    /// <param name="position">A complete UCI "position" command.</param>
    public async IAsyncEnumerable<SearchInfo> AnalyzeAsync(string position, SearchLimits limits, [EnumeratorCancellation] CancellationToken cancel = default)
    {
        if (_searching) throw new InvalidOperationException("A search is already running.");
        _searching = true;
        Send(position);
        Send($"go depth {limits.Depth}" + (limits.Time is { } time ? $" movetime {(long)time.TotalMilliseconds}" : ""));
        using var stop = cancel.Register(() => { try { Send("stop"); } catch (EngineException) { /* reported by the reader */ } });
        try
        {
            SearchInfo? last = null;
            while (true)
            {
                var line = await ReadAsync(cancel.IsCancellationRequested ? ReplyTimeout : Timeout.InfiniteTimeSpan, cancel);
                if (line is null) continue;                                // cancelled: loop to wait for the final "bestmove"
                if (line.StartsWith("bestmove"))
                {
                    _searching = false;
                    var best = Uci.ParseBestMove(line);
                    if (!cancel.IsCancellationRequested && last is not null && best is not null && best != last.BestMove)
                        yield return last with { BestMove = best, Line = best };
                    yield break;
                }
                if (cancel.IsCancellationRequested || Uci.ParseInfo(line) is not { } info) continue;
                if (info.Rank == 1) last = info;
                yield return info;
            }
        }
        finally
        {
            if (_searching && !_output.Reader.Completion.IsCompleted)      // the caller left the loop early
            {
                Send("stop");
                await WaitForAsync("bestmove", null, CancellationToken.None);
            }
            _searching = false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                await _process.StandardInput.WriteAsync("stop\nquit\n");
                await _process.StandardInput.FlushAsync();
                using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _process.WaitForExitAsync(patience.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException)
        {
            try { _process.Kill(); } catch (Exception k) when (k is InvalidOperationException or Win32Exception) { /* already gone */ }
        }
        _process.Dispose();
    }

    private void Send(string command)
    {
        try
        {
            lock (_process)
            {
                _process.StandardInput.Write(command + "\n");
                _process.StandardInput.Flush();
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            throw new EngineException("The engine is no longer running.", e);
        }
    }

    private async Task PumpAsync()
    {
        try
        {
            while (await _process.StandardOutput.ReadLineAsync() is { } line) _output.Writer.TryWrite(line);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) { /* process ended */ }
        _output.Writer.TryComplete();
    }

    private async Task WaitForAsync(string expected, Action<string>? onLine, CancellationToken cancel)
    {
        while (true)
        {
            var line = await ReadAsync(ReplyTimeout, cancel);
            cancel.ThrowIfCancellationRequested();
            if (line!.StartsWith(expected)) return;
            onLine?.Invoke(line);
        }
    }

    /// <summary>Next output line, or null if <paramref name="cancel"/> fires while waiting.</summary>
    private async Task<string?> ReadAsync(TimeSpan timeout, CancellationToken cancel)
    {
        using var timer = new CancellationTokenSource(timeout);
        // Once cancelled, only the timeout may interrupt the wait for the engine's last words.
        using var either = cancel.IsCancellationRequested ? null : CancellationTokenSource.CreateLinkedTokenSource(timer.Token, cancel);
        try
        {
            return await _output.Reader.ReadAsync(either?.Token ?? timer.Token);
        }
        catch (ChannelClosedException e)
        {
            throw new EngineException("The engine stopped unexpectedly.", e);
        }
        catch (OperationCanceledException) when (!timer.IsCancellationRequested)
        {
            return null;
        }
        catch (OperationCanceledException e)
        {
            throw new EngineException("The engine does not answer.", e);
        }
    }
}
