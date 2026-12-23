using Stockmate.Core;

namespace Stockmate.BoardDetection;

/// <summary>
/// Reads the orientation from the rank digits printed in the corner of the left column (Chess.com) or of the right one
/// (Lichess). Single digits are tiny and blurred, so no digit is trusted alone: the eight ranks together must fit 8 to 1 or
/// 1 to 8 clearly better than the other way round.
/// </summary>
internal static class Coordinates
{
    private const int Columns = 5, Rows = 7;
    private static readonly double[][] Digits = [.. new[]
    {
        "..#.. .##.. ..#.. ..#.. ..#.. ..#.. ..#..", ".###. #...# ....# ...#. ..#.. .#... #####",
        ".###. #...# ....# ..##. ....# #...# .###.", "...#. ..##. .#.#. #..#. ##### ...#. ...#.",
        "##### #.... ####. ....# ....# #...# .###.", ".###. #.... #.... ####. #...# #...# .###.",
        "##### ....# ...#. ...#. ..#.. ..#.. ..#..", ".###. #...# #...# .###. #...# #...# .###.",
    }.Select(d => Normalize([.. d.Replace(" ", "").Select(c => c == '#' ? 1.0 : 0)]))];

    /// <param name="background">Background colour of each cell, in screen order.</param>
    /// <returns>True when White is at the bottom, null when there are no readable coordinates.</returns>
    public static bool? WhiteAtBottom(Frame frame, BoardRect board, (byte R, byte G, byte B)[] background)
    {
        foreach (var column in new[] { 0, 7 })
        {
            var (found, whiteBottom, blackBottom) = (0, 0.0, 0.0);
            for (var row = 0; row < 8; row++)
            {
                var cell = row * 8 + column;
                if (Glyph(frame, board, row, column, background[cell], background[column == 0 ? cell + 1 : cell - 1]) is not { } glyph) continue;
                found++;
                whiteBottom += Similarity(glyph, Digits[7 - row]);
                blackBottom += Similarity(glyph, Digits[row]);
            }
            if (found >= 4 && Math.Max(whiteBottom, blackBottom) > .45 * found && Math.Abs(whiteBottom - blackBottom) > .12 * found) return whiteBottom > blackBottom;
        }
        return null;
    }

    private static double Similarity(double[] a, double[] b) => a.Zip(b, (x, y) => x * y).Sum();

    private static double[] Normalize(double[] values)
    {
        var mean = values.Average();
        var length = Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)));
        return length < 1e-6 ? new double[values.Length] : [.. values.Select(v => (v - mean) / length)];
    }

    // The digit found in the corner, scaled to a 5 x 7 grid. It has the colour of the neighbouring squares, unlike the pieces.
    private static double[]? Glyph(Frame frame, BoardRect board, int row, int column, (byte R, byte G, byte B) paper, (byte R, byte G, byte B) ink)
    {
        var (width, height) = ((int)(board.Cell * .27), (int)(board.Cell * .34));
        var left = (int)Math.Round(board.X + column * board.Cell + (column == 0 ? 1 : board.Cell - width - 1));
        var top = (int)Math.Round(board.Y + row * board.Cell + 1);
        if (left < 0 || top < 0 || left + width > frame.Width || top + height > frame.Height) return null;

        var (dr, dg, db) = (ink.R - paper.R, ink.G - paper.G, ink.B - paper.B);
        double contrast = dr * dr + dg * dg + db * db;
        if (contrast < 400) return null;
        var mask = new double[width * height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var i = ((top + y) * frame.Width + left + x) * 4;
                var (b, g, r) = (frame.Pixels[i] - paper.B, frame.Pixels[i + 1] - paper.G, frame.Pixels[i + 2] - paper.R);
                var along = (r * dr + g * dg + b * db) / contrast;
                var aside = r * r + g * g + b * b - along * along * contrast;
                mask[y * width + x] = aside > .12 * contrast ? 0 : Math.Clamp(along, 0, 1);
            }
        if (Digit(mask, width, height, column == 0) is not var (x0, y0, x1, y1)) return null;

        // Same scale on both axes, centred, so that a narrow '1' stays narrow.
        var scale = (y1 - y0) / (double)Rows;
        var start = (x0 + x1 - Columns * scale) / 2;
        var glyph = new double[Columns * Rows];
        for (var v = 0; v < Rows; v++)
            for (var u = 0; u < Columns; u++)
            {
                const int samples = 4;
                for (var k = 0; k < samples * samples; k++)
                {
                    var x = (int)Math.Floor(start + (u + (k % samples + .5) / samples) * scale);
                    var y = (int)(y0 + (v + (k / samples + .5) / samples) * scale);
                    if (x >= x0 && x < x1 && y < y1) glyph[v * Columns + u] += mask[y * width + x];
                }
            }
        return Normalize(glyph);
    }

    // Largest blob that stays inside the corner; one that leaves it belongs to a piece.
    private static (int, int, int, int)? Digit(double[] mask, int width, int height, bool leftColumn)
    {
        var seen = mask.Select(m => m < .4).ToArray();
        var (best, size) = (((int, int, int, int)?)null, 5);
        var stack = new Stack<int>();
        for (var first = 0; first < mask.Length; first++)
        {
            if (seen[first]) continue;
            var (count, x0, y0, x1, y1) = (0, width, height, 0, 0);
            seen[first] = true;
            stack.Push(first);
            while (stack.TryPop(out var i))
            {
                var (x, y) = (i % width, i / width);
                count++;
                (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x + 1), Math.Max(y1, y + 1));
                for (var ny = Math.Max(0, y - 1); ny <= Math.Min(height - 1, y + 1); ny++)
                    for (var nx = Math.Max(0, x - 1); nx <= Math.Min(width - 1, x + 1); nx++)
                    {
                        if (seen[ny * width + nx]) continue;
                        seen[ny * width + nx] = true;
                        stack.Push(ny * width + nx);
                    }
            }
            if (count <= size || y1 == height || (leftColumn ? x1 == width : x0 == 0) || y1 - y0 < 5 || x1 - x0 > y1 - y0) continue;
            (best, size) = ((x0, y0, x1, y1), count);
        }
        return best;
    }
}
