using System.Reflection;
using Stockmate.Core;

namespace Stockmate.Engine;

public enum MoveClass { Brilliant, Great, Book, Best, Excellent, Good, Forced, Inaccuracy, Mistake, Miss, Blunder }

/// <summary>What the engine says about one position of the game. Scores are from White's point of view.</summary>
/// <param name="Second">Score of the second best move; null when there is only one legal move.</param>
/// <param name="Line">Best continuation, in UCI notation.</param>
public sealed record Evaluation(Score Score, string? Best = null, Score? Second = null, IReadOnlyList<string>? Line = null);

/// <param name="Hanging">Cell of the piece this move lets the opponent win, when that is what the engine would do.</param>
/// <param name="Line">What should have been played, then its best continuation.</param>
public sealed record ReviewedMove(LegalMove Move, bool White, MoveClass Class, double Accuracy, Score Before, Score After, LegalMove? Best, IReadOnlyList<LegalMove> Line, int? Hanging);

/// <param name="Phases">Opening, middlegame, endgame; null for a phase in which the player made no move.</param>
public sealed record PlayerReport(double? Accuracy, IReadOnlyList<double?> Phases, IReadOnlyDictionary<MoveClass, int> Counts);

/// <param name="Chances">White's winning chances in percent before the first move, then after each move.</param>
public sealed record GameReport(string? Opening, IReadOnlyList<ReviewedMove> Moves, PlayerReport White, PlayerReport Black, IReadOnlyList<double> Chances)
{
    private const int LineLength = 5;
    private static readonly Lazy<Dictionary<string, string>> Openings = new(ReadOpenings);

    // ---- Winning chances and accuracy: the formulas published by Lichess (modules/analyse/src/main/AccuracyPercent.scala) --------

    /// <summary>White's winning chances, 0 to 100, for an average player. Chess.com also takes the players' ratings into account.</summary>
    public static double Chance(Score score) => 100 / (1 + Math.Exp(-0.00368208 * Math.Clamp(score.Comparable, -1000, 1000)));

    /// <param name="lost">Winning chances given away, in points out of 100.</param>
    internal static double MoveAccuracy(double lost) =>
        lost <= 0 ? 100 : Math.Clamp(103.1668100711649 * Math.Exp(-0.04354415386753951 * lost) - 3.166924740191411 + 1, 0, 100);

    /// <summary>Accuracy of one side: moves count more when the game is swinging, and bad moves weigh heavily (harmonic mean).</summary>
    /// <param name="moves">Accuracy of each move; one less than <paramref name="chances"/>.</param>
    internal static double? Accuracy(IReadOnlyList<double> chances, IReadOnlyList<double> moves, bool whiteStarts, bool white)
    {
        var size = Math.Clamp((chances.Count - 1) / 10, 2, 8);
        var (sum, weights, inverse, count) = (0.0, 0.0, 0.0, 0);
        for (var i = whiteStarts == white ? 0 : 1; i < moves.Count; i += 2)
        {
            var window = chances.Skip(Math.Max(0, i - (size - 2))).Take(size).ToList();
            var mean = window.Average();
            var weight = Math.Clamp(Math.Sqrt(window.Average(c => (c - mean) * (c - mean))), .5, 12);
            (sum, weights, inverse, count) = (sum + weight * moves[i], weights + weight, inverse + 1 / Math.Max(1, moves[i]), count + 1);
        }
        return count == 0 ? null : (sum / weights + count / inverse) / 2;
    }

    // ---- Report --------------------------------------------------------------------------------------------------------------

    /// <param name="evaluations">One per position: before the first move, then after each move.</param>
    public static GameReport Build(string startFen, IReadOnlyList<LegalMove> moves, IReadOnlyList<Evaluation> evaluations)
    {
        string FenAt(int ply) => ply == 0 ? startFen : moves[ply - 1].FenAfter;
        var chances = evaluations.Select(e => Chance(e.Score)).ToList();
        var whiteStarts = startFen.Split(' ')[1] == "w";

        var (opening, inBook) = ((string?)null, true);
        var reviewed = new List<ReviewedMove>();
        for (var i = 0; i < moves.Count; i++)
        {
            var known = Openings.Value.TryGetValue(OpeningKey(moves[i].FenAfter), out var name);
            if (known) opening = name;
            inBook &= known;
            reviewed.Add(Review(FenAt(i), moves[i], i == 0 ? null : moves[i - 1], evaluations[i], evaluations[i + 1], inBook,
                i == 0 ? 0 : reviewed[^1].White ? chances[i - 1] - chances[i] : chances[i] - chances[i - 1]));
        }

        var phases = Phases([.. Enumerable.Range(0, moves.Count + 1).Select(FenAt)]);
        var accuracies = reviewed.ConvertAll(m => m.Accuracy);
        double? Between(int start, int end, bool white) =>
            Accuracy(chances.GetRange(start, end - start + 1), accuracies.GetRange(start, end - start), whiteStarts == (start % 2 == 0), white);
        PlayerReport Player(bool white) => new(Between(0, moves.Count, white), [.. phases.Select(p => Between(p.Start, p.End, white))],
            reviewed.Where(m => m.White == white).CountBy(m => m.Class).ToDictionary());
        return new(opening, reviewed, Player(true), Player(false), chances);
    }

