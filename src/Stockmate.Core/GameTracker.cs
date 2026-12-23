using System.Text;

namespace Stockmate.Core;

/// <summary>What the recogniser sees, before any chess knowledge is applied.</summary>
/// <param name="Cells">64 characters in screen order (top-left first), '.' = empty.</param>
/// <param name="WhiteAtBottom">Orientation read from the board's coordinates, or null when they are not readable.</param>
/// <param name="Highlighted">Screen cells whose background differs from the others (usually the last move).</param>
public sealed record BoardReading(string Cells, bool? WhiteAtBottom, IReadOnlyList<int> Highlighted);

public enum Observation
{
    /// <summary>Same position as before (the board may have been flipped).</summary>
    Unchanged,
    /// <summary>One or two legal moves were played.</summary>
    Moved,
    /// <summary>The board went back or forward to a known position of the game.</summary>
    Navigated,
    /// <summary>Unrelated position: the game starts over from it.</summary>
    NewPosition,
    /// <summary>Not explained by a legal move yet, e.g. a piece being dragged. Ask again once it has been stable for longer.</summary>
    Pending,
    /// <summary>Not a legal chess position.</summary>
    Invalid,
}

/// <summary>
/// The game being analysed. A picture only shows where the pieces are; this class finds which legal moves explain what is
/// on screen, so that side to move, castling rights, en passant and repetitions stay exact.
/// </summary>
public sealed class GameTracker
{
    /// <summary>A board that differs by a few cells is usually a piece in mid-air: wait this long before believing it.</summary>
    public static readonly TimeSpan DragTimeout = TimeSpan.FromSeconds(2);

    // Cells that may be misread as another piece of the same colour without the game being abandoned.
    private const int TypeTolerance = 3;

    private readonly List<LegalMove> _moves = [];
    private string? _seen;                  // picture the current position was read from, in screen order
    private Mismatch _known;                // what the recogniser is known to misread, e.g. after a manual correction
    private bool _orientationForced;

    public string StartFen { get; private set; } = Rules.StartFen;
    public IReadOnlyList<LegalMove> Moves => _moves;
    public IReadOnlyDictionary<string, string> Headers { get; private set; } = new Dictionary<string, string>();
    /// <summary>Number of moves played to reach the current position.</summary>
    public int Ply { get; private set; }
    public bool WhiteAtBottom { get; set; } = true;
    public string Fen => FenAt(Ply);
    public bool WhiteToMove => Fen.Split(' ')[1] == "w";
    /// <summary>True while the current position is the one displayed on the followed board.</summary>
    public bool MatchesScreen { get; private set; }
    /// <summary>What the recogniser sees, right way up; useful as a starting point for a manual correction.</summary>
    public string? SeenCells => _seen is null ? null : Upright(_seen, WhiteAtBottom);
    public LegalMove? LastMove => Ply == 0 ? null : _moves[Ply - 1];

    public GameStatus Status
    {
        get
        {
            var status = Rules.Status(Fen);
            if (status is not (GameStatus.Ongoing or GameStatus.Check)) return status;
            static string Key(string fen) => string.Join(' ', fen.Split(' ').Take(4));
            return Enumerable.Range(0, Ply + 1).Count(i => Key(FenAt(i)) == Key(Fen)) >= 3 ? GameStatus.Repetition : status;
        }
    }

    /// <summary>UCI command that also gives the engine the moves already played, so it can see repetitions.</summary>
    public string UciPosition => $"position fen {StartFen}" + (Ply == 0 ? "" : " moves " + string.Join(' ', _moves.Take(Ply).Select(m => m.Uci)));

    /// <summary>Replaces the game. When a board is on screen, what it shows from now on is taken to be this position (manual correction).</summary>
    public FenError Load(string fen)
    {
        var error = Rules.TryNormalize(fen, out var clean);
        if (error != FenError.None) return error;
        Restart(clean, []);
        _known = _seen is null ? default : Compare(Cells.FromFen(clean), Upright(_seen, WhiteAtBottom));
        MatchesScreen = _seen is not null;
        return FenError.None;
    }

    public FenError SetTurn(bool white)
    {
        var fields = Fen.Split(' ');
        return white == WhiteToMove ? FenError.None : Load($"{fields[0]} {(white ? 'w' : 'b')} {fields[2]} - {fields[4]} {fields[5]}");
    }

