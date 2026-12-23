using System.Globalization;

namespace Stockmate.Engine;

/// <summary>Engine score: either centipawns or a forced mate in a number of moves (negative when being mated).</summary>
public readonly record struct Score(int? Centipawns, int? MateIn)
{
    // A method on purpose: a property would be printed by ToString, which would never end.
    public Score Negate() => new(-Centipawns, -MateIn);

    /// <summary>Single scale where every mate is far beyond any centipawn score.</summary>
    public int Comparable => MateIn is { } mate ? (mate > 0 ? 100_000 : -100_000) - mate : Centipawns ?? 0;

    public string Format(CultureInfo culture) => MateIn is { } mate
        ? $"{(mate > 0 ? "+" : "-")}M{Math.Abs(mate)}"
        : ((Centipawns ?? 0) / 100.0).ToString("+0.0;-0.0;0.0", culture);
}

/// <param name="BestMove">First move of the principal variation, in UCI notation.</param>
/// <param name="Score">From the point of view of the side to move.</param>
/// <param name="Line">Principal variation: UCI moves separated by spaces.</param>
/// <param name="Rank">1 for the best line, 2 for the second best when the engine is asked for two.</param>
public sealed record SearchInfo(int Depth, Score Score, string BestMove, TimeSpan Elapsed, string Line, int Rank = 1);

public sealed class EngineException(string message, Exception? inner = null) : Exception(message, inner);

public static class Uci
{
    /// <summary>Reads an "info" line. Null for lines without a move, and for provisional bounds, which are not real evaluations.</summary>
    public static SearchInfo? ParseInfo(string line)
    {
        if (!line.StartsWith("info ") || line.Contains(" string ") || line.Contains("bound")) return null;
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int? Number(string key)
        {
            var i = Array.IndexOf(words, key);
            return i >= 0 && i + 1 < words.Length && int.TryParse(words[i + 1], CultureInfo.InvariantCulture, out var value) ? value : null;
        }
        var pv = Array.IndexOf(words, "pv");
        var score = new Score(Number("cp"), Number("mate"));
        if (Number("depth") is not { } depth || pv < 0 || pv + 1 >= words.Length || score == default) return null;
        return new SearchInfo(depth, score, words[pv + 1], TimeSpan.FromMilliseconds(Number("time") ?? 0),
            string.Join(' ', words.Skip(pv + 1)), Number("multipv") ?? 1);
    }

    /// <summary>Move of a "bestmove" line; null when the engine has none (checkmate or stalemate).</summary>
    public static string? ParseBestMove(string line) => line.Split(' ') is [_, var move, ..] && move is not "(none)" and not "0000" ? move : null;
}
