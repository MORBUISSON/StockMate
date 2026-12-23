using Stockmate.Core;

namespace Stockmate.Engine;

/// <summary>Runs the engine over a whole game to build its report. Uses its own engine, closed at the end.</summary>
public static class GameReviewer
{
    // shortcut: same effort for every game, make it a setting if long games take too long on slow computers
    public static readonly SearchLimits Effort = new(18, TimeSpan.FromMilliseconds(700));

    /// <param name="progress">Called with the number of positions done, from a background thread.</param>
    public static async Task<GameReport> RunAsync(string startFen, IReadOnlyList<LegalMove> moves, EngineOptions options, Action<int> progress,
        CancellationToken cancel, SearchLimits? effort = null)
    {
        await using var engine = await UciEngine.StartAsync(options with { Lines = 2 }, cancel);
        var evaluations = new Evaluation[moves.Count + 1];
        // Backwards: what the engine has just learnt about the next position helps it to judge this one.
        for (var ply = moves.Count; ply >= 0; ply--)
        {
            var position = $"position fen {startFen}" + (ply == 0 ? "" : " moves " + string.Join(' ', moves.Take(ply).Select(m => m.Uci)));
            evaluations[ply] = await EvaluateAsync(engine, position, ply == 0 ? startFen : moves[ply - 1].FenAfter, effort ?? Effort, cancel);
            progress(moves.Count - ply + 1);
        }
        cancel.ThrowIfCancellationRequested();
        return GameReport.Build(startFen, moves, evaluations);
    }

    private static async Task<Evaluation> EvaluateAsync(UciEngine engine, string position, string fen, SearchLimits effort, CancellationToken cancel)
    {
        var white = fen.Split(' ')[1] == "w";
        switch (Rules.Status(fen))
        {
            case GameStatus.Checkmate: return new(new Score(null, white ? -1 : 1));
            case GameStatus.Stalemate or GameStatus.InsufficientMaterial: return new(new Score(0, null));
        }
        SearchInfo? best = null, second = null;
        await foreach (var info in engine.AnalyzeAsync(position, effort, cancel))
        {
            if (info.Rank == 1) best = info;
            else second = info;
        }
        cancel.ThrowIfCancellationRequested();
        Score View(Score score) => white ? score : score.Negate();
        return best is null ? throw new EngineException("The engine gave no evaluation.")
            : new(View(best.Score), best.BestMove, second is null ? null : View(second.Score), best.Line.Split(' '));
    }
}
