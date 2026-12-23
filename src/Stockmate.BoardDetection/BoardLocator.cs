using Stockmate.Core;

namespace Stockmate.BoardDetection;

/// <summary>
/// Finds a chessboard from its geometry. Every inner corner of a board is a point where two identical cells face each other
/// diagonally and the two other cells look different. Forty-nine such points on a regular 7 x 7 grid can only be a board,
/// whatever its colours, texture, size or the pieces standing on it.
/// </summary>
public static class BoardLocator
{
    private const int Reach = 3;                 // distance from a corner at which the four cells are sampled, in half-size pixels
    private const int MinContrast = 22;          // sum over the three channels
    private const double MinCell = 14;           // smallest usable cell, in screen pixels
    private const int MinCorners = 30;           // out of 49: a few may be hidden by a piece, an arrow or a badge

    /// <param name="near">Where the board was last seen: looked at first, which is much faster than searching the whole picture.</param>
    public static BoardRect? Locate(Frame frame, BoardRect? near = null)
    {
        if (near is { } last)
        {
            var margin = last.Cell * .75;
            var around = Search(frame, (int)(last.X - margin), (int)(last.Y - margin), (int)(last.X + last.Size + margin), (int)(last.Y + last.Size + margin));
            if (around is not null) return around;
        }
        return Search(frame, 0, 0, frame.Width, frame.Height);
    }

    private static BoardRect? Search(Frame frame, int left, int top, int right, int bottom)
    {
        (left, top) = (Math.Max(0, left), Math.Max(0, top));
        var (width, height) = ((Math.Min(frame.Width, right) - left) / 2, (Math.Min(frame.Height, bottom) - top) / 2);
        if (width < 8 * Reach || height < 8 * Reach) return null;

        var corners = FindCorners(Halve(frame, left, top, width, height), width, height);
        if (corners.Count < MinCorners) return null;
        // An edge lies half a pixel after the centre of its response; then back to full-size coordinates.
        var points = corners.Select(c => (X: left + 2 * (c.X + .5), Y: top + 2 * (c.Y + .5))).ToArray();
        return BestGrid(points);
    }

    private static byte[] Halve(Frame frame, int left, int top, int width, int height)
    {
        var (source, stride) = (frame.Pixels, frame.Width * 4);
        var half = new byte[width * height * 3];
        Parallel.For(0, height, y =>
        {
            var from = (top + 2 * y) * stride + left * 4;
            var to = y * width * 3;
            for (var x = 0; x < width; x++, from += 8)
                for (var c = 0; c < 3; c++)
                    half[to++] = (byte)((source[from + c] + source[from + 4 + c] + source[from + stride + c] + source[from + stride + 4 + c] + 2) >> 2);
        });
        return half;
    }

    private static List<(double X, double Y)> FindCorners(byte[] pixels, int width, int height)
    {
        var response = new bool[width * height];
        Parallel.For(Reach, height - Reach, y =>
        {
            for (var x = Reach; x < width - Reach; x++)
            {
                var up = ((y - Reach) * width + x) * 3;
                var down = ((y + Reach) * width + x) * 3;
                const int side = Reach * 3;
                var across = Distance(pixels, up - side, up + side);
                if (across < MinContrast) continue;
                var contrast = Math.Min(Math.Min(across, Distance(pixels, down - side, down + side)),
                    Math.Min(Distance(pixels, up - side, down - side), Distance(pixels, up + side, down + side)));
                if (contrast < MinContrast) continue;
                var diagonal = Math.Max(Distance(pixels, up - side, down + side), Distance(pixels, up + side, down - side));
                response[y * width + x] = diagonal * 2 < contrast;
            }
        });

        // Around a true corner the test holds on a square of 2 x Reach pixels: group the hits and keep groups of that size.
        var corners = new List<(double, double)>();
        var stack = new Stack<int>();
        for (var start = 0; start < response.Length; start++)
        {
            if (!response[start]) continue;
            var (count, sumX, sumY) = (0, 0L, 0L);
            response[start] = false;
            stack.Push(start);
            while (stack.TryPop(out var i))
            {
                count++;
                sumX += i % width;
                sumY += i / width;
                foreach (var n in (ReadOnlySpan<int>)[i - 1, i + 1, i - width, i + width])
                {
                    if (!response[n]) continue;
                    response[n] = false;
                    stack.Push(n);
                }
            }
            const int expected = 4 * Reach * Reach;
            if (count is > expected / 4 and < expected * 3) corners.Add(((double)sumX / count, (double)sumY / count));
        }
        return corners;
    }

