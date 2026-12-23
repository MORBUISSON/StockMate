namespace Stockmate.Tests;

public class GameTrackerTests
{
    private static readonly TimeSpan Now = TimeSpan.FromMilliseconds(200);

    private static BoardReading See(string fen, bool whiteAtBottom = true, bool? hint = null, params int[] highlighted) =>
        new(whiteAtBottom ? Cells.FromFen(fen) : Cells.Rotate(Cells.FromFen(fen)), hint, highlighted);

    private static GameTracker Following(string fen, bool whiteAtBottom = true)
    {
        var tracker = new GameTracker();
        tracker.Observe(See(fen, whiteAtBottom), Now);
        return tracker;
    }

    /// <summary>Shows every position of a game, one after the other, and checks that the exact FEN is recovered from the pictures.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_whole_game_is_followed_from_pictures_alone(bool whiteAtBottom)
    {
        // Contains an en passant capture, castling on both sides and an underpromotion with capture.
        var game = Rules.ReadPgn("1. e4 e6 2. e5 d5 3. exd6 Bxd6 4. Nf3 Nf6 5. Be2 O-O 6. O-O b5 7. a4 b4 8. a5 b3 9. a6 bxc2 10. Nc3 cxd1=N 11. Rxd1 Bxa6")!.Value;
        var tracker = Following(Rules.StartFen, whiteAtBottom);
        Assert.Equal(whiteAtBottom, tracker.WhiteAtBottom);
        foreach (var move in game.Moves)
        {
            Assert.Equal(Observation.Moved, tracker.Observe(See(move.FenAfter, whiteAtBottom), Now));
            Assert.Equal(move.FenAfter, tracker.Fen);
        }
        Assert.Equal(game.Moves.Select(m => m.San), tracker.Moves.Select(m => m.San));
    }

    [Fact]
    public void Two_moves_played_between_two_pictures_are_both_found()
    {
        var game = Rules.ReadPgn("1. e4 d5 2. exd5 Qxd5 3. Nc3 Qa5 4. d4 Nf6")!.Value;
        var tracker = Following(Rules.StartFen);
        foreach (var i in new[] { 1, 3, 5, 7 }) Assert.Equal(Observation.Moved, tracker.Observe(See(game.Moves[i].FenAfter), Now));
        Assert.Equal(game.Moves.Select(m => m.Uci), tracker.Moves.Select(m => m.Uci));
    }

    [Fact]
    public void Flipping_the_board_keeps_the_position()
    {
        var after = Rules.ReadPgn("1. e4 e5 2. Nf3")!.Value.Moves[^1].FenAfter;
        var tracker = Following(after);
        var fen = tracker.Fen;
        Assert.Equal(Observation.Unchanged, tracker.Observe(See(after, whiteAtBottom: false), Now));
        Assert.False(tracker.WhiteAtBottom);
        Assert.Equal(fen, tracker.Fen);
    }

    [Fact]
    public void Stepping_through_a_review_returns_to_known_positions()
    {
        var game = Rules.ReadPgn("1. e4 e5 2. Nf3 Nc6 3. Bb5 a6")!.Value;
        var tracker = Following(Rules.StartFen);
        foreach (var move in game.Moves) tracker.Observe(See(move.FenAfter), Now);

        Assert.Equal(Observation.Navigated, tracker.Observe(See(game.Moves[1].FenAfter), Now));
        Assert.Equal((2, 6), (tracker.Ply, tracker.Moves.Count));
        Assert.Equal(Observation.Navigated, tracker.Observe(See(game.Moves[5].FenAfter), Now));
        Assert.Equal(game.Moves[5].FenAfter, tracker.Fen);
        Assert.Equal(Observation.Navigated, tracker.Observe(See(Rules.StartFen), Now));
        Assert.Equal(0, tracker.Ply);
    }

    [Fact]
    public void A_piece_in_mid_air_does_not_reset_the_game()
    {
        var tracker = Following(Rules.StartFen);
        var dragging = See("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKB1R w - - 0 1");
        Assert.Equal(Observation.Pending, tracker.Observe(dragging, Now));
        Assert.Equal(Rules.StartFen, tracker.Fen);
        Assert.Equal(Observation.Moved, tracker.Observe(See("rnbqkbnr/pppppppp/8/8/8/5N2/PPPPPPPP/RNBQKB1R b - - 0 1"), Now));
        Assert.Equal("Nf3", tracker.LastMove!.San);
        Assert.Equal(Observation.NewPosition, tracker.Observe(See("rnbqkbnr/pppppppp/8/8/8/5N2/PPPPPPPP/RNBQK2R w - - 0 1"), GameTracker.DragTimeout));
    }

    [Fact]
    public void An_unrelated_position_starts_a_new_game()
    {
        var tracker = Following(Rules.StartFen);
        Assert.Equal(Observation.NewPosition, tracker.Observe(See("4k3/8/8/8/8/8/4P3/4K2R w - - 0 1"), Now));
        Assert.Equal("4k3/8/8/8/8/8/4P3/4K2R w K - 0 1", tracker.Fen);
        Assert.Empty(tracker.Moves);
    }

    [Fact]
    public void Side_to_move_comes_from_the_highlighted_last_move()
    {
        const string placement = "r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R";
        var blackJustMoved = new GameTracker();
        blackJustMoved.Observe(See(placement, true, null, Cells.Index("b8"), Cells.Index("c6")), Now);
        Assert.True(blackJustMoved.WhiteToMove);

        var whiteJustMoved = new GameTracker();
        whiteJustMoved.Observe(See(placement, true, null, Cells.Index("g1"), Cells.Index("f3")), Now);
        Assert.False(whiteJustMoved.WhiteToMove);
    }

