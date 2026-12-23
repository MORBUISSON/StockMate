using System.Text.RegularExpressions;
using Chess;

namespace Stockmate.Core;

public enum FenError { None, Format, WhiteKing, BlackKing, PawnRank, TooManyPieces, OpponentInCheck }

public enum GameStatus { Ongoing, Check, Checkmate, Stalemate, FiftyMoves, Repetition, InsufficientMaterial }

/// <param name="Uci">Coordinates as the engine writes them, e.g. g1f3 or e7e8q.</param>
public sealed record LegalMove(string Uci, string San, string FenAfter)
{
    public int From => Cells.Index(Uci);
    public int To => Cells.Index(Uci.AsSpan(2));
}

/// <summary>Chess rules, on top of Gera.Chess (checked against reference perft counts in the tests).</summary>
public static partial class Rules
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    /// <summary>Completes a partial FEN, drops impossible castling rights and checks that the position can be analysed.</summary>
    public static FenError TryNormalize(string input, out string fen)
    {
        fen = "";
        var fields = input.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length is 0 or > 6 || !RanksAreComplete(fields[0])) return FenError.Format;
        string Field(int i, string fallback) => i < fields.Length ? fields[i] : fallback;

        var cells = Cells.FromFen(fields[0]);
        if (cells.Count(c => c == 'K') != 1) return FenError.WhiteKing;
        if (cells.Count(c => c == 'k') != 1) return FenError.BlackKing;
        if (cells[..8].Concat(cells[56..]).Any(c => c is 'P' or 'p')) return FenError.PawnRank;
        if (cells.Count(char.IsUpper) > 16 || cells.Count(char.IsLower) > 16
            || cells.Count(c => c == 'P') > 8 || cells.Count(c => c == 'p') > 8) return FenError.TooManyPieces;

        var castling = Field(2, "-");
        if (castling != "-" && castling.Any(c => !"KQkq".Contains(c))) return FenError.Format;
        castling = string.Concat(PossibleCastling(cells).Where(castling.Contains));
        var candidate = string.Join(' ', fields[0], Field(1, "w"), castling is "" ? "-" : castling, Field(3, "-"), Field(4, "0"), Field(5, "1"));

        if (!ChessBoard.TryLoadFromFen(candidate, out var board)) return FenError.Format;
        if (board.Turn == PieceColor.White ? board.BlackKingChecked : board.WhiteKingChecked) return FenError.OpponentInCheck;
        fen = candidate;
        return FenError.None;
    }

    /// <summary>Castling rights that the piece placement still allows (kings and rooks on their home squares).</summary>
    public static string PossibleCastling(string cells)
    {
        var white = cells[60] == 'K';
        var black = cells[4] == 'k';
        return (white && cells[63] == 'R' ? "K" : "") + (white && cells[56] == 'R' ? "Q" : "")
             + (black && cells[7] == 'r' ? "k" : "") + (black && cells[0] == 'r' ? "q" : "");
    }

    /// <param name="fromCells">When given, only moves leaving one of these cells are generated.</param>
    public static IEnumerable<LegalMove> LegalMoves(string fen, IReadOnlySet<int>? fromCells = null)
    {
        foreach (var move in ChessBoard.LoadFromFen(fen).Moves(allowAmbiguousCastle: false, generateSan: true))
        {
            if (fromCells is not null && !fromCells.Contains(Cells.Index(move.OriginalPosition.ToString()))) continue;
            var after = ChessBoard.LoadFromFen(fen);
            after.Move(move);
            // The library writes a stalemate Kf3$ and misses the check that an en passant capture discovers.
            var sign = after.EndGame?.EndgameType == EndgameType.Checkmate ? "#" : after.WhiteKingChecked || after.BlackKingChecked ? "+" : "";
            yield return new LegalMove(Uci(move), move.San!.TrimEnd('+', '#', '$') + sign, after.ToFen());
        }
    }

    private static string Uci(Move move) => $"{move.OriginalPosition}{move.NewPosition}" + (move.IsPromotion ? char.ToLowerInvariant(move.Promotion!.Type.AsChar).ToString() : "");

    /// <summary>State of a position on its own; repetition needs the game history, see <see cref="GameTracker.Status"/>.</summary>
    public static GameStatus Status(string fen)
    {
        var board = ChessBoard.LoadFromFen(fen, AutoEndgameRules.InsufficientMaterial | AutoEndgameRules.FiftyMoveRule);
        return board.EndGame?.EndgameType switch
        {
            EndgameType.Checkmate => GameStatus.Checkmate,
            EndgameType.Stalemate => GameStatus.Stalemate,
            EndgameType.InsufficientMaterial => GameStatus.InsufficientMaterial,
            EndgameType.FiftyMoveRule => GameStatus.FiftyMoves,
            _ => board.WhiteKingChecked || board.BlackKingChecked ? GameStatus.Check : GameStatus.Ongoing,
        };
    }

    /// <summary>Main line of a PGN: its starting position and its moves. Null when it cannot be read or holds an illegal move.</summary>
    public static (string StartFen, List<LegalMove> Moves, IReadOnlyDictionary<string, string> Headers)? ReadPgn(string pgn)
    {
        try
        {
            var board = ChessBoard.LoadFromPgn(MainLine(pgn));
            var start = board.Headers.GetValueOrDefault("FEN") ?? StartFen;
            if (TryNormalize(start, out start) != FenError.None) return null;
            var moves = new List<LegalMove>();
            var fen = start;
            foreach (var move in board.ExecutedMoves)
            {
                var from = new HashSet<int> { Cells.Index(move.OriginalPosition.ToString()) };
                var played = LegalMoves(fen, from).First(m => m.Uci == Uci(move));      // not by name: many files leave out + and #
                moves.Add(played);
                fen = played.FenAfter;
            }
            return moves.Count == 0 && board.Headers.Count == 0 ? null : (start, moves, board.Headers);
        }
        catch (Exception e) when (e is ChessException or ArgumentException or InvalidOperationException or RegexMatchTimeoutException)
        {
            return null;
        }
    }

    // Gera.Chess only removes one level of parentheses, so comments, NAGs and nested variations are dropped here.
    private static string MainLine(string pgn)
    {
        var headers = string.Join('\n', HeaderLine().Matches(pgn).Select(m => m.Value).DistinctBy(line => line.Split(' ')[0]));
        var body = Noise().Replace(HeaderLine().Replace(pgn, ""), " ");
        var depth = 0;
        return headers + "\n\n" + string.Concat(body.Where(c => c switch
        {
            '(' => depth++ < 0,
            ')' => depth-- < 0,
            _ => depth == 0,
        }));
    }

    private static bool RanksAreComplete(string placement)
    {
        var ranks = placement.Split('/');
        return ranks.Length == 8 && ranks.All(rank => Rank().IsMatch(rank) && rank.Sum(c => char.IsDigit(c) ? c - '0' : 1) == 8);
    }

    [GeneratedRegex("^[pnbrqkPNBRQK1-8]+$")] private static partial Regex Rank();
    [GeneratedRegex("""^\s*\[\w+ "[^"]*"\]""", RegexOptions.Multiline)] private static partial Regex HeaderLine();
    [GeneratedRegex(@"\{[^}]*\}|;[^\r\n]*|\$\d+")] private static partial Regex Noise();
}