    /// <summary>Turns the board around. On a board being followed, the picture is read again from the other side.</summary>
    public Observation Flip()
    {
        WhiteAtBottom = !WhiteAtBottom;
        if (_seen is null) return Observation.Unchanged;
        _orientationForced = true;
        return StartFrom(new BoardReading(_seen, WhiteAtBottom, []));
    }

    public bool LoadPgn(string pgn)
    {
        if (Rules.ReadPgn(pgn) is not var (start, moves, headers)) return false;
        Restart(start, moves);
        Headers = headers;
        return true;
    }

    public bool GoTo(int ply)
    {
        if (ply < 0 || ply > _moves.Count || ply == Ply) return false;
        Ply = ply;
        return true;
    }

    /// <summary>Plays a legal move from the current position; later moves are dropped unless it is the one already recorded.</summary>
    public bool Play(string uci)
    {
        if (Ply < _moves.Count && _moves[Ply].Uci == uci) return GoTo(Ply + 1);
        var move = Rules.LegalMoves(Fen).FirstOrDefault(m => m.Uci == uci);
        if (move is null) return false;
        Append([move]);
        return true;
    }

    public string ToPgn()
    {
        var pgn = new StringBuilder();
        foreach (var (name, value) in Headers) pgn.Append($"[{name} \"{value}\"]\n");
        if (StartFen != Rules.StartFen && !Headers.ContainsKey("FEN")) pgn.Append($"[SetUp \"1\"]\n[FEN \"{StartFen}\"]\n");
        var fields = StartFen.Split(' ');
        var (number, white) = (int.Parse(fields[5]), fields[1] == "w");
        if (pgn.Length > 0) pgn.Append('\n');
        for (var i = 0; i < _moves.Count; i++, white = !white)
        {
            if (white) pgn.Append($"{number}. ");
            else if (i == 0) pgn.Append($"{number}... ");
            pgn.Append(_moves[i].San).Append(' ');
            if (!white) number++;
        }
        return pgn.Append(Headers.GetValueOrDefault("Result") ?? "*").ToString();
    }

    /// <summary>Stops following the screen; the next picture will be read from scratch.</summary>
    public void ForgetScreen()
    {
        _seen = null;
        _known = default;
        MatchesScreen = false;
        _orientationForced = false;
    }

    /// <param name="stableFor">How long the same picture has been seen.</param>
    public Observation Observe(BoardReading reading, TimeSpan stableFor)
    {
        if (_orientationForced) reading = reading with { WhiteAtBottom = WhiteAtBottom };
        if (reading.Cells == _seen && (reading.WhiteAtBottom ?? WhiteAtBottom) == WhiteAtBottom)
            return MatchesScreen ? Observation.Unchanged : Observation.Invalid;

        var first = !MatchesScreen;
        var best = (Gap: new Mismatch(int.MaxValue, 0), Apply: (Action?)null, Result: Observation.Unchanged);
        foreach (var white in new[] { WhiteAtBottom, !WhiteAtBottom })
        {
            if (reading.WhiteAtBottom is { } known && known != white) continue;
            var seen = Upright(reading.Cells, white);
            foreach (var (fen, result, apply) in Explanations(seen))
            {
                var gap = Compare(Cells.FromFen(fen), seen);
                if (gap.CompareTo(best.Gap) < 0) best = (gap, () => { apply(); WhiteAtBottom = white; }, result);
                if (gap == default) break;
            }
            if (best.Gap == default) break;
        }
        if (best.Gap.Occupancy <= _known.Occupancy && best.Gap.Types <= _known.Types + (first ? 0 : TypeTolerance))
        {
            best.Apply!();
            _seen = reading.Cells;
            MatchesScreen = true;
            _known = new(best.Gap.Occupancy, Math.Min(_known.Types, best.Gap.Types));
            return best.Result;
        }

        if (!first && Compare(reading.Cells, _seen!).Occupancy <= 3 && stableFor < DragTimeout) return Observation.Pending;
        return StartFrom(reading);
    }

