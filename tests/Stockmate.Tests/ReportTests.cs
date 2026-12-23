using System.Diagnostics;
using Stockmate.Engine;

namespace Stockmate.Tests;

public class ReportTests
{
    private const string Opera = "1. e4 e5 2. Nf3 d6 3. d4 Bg4 4. dxe5 Bxf3 5. Qxf3 dxe5 6. Bc4 Nf6 7. Qb3 Qe7 8. Nc3 c6 9. Bg5 b5 10. Nxb5 cxb5 11. Bxb5+ Nbd7 12. O-O-O Rd8 13. Rxd7 Rxd7 14. Rd1 Qe6 15. Bxd7+ Nxd7 16. Qb8+ Nxb8 17. Rd8# 1-0";
    private static readonly EngineOptions Options = new(EngineTests.StockfishPath, Threads: 2, HashMb: 64);

    private static GameReport Build(string pgn, params (int Cp, string? Best, int? Second)[] evaluations)
    {
        var (start, moves, _) = Rules.ReadPgn(pgn)!.Value;
        return GameReport.Build(start, moves, [.. evaluations.Select(e => new Evaluation(new Score(e.Cp, null), e.Best, e.Second is { } s ? new Score(s, null) : null, e.Best is null ? null : [e.Best]))]);
    }

    [Fact]
    public async Task A_famous_game_is_judged_the_way_people_judge_it()
    {
        var (start, moves, _) = Rules.ReadPgn(Opera)!.Value;
        var (clock, done) = (Stopwatch.StartNew(), new List<int>());
        var report = await GameReviewer.RunAsync(start, moves, Options, done.Add, TestContext.Current.CancellationToken, new SearchLimits(14, TimeSpan.FromMilliseconds(400)));
        TestContext.Current.TestOutputHelper!.WriteLine($"{clock.ElapsedMilliseconds} ms, {report.Opening}, white {report.White.Accuracy:F1} black {report.Black.Accuracy:F1} phases {string.Join('/', report.White.Phases)}\n"
            + string.Join('\n', report.Moves.Select(m => $"{(m.White ? "" : "   ")}{m.Move.San} {m.Class} {m.Accuracy:F0} {m.Before}->{m.After} best {m.Best?.San} line {string.Join(' ', m.Line.Select(l => l.San))} hanging {(m.Hanging is { } h ? Cells.Name(h) : "")}")));

        Assert.Equal(Enumerable.Range(1, moves.Count + 1), done);
        Assert.StartsWith("Philidor Defense", report.Opening);
        MoveClass Of(string san) => report.Moves.First(m => m.Move.San == san).Class;
        Assert.Equal(MoveClass.Book, Of("Nf3"));
        Assert.Equal(MoveClass.Brilliant, Of("Qb8+"));
        Assert.Equal(MoveClass.Forced, Of("Nxb8"));
        Assert.Equal(MoveClass.Best, Of("Rd8#"));
        Assert.Null(report.Moves.First(m => m.Move.San == "Bxf3").Hanging);              // an exchange, not a piece given away
        Assert.True(report.White.Accuracy > report.Black.Accuracy + 5);
        Assert.Equal(17, report.White.Counts.Values.Sum());
        Assert.Equal(16, report.Black.Counts.Values.Sum());
        Assert.All(report.Moves.Where(m => m.Best is not null), m => Assert.NotEqual(m.Move.Uci, m.Best!.Uci));
    }

    [Fact]
    public void Chances_lost_decide_the_class_of_a_move()
    {
        // The same quiet move, out of the opening book, with a different score afterwards.
        const string pgn = "[FEN \"4k3/pppppppp/8/8/8/8/PPPPPPPP/4K3 w - - 0 1\"]\n\n1. h3 *";
        MoveClass After(int cp) => Build(pgn, (0, "e2e4", -10), (cp, "e7e5", 0)).Moves[0].Class;
        Assert.Equal([MoveClass.Excellent, MoveClass.Good, MoveClass.Inaccuracy, MoveClass.Mistake, MoveClass.Blunder], new[] { -10, -40, -80, -160, -500 }.Select(After));
        Assert.Equal(MoveClass.Great, Build(pgn, (0, "h2h3", -300), (0, "e7e5", 0)).Moves[0].Class);
        Assert.Equal(MoveClass.Best, Build(pgn, (0, "h2h3", -20), (-30, "e7e5", 0)).Moves[0].Class);
    }

    [Fact]
    public void Black_is_judged_from_its_own_side_and_a_chance_not_taken_is_a_miss()
    {
        const string pgn = "[FEN \"4k3/pppppppp/8/8/8/8/PPPPPPPP/4K3 w - - 0 1\"]\n\n1. h3 h6 2. a3 *";
        var report = Build(pgn, (0, "e2e4", 0), (-400, "e7e5", -300), (0, "e2e4", 0), (0, "e7e5", 0));
        Assert.Equal([MoveClass.Blunder, MoveClass.Miss, MoveClass.Excellent], report.Moves.Select(m => m.Class));
        Assert.Equal("e5", report.Moves[1].Best!.San);
        Assert.Equal(50, report.Chances[0], 3);
        Assert.True(report.Chances[1] < 20);
    }

    [Theory]
    [InlineData("4k3/8/3p4/4N3/8/8/8/4K3 b - - 0 1", "e5", 3)]                 // undefended knight
    [InlineData("4k3/8/3p4/4N3/3P4/8/8/4K3 b - - 0 1", "e5", 2)]               // defended, but taken by a pawn
    [InlineData("4k3/8/5n2/8/4P3/3P4/8/4K3 b - - 0 1", "e4", 0)]               // a defended pawn is not worth a knight
    [InlineData("4k3/4r3/3p4/4N3/8/8/8/K7 w - - 0 1", "e5", 0)]                // nobody attacks its own piece
    public void An_exchange_is_counted_to_the_end(string fen, string square, int gain) => Assert.Equal(gain, GameReport.Gain(fen, Cells.Index(square)));

    [Fact]
    public void Accuracy_follows_the_published_formula()
    {
        Assert.Equal(100, GameReport.MoveAccuracy(0));
        Assert.Equal(64.6, GameReport.MoveAccuracy(10), .1);
        Assert.Equal(100, GameReport.Accuracy([50, 50, 50, 50, 50], [100, 100, 100, 100], whiteStarts: true, white: true)!.Value, 6);
        Assert.Null(GameReport.Accuracy([50], [], true, true));
        Assert.Null(GameReport.Accuracy([50, 40], [64], whiteStarts: true, white: false));
        // The quiet move (weight 0.5) hardly counts next to the blunder (weight 12): (20 * 12 + 100 * 0.5) / 12.5 = 23.2, harmonic mean 33.3.
        Assert.Equal((23.2 + 33.333) / 2, GameReport.Accuracy([80, 20, 20, 20], [20, 100, 100], true, true)!.Value, .01);
    }

    [Fact]
    public async Task Cancelling_a_report_stops_it_quickly()
    {
        var (start, moves, _) = Rules.ReadPgn(Opera)!.Value;
        using var cancel = new CancellationTokenSource(700);
        var clock = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GameReviewer.RunAsync(start, moves, Options, _ => { }, cancel.Token));
        Assert.True(clock.ElapsedMilliseconds < 4000, $"{clock.ElapsedMilliseconds} ms");
    }
}