    [Fact]
    public void A_side_in_check_is_the_side_to_move() =>
        Assert.False(Following("4k3/8/8/8/8/8/4R3/4K3 w - - 0 1").WhiteToMove);

    [Fact]
    public void Orientation_is_found_without_coordinates()
    {
        const string endgame = "8/5pk1/6p1/8/8/1P6/PK6/8 w - - 0 1";
        Assert.False(Following(endgame, whiteAtBottom: false).WhiteAtBottom);
        Assert.StartsWith("8/5pk1/6p1/8/8/1P6/PK6/8", Following(endgame, whiteAtBottom: false).Fen);
        Assert.True(Following(endgame).WhiteAtBottom);
    }

    [Fact]
    public void Coordinates_win_over_the_look_of_the_position()
    {
        // Advanced pawns and swapped kings: only the coordinates can tell.
        const string misleading = "6K1/1P6/8/8/8/8/6p1/1k6 w - - 0 1";
        var tracker = new GameTracker();
        tracker.Observe(See(misleading, true, hint: true), Now);
        Assert.True(tracker.WhiteAtBottom);
        Assert.StartsWith("6K1/1P6/8/8/8/8/6p1/1k6", tracker.Fen);
    }

    [Fact]
    public void A_manual_correction_survives_a_recogniser_that_keeps_misreading_the_pieces()
    {
        // This artwork makes every bishop look like a pawn.
        static BoardReading Misread(string fen) => new(Cells.FromFen(fen).Replace('B', 'P').Replace('b', 'p'), null, []);
        var game = Rules.ReadPgn("1. e4 e5 2. Bc4 Nc6 3. Bb5 a6")!.Value;
        var tracker = new GameTracker();
        Assert.Equal(Observation.Invalid, tracker.Observe(Misread(game.Moves[1].FenAfter), Now));     // "pawns" on the first rank
        Assert.False(tracker.MatchesScreen);
        Assert.Equal(FenError.None, tracker.Load(game.Moves[1].FenAfter));
        Assert.Equal(Observation.Unchanged, tracker.Observe(Misread(game.Moves[1].FenAfter), Now));
        foreach (var move in game.Moves.Skip(2)) Assert.Equal(Observation.Moved, tracker.Observe(Misread(move.FenAfter), Now));
        Assert.Equal(["Bc4", "Nc6", "Bb5", "a6"], tracker.Moves.Select(m => m.San));
    }

    [Fact]
    public void The_initial_position_is_understood_whatever_the_artwork()
    {
        var unreadable = string.Concat(Cells.FromFen(Rules.StartFen).Select(c => Cells.Color(c) switch { 1 => 'P', -1 => 'q', _ => '.' }));
        var tracker = new GameTracker();
        Assert.Equal(Observation.NewPosition, tracker.Observe(new BoardReading(unreadable, null, []), Now));
        Assert.Equal(Rules.StartFen, tracker.Fen);
        var afterE4 = unreadable.ToCharArray();
        (afterE4[Cells.Index("e2")], afterE4[Cells.Index("e4")]) = ('.', 'N');
        Assert.Equal(Observation.Moved, tracker.Observe(new BoardReading(new string(afterE4), null, []), Now));
        Assert.Equal("e4", tracker.LastMove!.San);
    }

    [Fact]
    public void Flipping_by_hand_overrules_the_detected_orientation()
    {
        var tracker = Following("8/5pk1/6p1/8/8/1P6/PK6/8 w - - 0 1");
        Assert.Equal(Observation.NewPosition, tracker.Flip());
        Assert.False(tracker.WhiteAtBottom);
        Assert.StartsWith("8/6KP/6P1/8/8/1p6/1kp5/8", tracker.Fen);
        Assert.Equal(Observation.Unchanged, tracker.Observe(See("8/5pk1/6p1/8/8/1P6/PK6/8 w - - 0 1", true, hint: true), Now));
        Assert.False(tracker.WhiteAtBottom);
    }

    [Fact]
    public void Pictures_without_both_kings_are_rejected() =>
        Assert.Equal(Observation.Invalid, new GameTracker().Observe(See("8/8/8/8/8/8/4P3/4K3 w - - 0 1"), Now));

    [Fact]
    public void Repetition_is_counted_over_the_whole_game()
    {
        var tracker = new GameTracker();
        foreach (var uci in "g1f3 g8f6 f3g1 f6g8 b1c3 b8c6 c3b1 c6b8".Split(' '))
        {
            Assert.NotEqual(GameStatus.Repetition, tracker.Status);
            Assert.True(tracker.Play(uci));
        }
        Assert.Equal(GameStatus.Repetition, tracker.Status);
        Assert.StartsWith($"position fen {Rules.StartFen} moves g1f3 g8f6", tracker.UciPosition);
    }

    [Fact]
    public void Pgn_history_round_trips()
    {
        var tracker = new GameTracker();
        Assert.Equal(FenError.None, tracker.Load("4k3/8/8/8/8/8/4P3/4K3 b - - 0 12"));
        Assert.True(tracker.Play("e8e7"));
        Assert.True(tracker.Play("e2e4"));
        Assert.False(tracker.Play("e4e6"));
        var copy = new GameTracker();
        Assert.True(copy.LoadPgn(tracker.ToPgn()));
        Assert.Equal(tracker.StartFen, copy.StartFen);
        Assert.Equal(tracker.Moves, copy.Moves);
        Assert.Contains("12... Ke7 13. e4", tracker.ToPgn());
    }
}