    // Every known position the picture could show, most likely first.
    private IEnumerable<(string Fen, Observation Result, Action Apply)> Explanations(string seen)
    {
        yield return (Fen, Observation.Unchanged, () => { });

        var current = Cells.FromFen(Fen);
        var touched = Enumerable.Range(0, 64).Where(i => Cells.Color(current[i]) != Cells.Color(seen[i])).ToHashSet();
        // Two moves change at most 8 cells (two castlings); beyond that no legal move can explain the picture.
        var moves = touched.Count <= 12 ? Rules.LegalMoves(Fen, touched).ToList() : [];
        foreach (var move in moves) yield return (move.FenAfter, Observation.Moved, () => Append([move]));

        for (var i = 1; i <= _moves.Count; i++)  // nearest positions first: stepping through a game is the usual case
        {
            foreach (var ply in new[] { Ply + i, Ply - i })
                if (ply >= 0 && ply <= _moves.Count) yield return (FenAt(ply), Observation.Navigated, () => Ply = ply);
        }
        foreach (var move in moves)
            foreach (var reply in Rules.LegalMoves(move.FenAfter, touched))
                yield return (reply.FenAfter, Observation.Moved, () => Append([move, reply]));
    }

    private Observation StartFrom(BoardReading reading)
    {
        var start = Cells.FromFen(Rules.StartFen);
        var white = reading.WhiteAtBottom ?? GuessWhiteAtBottom(reading.Cells);
        var cells = Upright(reading.Cells, white);
        // 32 pieces standing exactly on the initial squares are the initial position, whatever the artwork looks like.
        if (Compare(cells, start).Occupancy == 0) cells = start;

        var side = cells == start || MoverWasWhite(reading) == false ? "w" : MoverWasWhite(reading) == true ? "b" : white ? "w" : "b";
        var castling = Rules.PossibleCastling(cells);
        string Compose(string turn) => $"{Cells.ToPlacement(cells)} {turn} {(castling is "" ? "-" : castling)} - 0 1";
        // A side that is in check is necessarily the side to move.
        if (Rules.TryNormalize(Compose(side), out var fen) is var error && error == FenError.OpponentInCheck)
            error = Rules.TryNormalize(Compose(side == "w" ? "b" : "w"), out fen);

        WhiteAtBottom = white;
        _seen = reading.Cells;
        MatchesScreen = error == FenError.None;
        if (!MatchesScreen) return Observation.Invalid;
        Restart(fen, []);
        _known = Compare(cells, Upright(reading.Cells, white));
        return Observation.NewPosition;
    }

    // The last move is highlighted as an empty square (from) and an occupied one (to).
    private static bool? MoverWasWhite(BoardReading reading)
    {
        if (reading.Highlighted.Count != 2) return null;
        var pieces = reading.Highlighted.Select(i => reading.Cells[i]).Where(c => c != '.').ToList();
        return pieces.Count == 1 ? char.IsUpper(pieces[0]) : null;
    }

    private static bool GuessWhiteAtBottom(string cells)
    {
        // Kings and pawns stay on their own side the longest.
        double Row(Func<char, bool> match) => Enumerable.Range(0, 64).Where(i => match(cells[i])).Select(i => i / 8).DefaultIfEmpty(3).Average();
        return 2 * (Row(c => c == 'K') - Row(c => c == 'k')) + 3 * (Row(c => c == 'P') - Row(c => c == 'p')) >= 0;
    }

    private static string Upright(string screenCells, bool whiteAtBottom) => whiteAtBottom ? screenCells : Cells.Rotate(screenCells);

    /// <summary>Presence and colour are read far more reliably than the kind of piece, so they are compared separately.</summary>
    private readonly record struct Mismatch(int Occupancy, int Types) : IComparable<Mismatch>
    {
        public int CompareTo(Mismatch other) => (Occupancy, Types).CompareTo((other.Occupancy, other.Types));
    }

    private static Mismatch Compare(string expected, string seen)
    {
        var (occupancy, types) = (0, 0);
        for (var i = 0; i < 64; i++)
        {
            if (Cells.Color(expected[i]) != Cells.Color(seen[i])) occupancy++;
            else if (expected[i] != seen[i]) types++;
        }
        return new(occupancy, types);
    }

    private string FenAt(int ply) => ply == 0 ? StartFen : _moves[ply - 1].FenAfter;

    private void Append(IReadOnlyList<LegalMove> moves)
    {
        _moves.RemoveRange(Ply, _moves.Count - Ply);
        _moves.AddRange(moves);
        Ply = _moves.Count;
    }

    private void Restart(string fen, List<LegalMove> moves)
    {
        StartFen = fen;
        _moves.Clear();
        _moves.AddRange(moves);
        Ply = 0;
        Headers = new Dictionary<string, string>();
    }
}
