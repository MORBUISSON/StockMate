using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Stockmate.Engine;

namespace Stockmate.Tests;

/// <summary>These tests drive the real Stockfish binary shipped with the application.</summary>
public class EngineTests
{
    public static readonly string StockfishPath = Path.Combine(RepositoryRoot(), "stockfish", "stockfish-windows-x86-64-universal.exe");
    private static readonly EngineOptions Options = new(StockfishPath, Threads: 1, HashMb: 16);
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    internal static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Stockmate.sln"))) folder = folder.Parent!;
        return folder.FullName;
    }

    [Fact]
    public void Scores_can_be_printed() => Assert.Contains("30", new Score(30, null).ToString());

    [Fact]
    public void Info_lines_are_parsed()
    {
        var info = Uci.ParseInfo("info depth 24 seldepth 33 multipv 1 score cp -81 nodes 1234567 nps 900000 hashfull 12 tbhits 0 time 1372 pv g1f3 g8f6 d2d4");
        Assert.Equal(new SearchInfo(24, new Score(-81, null), "g1f3", TimeSpan.FromMilliseconds(1372), "g1f3 g8f6 d2d4"), info);
        Assert.Equal(new Score(null, -3), Uci.ParseInfo("info depth 9 score mate -3 time 5 pv e7e8q")!.Score);
        Assert.Null(Uci.ParseInfo("info string NNUE evaluation using nn.nnue"));
        Assert.Null(Uci.ParseInfo("info depth 20 currmove e2e4 currmovenumber 1"));
        Assert.Null(Uci.ParseInfo("info depth 20 score cp 30 lowerbound time 3100 pv e2e4"));
        Assert.Null(Uci.ParseInfo("info depth 0 score mate 0"));
        Assert.Equal("e7e8q", Uci.ParseBestMove("bestmove e7e8q ponder a7a6"));
        Assert.Null(Uci.ParseBestMove("bestmove (none)"));
    }

    [Theory]
    [InlineData(80, null, "+0,8", "+0.8")]
    [InlineData(-1234, null, "-12,3", "-12.3")]
    [InlineData(0, null, "0,0", "0.0")]
    [InlineData(null, 3, "+M3", "+M3")]
    [InlineData(null, -2, "-M2", "-M2")]
    public void Scores_are_written_in_the_user_language(int? centipawns, int? mate, string french, string english)
    {
        var score = new Score(centipawns, mate);
        Assert.Equal(french, score.Format(CultureInfo.GetCultureInfo("fr-FR")));
        Assert.Equal(english, score.Format(CultureInfo.GetCultureInfo("en-US")));
    }

    [Theory]
    [InlineData("6k1/5ppp/8/8/8/8/8/R5K1 w - - 0 1", "a1a8", 1)]                      // back-rank mate
    [InlineData("r1bqkb1r/pppp1ppp/2n2n2/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR w KQkq - 4 4", "h5f7", 1)]
    [InlineData("1k6/3P4/8/8/8/8/6K1/8 w - - 0 1", "d7d8q", null)]                      // promotion, or the pawn is lost
    [InlineData("4k3/8/8/3pP3/8/8/8/3RK3 w - d6 0 2", null, null)]                     // en passant available
    [InlineData("r3k2r/8/8/8/8/8/8/R3K2R b KQkq - 0 1", null, null)]                   // castling available
    public async Task Stockfish_finds_the_best_move_and_it_is_legal(string fen, string? best, int? mateIn)
    {
        await using var engine = await UciEngine.StartAsync(Options, Cancel);
        Assert.StartsWith("Stockfish", engine.Name);
        var results = await engine.AnalyzeAsync($"position fen {fen}", new SearchLimits(12, TimeSpan.FromSeconds(5)), Cancel).ToListAsync(Cancel);
        Assert.NotEmpty(results);
        Assert.Equal(results.Select(r => r.Depth).Order(), results.Select(r => r.Depth));
        Assert.Contains(results[^1].BestMove, Rules.LegalMoves(fen).Select(m => m.Uci));
        if (best is not null) Assert.Equal(best, results[^1].BestMove);
        if (mateIn is not null) Assert.Equal(mateIn, results[^1].Score.MateIn);
    }

    [Fact]
    public async Task Depth_and_time_limits_are_respected()
    {
        await using var engine = await UciEngine.StartAsync(Options, Cancel);
        var byDepth = await engine.AnalyzeAsync($"position fen {Rules.StartFen}", new SearchLimits(9, null), Cancel).ToListAsync(Cancel);
        Assert.Equal(9, byDepth[^1].Depth);
        var clock = Stopwatch.StartNew();
        await engine.AnalyzeAsync($"position fen {Rules.StartFen}", new SearchLimits(99, TimeSpan.FromMilliseconds(400)), Cancel).ToListAsync(Cancel);
        Assert.InRange(clock.ElapsedMilliseconds, 300, 2000);
    }

    [Fact]
    public async Task Cancelling_or_leaving_a_search_leaves_the_engine_usable()
    {
        await using var engine = await UciEngine.StartAsync(Options, Cancel);
        var endless = new SearchLimits(99, null);
        using var stop = new CancellationTokenSource(300);
        var clock = Stopwatch.StartNew();
        await engine.AnalyzeAsync($"position fen {Rules.StartFen}", endless, stop.Token).ToListAsync(Cancel);
        Assert.InRange(clock.ElapsedMilliseconds, 250, 2000);
        await foreach (var info in engine.AnalyzeAsync($"position fen {Rules.StartFen}", endless, Cancel)) if (info.Depth >= 5) break;
        var mate = await engine.AnalyzeAsync("position fen 6k1/5ppp/8/8/8/8/8/R5K1 w - - 0 1", new SearchLimits(5, null), Cancel).ToListAsync(Cancel);
        Assert.Equal("a1a8", mate[^1].BestMove);
    }

    [Fact]
    public async Task Disposing_leaves_no_process_behind()
    {
        var engine = await UciEngine.StartAsync(Options, Cancel);
        using var process = Process.GetProcessById(engine.ProcessId);
        await engine.DisposeAsync();
        Assert.True(process.WaitForExit(2000));
    }

    [Theory]
    [InlineData(@"C:\does\not\exist.exe")]
    [InlineData(@"C:\Windows\System32\whoami.exe")]            // a program, but not a UCI engine
    public async Task A_wrong_engine_is_reported(string path) =>
        await Assert.ThrowsAsync<EngineException>(() => UciEngine.StartAsync(Options with { Path = path }, Cancel));

    private sealed class Recorder
    {
        public readonly BlockingCollection<Recommendation> Moves = [];
        public readonly ConcurrentQueue<(EngineState State, string? Detail)> States = [];

        public Recorder(Analyzer analyzer)
        {
            analyzer.Recommended += Moves.Add;
            analyzer.StateChanged += (state, detail) => States.Enqueue((state, detail));
        }

        public Recommendation Next(Func<Recommendation, bool> match)
        {
            using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (true) if (Moves.Take(patience.Token) is var move && match(move)) return move;
        }

        public async Task<string?> Reaches(EngineState expected)
        {
            for (var i = 0; i < 400; i++, await Task.Delay(50, Cancel))
                if (States.LastOrDefault() is var (state, detail) && state == expected) return detail;
            throw new TimeoutException($"{expected} not reached: {string.Join(", ", States)}");
        }
    }

    [Fact]
    public async Task Analyzer_follows_the_latest_position_only()
    {
        await using var analyzer = new Analyzer();
        var seen = new Recorder(analyzer);
        var tracker = new GameTracker();
        foreach (var uci in "e2e4 e7e5 g1f3 b8c6 f1b5".Split(' '))
        {
            Assert.True(tracker.Play(uci));
            analyzer.Analyze(tracker.UciPosition, tracker.Fen, Options, new SearchLimits(12, null));
        }
        var last = seen.Next(m => m.Depth == 12);
        Assert.Equal(tracker.Fen, last.Fen);
        await seen.Reaches(EngineState.Idle);
        Assert.InRange(last.Confidence, 1, 99);
        Assert.All(seen.Moves, m => Assert.Equal(tracker.Fen, m.Fen));
        analyzer.Stop();
    }

    [Fact]
    public async Task Scores_are_reported_from_the_white_side()
    {
        await using var analyzer = new Analyzer();
        var seen = new Recorder(analyzer);
        const string whiteIsAQueenUp = "4k3/8/8/8/8/8/8/3QK3 b - - 0 1";
        analyzer.Analyze($"position fen {whiteIsAQueenUp}", whiteIsAQueenUp, Options, new SearchLimits(10, null));
        Assert.True(seen.Next(_ => true).Score.Comparable > 300);
    }

    [Fact]
    public async Task A_crashed_engine_is_restarted()
    {
        await using var analyzer = new Analyzer();
        var seen = new Recorder(analyzer);
        analyzer.Analyze($"position fen {Rules.StartFen}", Rules.StartFen, Options, new SearchLimits(99, null));
        seen.Next(_ => true);
        var crashed = analyzer.EngineProcessId!.Value;
        Process.GetProcessById(crashed).Kill();
        for (var i = 0; i < 200 && (analyzer.EngineProcessId ?? crashed) == crashed; i++) await Task.Delay(50, Cancel);
        while (seen.Moves.TryTake(out _)) { }
        Assert.Equal(Rules.StartFen, seen.Next(_ => true).Fen);
        Assert.NotEqual(crashed, analyzer.EngineProcessId);
    }

    [Fact]
    public async Task Checkmate_gives_no_recommendation_and_a_broken_engine_reports_failure()
    {
        await using var analyzer = new Analyzer();
        var seen = new Recorder(analyzer);
        const string mated = "rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3";
        analyzer.Analyze($"position fen {mated}", mated, Options, new SearchLimits(8, null));
        await seen.Reaches(EngineState.Idle);
        Assert.Empty(seen.Moves);
        analyzer.Analyze($"position fen {Rules.StartFen}", Rules.StartFen, Options with { Path = @"C:\missing.exe" }, new SearchLimits(8, null));
        Assert.NotNull(await seen.Reaches(EngineState.Failed));
    }
}
