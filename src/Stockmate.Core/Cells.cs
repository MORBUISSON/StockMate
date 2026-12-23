namespace Stockmate.Core;

/// <summary>Board cells in FEN reading order: 0 = a8, 63 = h1, '.' = empty. A board seen from Black's side is the same array reversed.</summary>
public static class Cells
{
    public static string Name(int cell) => $"{(char)('a' + cell % 8)}{8 - cell / 8}";

    public static int Index(ReadOnlySpan<char> square) => ('8' - square[1]) * 8 + square[0] - 'a';

    /// <summary>1 = white piece, -1 = black piece, 0 = empty.</summary>
    public static int Color(char piece) => piece == '.' ? 0 : char.IsUpper(piece) ? 1 : -1;

    public static string Rotate(string cells) => string.Create(64, cells, (span, source) =>
    {
        for (var i = 0; i < 64; i++) span[i] = source[63 - i];
    });

    /// <summary>Expands a FEN (or its placement field). The input must already be valid.</summary>
    public static string FromFen(string fen) => string.Concat(fen.Split(' ')[0].Replace("/", "")
        .Select(c => char.IsDigit(c) ? new string('.', c - '0') : c.ToString()));

    public static string ToPlacement(string cells) => string.Join('/', Enumerable.Range(0, 8).Select(rank =>
    {
        var row = cells.Substring(rank * 8, 8);
        for (var run = 8; run > 0; run--) row = row.Replace(new string('.', run), run.ToString());
        return row;
    }));
}