    private static ReviewedMove Review(string fen, LegalMove move, LegalMove? previous, Evaluation before, Evaluation after, bool inBook, double givenByOpponent)
    {
        var white = fen.Split(' ')[1] == "w";
        double Mine(Score score) => white ? Chance(score) : 100 - Chance(score);
        var legal = Rules.LegalMoves(fen).ToList();
        var mates = move.San.EndsWith('#');
        var isBest = mates || move.Uci == before.Best;
        var (had, has) = (Mine(before.Score), Mine(after.Score));
        // The two searches never agree exactly: the engine's own choice cannot lose anything.
        var lost = isBest ? 0 : Math.Max(0, had - has);
        var second = before.Second is { } s ? Mine(s) : (double?)null;

        var kind = lost switch                                         // Chess.com's published limits, in points out of 100
        {
            _ when legal.Count == 1 => MoveClass.Forced,
            _ when inBook && lost < 10 => MoveClass.Book,
            _ when lost <= 2 && has >= 50 && second < 90 && IsSacrifice(fen, move) => MoveClass.Brilliant,
            // The only move that keeps the game: any other one drops out of a win or of equality. A mere recapture does not count.
            _ when isBest && !mates && had - second >= 10 && second < 75 && has >= 40 && previous?.To != move.To => MoveClass.Great,
            _ when isBest => MoveClass.Best,
            <= 2 => MoveClass.Excellent,
            <= 5 => MoveClass.Good,
            <= 10 => MoveClass.Inaccuracy,
            _ when givenByOpponent >= 10 && had >= 70 && has is >= 35 and < 70 => MoveClass.Miss,
            <= 20 => MoveClass.Mistake,
            _ => MoveClass.Blunder,
        };

        int? hanging = lost > 5 && after.Best is { } reply && Cells.Index(reply.AsSpan(2)) is var target
            && Gain(move.FenAfter, target) - (target == move.To ? Value(Cells.FromFen(fen)[target]) : 0) >= 2 ? target : null;
        var line = isBest ? [] : Play(fen, before.Line ?? []);
        return new(move, white, kind, MoveAccuracy(lost), before.Score, after.Score, isBest ? null : line.FirstOrDefault(), line, hanging);
    }

    private static List<LegalMove> Play(string fen, IReadOnlyList<string> line)
    {
        var played = new List<LegalMove>();
        foreach (var uci in line.Take(LineLength))
        {
            if (Rules.LegalMoves(fen, new HashSet<int> { Cells.Index(uci) }).FirstOrDefault(m => m.Uci == uci) is not { } move) break;
            played.Add(move);
            fen = move.FenAfter;
        }
        return played;
    }

    // ---- Material ------------------------------------------------------------------------------------------------------------

    private static int Value(char piece) => char.ToLowerInvariant(piece) switch { 'p' => 1, 'n' or 'b' => 3, 'r' => 5, 'q' => 9, 'k' => 100, _ => 0 };

    // Gives up at least two pawns' worth of a piece, counting what the move itself took.
    // shortcut: only looks at exchanges on one square, extend it if real sacrifices deeper in a combination must be recognised
    private static bool IsSacrifice(string fen, LegalMove move)
    {
        if (move.San.EndsWith('#')) return false;
        var taken = Value(Cells.FromFen(fen)[move.To]);
        var cells = Cells.FromFen(move.FenAfter);
        var mine = fen.Split(' ')[1] == "w" ? 1 : -1;
        return Enumerable.Range(0, 64).Any(cell => Cells.Color(cells[cell]) == mine && Value(cells[cell]) is >= 3 and < 100 && Gain(move.FenAfter, cell) - taken >= 2);
    }

    /// <summary>Material the side to move wins by starting an exchange on a square; 0 when it had better not.</summary>
    internal static int Gain(string fen, int square)
    {
        var cells = Cells.FromFen(fen);
        if (cells[square] == '.') return 0;
        var capture = Rules.LegalMoves(fen).Where(m => m.To == square).MinBy(m => Value(cells[m.From]));
        return capture is null ? 0 : Math.Max(0, Value(cells[square]) - Gain(capture.FenAfter, square));
    }

    // ---- Opening and phases --------------------------------------------------------------------------------------------------

    // Middlegame: ten pieces left or fewer besides kings and pawns, or a first rank that has been cleared. Endgame: six or fewer.
    private static List<(int Start, int End)> Phases(IReadOnlyList<string> fens)
    {
        static int Pieces(string cells) => cells.Count(c => "nbrqNBRQ".Contains(c));
        var last = fens.Count - 1;
        int First(int from, Func<string, bool> reached) => Enumerable.Range(from, last - from + 1).FirstOrDefault(i => reached(Cells.FromFen(fens[i])), last);
        var middle = First(0, c => Pieces(c) <= 10 || c[56..].Count(char.IsUpper) < 4 || c[..8].Count(char.IsLower) < 4);
        var end = First(middle, c => Pieces(c) <= 6);
        return [(0, middle), (middle, end), (end, last)];
    }

    private static string OpeningKey(string fen) => string.Join(' ', fen.Split(' ').Take(2));

    private static Dictionary<string, string> ReadOpenings()
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("openings.tsv")!);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('\t')).ToDictionary(f => f[0], f => $"{f[2]} ({f[1]})");
    }
}