    private static int Distance(byte[] p, int a, int b) => Math.Abs(p[a] - p[b]) + Math.Abs(p[a + 1] - p[b + 1]) + Math.Abs(p[a + 2] - p[b + 2]);

    private static BoardRect? BestGrid((double X, double Y)[] points)
    {
        (BoardRect Board, int Corners)? best = null;
        var tried = new HashSet<(int, int, int)>();
        foreach (var origin in points)
        {
            // The nearest corner on the same row gives the size of a cell.
            var cell = double.MaxValue;
            foreach (var p in points)
                if (Math.Abs(p.Y - origin.Y) <= 2.5 && p.X - origin.X > MinCell) cell = Math.Min(cell, p.X - origin.X);
            if (cell == double.MaxValue || (best is { } b && cell < b.Board.Cell * .97)) continue;      // the largest board wins
            if (!tried.Add(((int)Math.Round(cell), (int)(origin.X % cell / 4), (int)(origin.Y % cell / 4)))) continue;
            // That estimate can be a pixel off, which adds up across the board: fit once more from the averaged result.
            if (FitGrid(points, origin, cell) is not { } rough) continue;
            var centre = (rough.Board.X + 4 * rough.Board.Cell, rough.Board.Y + 4 * rough.Board.Cell);
            if (FitGrid(points, centre, rough.Board.Cell) is not { } fit) continue;
            if (best is null || fit.Board.Size > best.Value.Board.Size * 1.03 || fit.Corners > best.Value.Corners) best = fit;
        }
        return best?.Board;
    }

    private static (BoardRect Board, int Corners)? FitGrid((double X, double Y)[] points, (double X, double Y) origin, double cell)
    {
        // Snap every point to the grid; the board is somewhere within six cells of the origin, whatever corner that is.
        const int span = 15;
        var hits = new bool[span, span];
        var snapped = new List<(int Column, int Row, double X, double Y)>();
        foreach (var (x, y) in points)
        {
            var (u, v) = ((x - origin.X) / cell, (y - origin.Y) / cell);
            var (column, row) = ((int)Math.Round(u), (int)Math.Round(v));
            if (Math.Abs(column) > 7 || Math.Abs(row) > 7) continue;
            var tolerance = Math.Min(.2, 2.5 / cell + .01 * Math.Max(Math.Abs(column), Math.Abs(row)));
            if (Math.Abs(u - column) > tolerance || Math.Abs(v - row) > tolerance || hits[row + 7, column + 7]) continue;
            hits[row + 7, column + 7] = true;
            snapped.Add((column + 7, row + 7, x, y));
        }
        if (snapped.Count < MinCorners) return null;

        int Count(int column, int row, int size)
        {
            var n = 0;
            for (var r = Math.Max(0, row); r < Math.Min(span, row + size); r++)
                for (var c = Math.Max(0, column); c < Math.Min(span, column + size); c++)
                    if (hits[r, c]) n++;
            return n;
        }
        var (best, bestColumn, bestRow) = (0, 0, 0);
        for (var row = 0; row <= span - 7; row++)
            for (var column = 0; column <= span - 7; column++)
                if (Count(column, row, 7) is var n && n > best) (best, bestColumn, bestRow) = (n, column, row);
        // A pattern that goes on beyond 7 x 7 corners is a tiled background, not a board.
        if (best < MinCorners || Count(bestColumn - 1, bestRow - 1, 9) - best > 6) return null;

        // Least squares over all corners: far more precise than any single one.
        var inside = snapped.Where(p => p.Column >= bestColumn && p.Column < bestColumn + 7 && p.Row >= bestRow && p.Row < bestRow + 7)
            .Select(p => (I: p.Column - bestColumn + 1.0, J: p.Row - bestRow + 1.0, p.X, p.Y)).ToList();
        var (mi, mj, mx, my) = (inside.Average(p => p.I), inside.Average(p => p.J), inside.Average(p => p.X), inside.Average(p => p.Y));
        var size = inside.Sum(p => (p.I - mi) * (p.X - mx) + (p.J - mj) * (p.Y - my)) / inside.Sum(p => (p.I - mi) * (p.I - mi) + (p.J - mj) * (p.J - mj));
        return (new BoardRect(mx - mi * size, my - mj * size, 8 * size), best);
    }
}
