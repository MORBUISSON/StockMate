namespace Stockmate.Core;

/// <param name="Centipawns">Score for the side to move; mates are mapped far outside the normal range.</param>
public readonly record struct Iteration(int Depth, string BestMove, int Centipawns, TimeSpan Elapsed);

/// <summary>
/// Heuristic trust in the engine's current choice, from how the search behaved. It is NOT a probability of winning, and not a
/// probability that the move is best: Stockfish provides neither.
/// </summary>
public static class Confidence
{
    private const int Window = 8;

    /// <returns>0 to 99.</returns>
    public static int Estimate(IReadOnlyList<Iteration> iterations)
    {
        if (iterations.Count == 0) return 0;
        var last = iterations[^1];
        var recent = iterations.Skip(iterations.Count - Window).ToList();

        // Same move across the latest depths; a search that has only just started has not proved anything yet.
        var stability = recent.Count(i => i.BestMove == last.BestMove) / (double)Window;

        // Swings matter near equality, not between +9 and +11, hence the logistic scale.
        static double Expected(int cp) => 1 / (1 + Math.Exp(-cp / 250.0));
        var scores = recent.TakeLast(5).Select(i => Expected(i.Centipawns)).ToList();
        var convergence = 1 - Math.Min(1, (scores.Max() - scores.Min()) / .15);

        var depth = 1 - Math.Exp(-last.Depth / 9.0);

        // Share of the analysis time during which the current choice has been standing.
        var changed = iterations.ToList().FindLastIndex(i => i.BestMove != last.BestMove);
        var since = changed < 0 ? TimeSpan.Zero : iterations[changed + 1].Elapsed;
        var duration = last.Elapsed <= TimeSpan.Zero ? 0 : 1 - since / last.Elapsed;

        return Math.Clamp((int)Math.Round(100 * (.35 * stability + .20 * convergence + .30 * depth + .15 * duration)), 0, 99);
    }
}
