using System.IO;
using System.Numerics;
using System.Text.Json;
using Stockmate.Core;

namespace Stockmate.BoardDetection;

/// <summary>
/// Remembers what the pieces of the boards already seen look like. In the starting position every piece is known from its place:
/// seeing it once is enough to recognise an unusual piece set later on, in the middle of a game. Keeps numbers, never pictures.
/// </summary>
public sealed class PieceMemory
{
    // Measured on 52 piece sets kept out of the training: below this, a set may be mistaken for another one.
    private const float SameSet = .92f;
    private const float SameBoard = .985f;            // close enough to replace what was known instead of adding to it
    private const int MostSets = 12, MostMistakes = 4, MostWrongColours = 12;

    /// <param name="Pieces">Kind of each example.</param>
    /// <param name="Traits">Its description by the network, of length one.</param>
    private sealed record Look(string Pieces, float[][] Traits);

    private readonly string? _path;
    private readonly Lock _lock = new();
    private readonly List<Look> _looks = [];          // most recent last

    /// <param name="path">File that keeps the memory; null to forget everything at the end. A damaged file is ignored.</param>
    public PieceMemory(string? path = null)
    {
        _path = path;
        if (path is null) return;
        try
        {
            var saved = JsonSerializer.Deserialize<List<Look>>(File.ReadAllText(path)) ?? [];
            _looks.AddRange(saved.Where(l => l is { Pieces.Length: 32, Traits.Length: 32 } && l.Traits.All(t => t?.Length == SquareClassifier.Traits)
                && l.Pieces.All(c => SquareClassifier.Classes.IndexOf(c) > 0)));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { /* start afresh */ }
    }

    public int Count { get { lock (_lock) return _looks.Count; } }

    /// <summary>Learns from a board on which the 32 pieces stand on their initial squares.</summary>
    /// <param name="cells">What the board shows, in screen order; only the occupied squares and most colours have to be right.</param>
    internal bool Learn(string cells, float[][] traits)
    {
        var start = Cells.FromFen(Rules.StartFen);
        if (cells[48..].Count(char.IsUpper) < 8) start = Cells.Rotate(start);
        if (Enumerable.Range(0, 64).Any(i => (cells[i] == '.') != (start[i] == '.'))) return false;
        if (Enumerable.Range(0, 64).Count(i => Cells.Color(cells[i]) != Cells.Color(start[i])) > MostWrongColours) return false;
        // Chess960 shuffles both sides alike, with the right number of every piece; the mistakes of the network do not.
        var (far, near) = (cells[..8].ToLowerInvariant(), cells[56..].ToLowerInvariant());
        if (far == near && far != start[..8].ToLowerInvariant() && far.Order().SequenceEqual("bbknnqrr")) return false;
        var occupied = Enumerable.Range(0, 64).Where(i => start[i] != '.').ToList();
        var look = new Look(string.Concat(occupied.Select(i => start[i])), [.. occupied.Select(i => traits[i])]);

        // The two rooks must look alike, and so on; otherwise something is moving.
        var mistakes = Enumerable.Range(0, 32).Count(i => look.Pieces.Count(c => c == look.Pieces[i]) > 1
            && look.Pieces[Enumerable.Range(0, 32).Where(j => j != i).MaxBy(j => Dot(look.Traits[i], look.Traits[j]))] != look.Pieces[i]);
        if (mistakes > MostMistakes) return false;

        lock (_lock)
        {
            _looks.RemoveAll(known => Likeness(known, look.Traits) >= SameBoard);
            _looks.Add(look);
            if (_looks.Count > MostSets) _looks.RemoveAt(0);
            if (_path is null) return true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(_path + ".new", JsonSerializer.Serialize(_looks));
                File.Move(_path + ".new", _path, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* known until the application closes */ }
        }
        return true;
    }

    /// <summary>Scores of the pieces of a board according to the set they belong to; null when that set has not been learnt.</summary>
    internal float[][]? Recognise(IReadOnlyList<float[]> traits)
    {
        if (traits.Count == 0) return null;
        lock (_lock)
        {
            var best = _looks.Select(look => (Look: look, Likeness: Likeness(look, traits))).DefaultIfEmpty().MaxBy(l => l.Likeness);
            if (best.Look is null || best.Likeness < SameSet) return null;
            return [.. traits.Select(t =>
            {
                var scores = Enumerable.Repeat(-1f, SquareClassifier.Classes.Length).ToArray();
                for (var i = 0; i < 32; i++)
                {
                    var kind = SquareClassifier.Classes.IndexOf(best.Look.Pieces[i]);
                    scores[kind] = Math.Max(scores[kind], Dot(t, best.Look.Traits[i]));
                }
                return scores;
            })];
        }
    }

    // How well every piece finds its equal in the set, on average.
    private static float Likeness(Look look, IReadOnlyList<float[]> traits) => traits.Average(t => look.Traits.Max(known => Dot(t, known)));

    private static float Dot(float[] a, float[] b)
    {
        var sum = 0f;
        for (var i = 0; i < a.Length; i += Vector<float>.Count) sum += Vector.Dot(new Vector<float>(a, i), new Vector<float>(b, i));      // 64 values: always whole vectors
        return sum;
    }
}
