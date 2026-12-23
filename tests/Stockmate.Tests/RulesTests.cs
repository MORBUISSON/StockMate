namespace Stockmate.Tests;

public class RulesTests
{
    // Reference node counts: https://www.chessprogramming.org/Perft_Results. Together these positions exercise castling through
    // and out of check, en passant (including pinned pawns), promotions with and without capture, and discovered checks.
    [Theory]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", 3, 8902)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 2, 2039)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", 3, 2812)]
    [InlineData("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", 3, 9467)]
    [InlineData("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", 2, 1486)]
    public void Legal_move_counts_match_the_reference(string fen, int depth, long expected) => Assert.Equal(expected, Perft(fen, depth));

    private static long Perft(string fen, int depth) =>
        depth == 1 ? Rules.LegalMoves(fen).Count() : Rules.LegalMoves(fen).Sum(m => Perft(m.FenAfter, depth - 1));

    [Theory]
    [InlineData("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1", "e1g1", "O-O", "r3k2r/8/8/8/8/8/8/R4RK1 b kq - 1 1")]
    [InlineData("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1", "e1c1", "O-O-O", "r3k2r/8/8/8/8/8/8/2KR3R b kq - 1 1")]
    [InlineData("r3k2r/8/8/8/8/8/8/R3K2R b KQkq - 0 1", "e8g8", "O-O", "r4rk1/8/8/8/8/8/8/R3K2R w KQ - 1 2")]
    [InlineData("4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 2", "e5d6", "exd6", "4k3/8/3P4/8/8/8/8/4K3 b - - 0 2")]
    [InlineData("3n1k2/4P3/8/8/8/8/8/4K3 w - - 0 1", "e7d8q", "exd8=Q+", "3Q1k2/8/8/8/8/8/8/4K3 b - - 0 1")]
    [InlineData("8/4P1k1/8/8/8/8/8/4K3 w - - 0 1", "e7e8n", "e8=N+", "4N3/6k1/8/8/8/8/8/4K3 b - - 0 1")]
    public void Special_moves_use_engine_notation_and_give_the_right_position(string fen, string uci, string san, string after)
    {
        var move = Assert.Single(Rules.LegalMoves(fen), m => m.Uci == uci);
        Assert.Equal(san, move.San);
        Assert.Equal(after, move.FenAfter);
    }

    [Theory]
    [InlineData("r3k2r/8/8/8/8/8/5r2/R3K2R w KQkq - 0 1", "e1g1")]                    // king would cross and stay in check
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", "e2e5")]
    [InlineData("8/8/8/8/k2Pp2Q/8/8/3K4 b - d3 0 1", "e4d3")]                         // en passant would uncover the king
    public void Illegal_moves_are_never_generated(string fen, string uci) => Assert.DoesNotContain(Rules.LegalMoves(fen), m => m.Uci == uci);

    [Fact]
    public void Partial_fen_is_completed_and_impossible_castling_is_dropped()
    {
        Assert.Equal(FenError.None, Rules.TryNormalize("  rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR  ", out var fen));
        Assert.Equal("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w - - 0 1", fen);
        Assert.Equal(FenError.None, Rules.TryNormalize("4k3/8/8/8/8/8/8/4K2R w KQkq -", out fen));
        Assert.Equal("4k3/8/8/8/8/8/8/4K2R w K - 0 1", fen);
    }

    [Theory]
    [InlineData("", FenError.Format)]
    [InlineData("hello", FenError.Format)]
    [InlineData("8/8/8/8/8/8/8 w - - 0 1", FenError.Format)]
    [InlineData("4k3/9/8/8/8/8/8/4K3 w - - 0 1", FenError.Format)]
    [InlineData("4k3/8/8/8/8/8/8/4K3 x - - 0 1", FenError.Format)]
    [InlineData("4k3/8/8/8/8/8/8/4K3 w - e9 0 1", FenError.Format)]
    [InlineData("4k3/8/8/8/8/8/8/8 w - - 0 1", FenError.WhiteKing)]
    [InlineData("4k3/8/8/8/8/8/8/K3K3 w - - 0 1", FenError.WhiteKing)]
    [InlineData("8/8/8/8/8/8/8/4K3 w - - 0 1", FenError.BlackKing)]
    [InlineData("4k2P/8/8/8/8/8/8/4K3 w - - 0 1", FenError.PawnRank)]
    [InlineData("4k3/8/8/8/8/PPP5/PPPPPPPP/4K3 w - - 0 1", FenError.TooManyPieces)]
    [InlineData("4k3/8/8/8/8/8/8/4RK2 w - - 0 1", FenError.OpponentInCheck)]
    public void Unusable_positions_are_refused_with_a_reason(string fen, FenError expected) => Assert.Equal(expected, Rules.TryNormalize(fen, out _));

    [Theory]
    [InlineData("rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3", GameStatus.Checkmate)]
    [InlineData("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1", GameStatus.Stalemate)]
    [InlineData("4k3/8/8/8/8/8/4R3/4K3 b - - 0 1", GameStatus.Check)]
    [InlineData("4k3/8/8/8/8/8/8/4KB2 w - - 0 1", GameStatus.InsufficientMaterial)]
    [InlineData("4k3/8/8/8/8/8/4P3/4K2R w K - 100 90", GameStatus.FiftyMoves)]
    [InlineData(Rules.StartFen, GameStatus.Ongoing)]
    public void Game_status_is_recognised(string fen, GameStatus expected) => Assert.Equal(expected, Rules.Status(fen));

    [Fact]
    public void Pgn_with_comments_clocks_and_nested_variations_keeps_only_the_main_line()
    {
        const string pgn = """
            [Event "Live Chess"]
            [Site "Chess.com"]
            [Event "Duplicate"]
            [Result "1-0"]

            1. e4 {[%clk 0:09:59]} e5 {a (strange) comment with Nf3} 2. Nf3 $1 (2. f4 exf4 (2... d5 3. exd5) 3. Nf3) 2... Nc6
            3. Bb5 a6 ; rest of line comment Ke2
            4. Bxc6 dxc6 5. O-O 1-0
            """;
        var game = Rules.ReadPgn(pgn);
        Assert.NotNull(game);
        Assert.Equal(["e4", "e5", "Nf3", "Nc6", "Bb5", "a6", "Bxc6", "dxc6", "O-O"], game.Value.Moves.Select(m => m.San));
        Assert.Equal("Chess.com", game.Value.Headers["Site"]);
        Assert.StartsWith("r1bqkbnr/1pp2ppp/p1p5/4p3/4P3/5N2/PPPP1PPP/RNBQ1RK1 b kq", game.Value.Moves[^1].FenAfter);
    }

    [Theory]
    [InlineData("1. e3 a5 2. Qh5 Ra6 3. Qxa5 h5 4. h4 Rah6 5. Qxc7 f6 6. Qxd7+ Kf7 7. Qxb7 Qd3 8. Qxb8 Qh7 9. Qxc8 Kg6 10. Qe6 1/2-1/2", "Qe6")]     // stalemate
    [InlineData("[SetUp \"1\"]\n[FEN \"r2r4/pp3pkp/6p1/1b1Pp3/4Pq2/1B4N1/P1R3PP/Q6K w - e6 0 25\"]\n\n25. dxe6+ *", "dxe6+")]                        // discovered by en passant
    [InlineData("1. e4 e5 2. Qh5 Nc6 3. Bc4 Nf6 4. Qxf7 1-0", "Qxf7#")]
    [InlineData("[SetUp \"1\"]\n[FEN \"4k3/P7/8/8/8/8/8/4K3 w - - 0 1\"]\n\n1. a8=R *", "a8=R+")]
    public void Every_way_to_write_the_end_of_a_move_is_read(string pgn, string last) => Assert.Equal(last, Rules.ReadPgn(pgn)?.Moves[^1].San);

    [Theory]
    [InlineData("1. e4 e5 2. Ke3")]
    [InlineData("not a game")]
    [InlineData("")]
    public void Unreadable_pgn_is_refused(string pgn) => Assert.Null(Rules.ReadPgn(pgn));
}
