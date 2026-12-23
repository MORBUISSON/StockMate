using Stockmate.Core;

namespace Stockmate.BoardDetection;

/// <summary>Turns the picture of a located board into pieces, last-move highlights and orientation. Only squares that changed are recognised again.</summary>
/// <param name="memory">Piece sets already met; what this board teaches is added to it.</param>
public sealed class BoardReader(PieceMemory? memory = null)
{
    private const int Side = SquareClassifier.Side;
    private const int Width = 8 * Side;
    private const int SameSquare = 10;            // largest difference of a channel that is only noise

    private byte[] _picture = new byte[Width * Width * 3];
    private byte[]? _previous;
    private readonly float[][] _scores = new float[64][], _traits = new float[64][];
    private bool _learnt;
    private BoardReading? _reading;

    public BoardReading Read(Frame frame, BoardRect board)
    {
        Resample(frame, board, _picture);
        var changed = Enumerable.Range(0, 64).Where(cell => _previous is null || Differs(cell)).ToList();
        if (changed.Count > 0 || _reading is null)
        {
            Parallel.ForEach(changed, cell => (_scores[cell], _traits[cell]) = SquareClassifier.Look(Square(_picture, cell)));
            var backgrounds = Enumerable.Range(0, 64).Select(Background).ToArray();
            _reading = new BoardReading(Decode(), Coordinates.WhiteAtBottom(frame, board, backgrounds), Highlights(backgrounds));
            _previous ??= new byte[_picture.Length];
            (_previous, _picture) = (_picture, _previous);
            _learnt = false;
        }
        else if (!_learnt)                        // the same picture twice: nothing is moving
        {
            _learnt = true;
            if (memory?.Learn(_reading.Cells, _traits) == true) _reading = _reading with { Cells = Decode() };
        }
        return _reading;
    }

    // Averages the pixels falling into each of the 256 x 256 points, so that every board size ends up the same.
    private static void Resample(Frame frame, BoardRect board, byte[] target)
    {
        var step = board.Size / Width;
        (int First, float[] Weights) Span(double start, int limit)
        {
            var (from, to) = (Math.Clamp(start, 0, limit - 1), Math.Clamp(start + step, 0, limit));
            var first = (int)from;
            var weights = new float[Math.Max(1, (int)Math.Ceiling(to) - first)];
            for (var i = 0; i < weights.Length; i++) weights[i] = (float)Math.Max(1e-3, Math.Min(to, first + i + 1) - Math.Max(from, first + i));
            var sum = weights.Sum();
            return (first, [.. weights.Select(w => w / sum)]);
        }
        var columns = Enumerable.Range(0, Width).Select(x => Span(board.X + x * step, frame.Width)).ToArray();
        Parallel.For(0, Width, y =>
        {
            var (row, rowWeights) = Span(board.Y + y * step, frame.Height);
            for (var x = 0; x < Width; x++)
            {
                var (column, columnWeights) = columns[x];
                var (r, g, b) = (.5f, .5f, .5f);
                for (var j = 0; j < rowWeights.Length; j++)
                {
                    var i = ((row + j) * frame.Width + column) * 4;
                    foreach (var w in columnWeights)
                    {
                        var weight = w * rowWeights[j];
                        b += weight * frame.Pixels[i];
                        g += weight * frame.Pixels[i + 1];
                        r += weight * frame.Pixels[i + 2];
                        i += 4;
                    }
                }
                var t = (y * Width + x) * 3;
                (target[t], target[t + 1], target[t + 2]) = ((byte)r, (byte)g, (byte)b);
            }
        });
    }

    private static int Offset(int cell, int x, int y) => ((cell / 8 * Side + y) * Width + cell % 8 * Side + x) * 3;

    private static byte[] Square(byte[] picture, int cell)
    {
        var square = new byte[Side * Side * 3];
        for (var y = 0; y < Side; y++) picture.AsSpan(Offset(cell, 0, y), Side * 3).CopyTo(square.AsSpan(y * Side * 3));
        return square;
    }

    private bool Differs(int cell)
    {
        for (var y = 0; y < Side; y++)
        {
            var now = _picture.AsSpan(Offset(cell, 0, y), Side * 3);
            var before = _previous.AsSpan(Offset(cell, 0, y), Side * 3);
            for (var i = 0; i < now.Length; i++)
                if (Math.Abs(now[i] - before[i]) > SameSquare) return true;
        }
        return false;
    }

    // Best class of every square, given that pawns never stand on the first or last row and that each side has one king.
    private string Decode()
    {
        var cells = new char[64];
        // The network alone says which squares are empty; the names of the pieces come from the set learnt, when it is known.
        var occupied = Enumerable.Range(0, 64).Where(cell => _scores[cell].Max() > _scores[cell][0]).ToList();
        var scores = (float[][])_scores.Clone();
        if (memory?.Recognise([.. occupied.Select(cell => _traits[cell])]) is { } known)
            for (var i = 0; i < occupied.Count; i++) scores[occupied[i]] = known[i];
        char Best(int cell, Func<char, bool> allowed) => SquareClassifier.Classes.Where(c => allowed(c) && !(cell is < 8 or > 55 && c is 'P' or 'p'))
            .MaxBy(c => scores[cell][SquareClassifier.Classes.IndexOf(c)]);
        for (var cell = 0; cell < 64; cell++) cells[cell] = Best(cell, _ => true);
        foreach (var king in "Kk")
        {
            var side = Cells.Color(king);
            if (cells.Count(c => c == king) == 1 || !cells.Any(c => Cells.Color(c) == side)) continue;
            float Advantage(int cell) => scores[cell][SquareClassifier.Classes.IndexOf(king)] - scores[cell][SquareClassifier.Classes.IndexOf(Best(cell, c => c != king))];
            var place = Enumerable.Range(0, 64).Where(cell => Cells.Color(cells[cell]) == side).MaxBy(Advantage);
            foreach (var cell in Enumerable.Range(0, 64).Where(cell => cells[cell] == king)) cells[cell] = Best(cell, c => c != king);
            cells[place] = king;
        }
        return new string(cells);
    }

    // The background of a square is the median colour along its edge, where pieces rarely reach.
    private (byte R, byte G, byte B) Background(int cell)
    {
        var edge = Enumerable.Range(3, Side - 6).SelectMany(i => new[] { Offset(cell, i, 2), Offset(cell, i, Side - 3), Offset(cell, 2, i), Offset(cell, Side - 3, i) }).ToList();
        byte Median(int channel) => edge.Select(i => _picture[i + channel]).Order().ElementAt(edge.Count / 2);
        return (Median(0), Median(1), Median(2));
    }

    private static List<int> Highlights((byte R, byte G, byte B)[] colours)
    {
        var found = new List<int>();
        for (var parity = 0; parity < 2; parity++)
        {
            var cells = Enumerable.Range(0, 64).Where(c => (c / 8 + c % 8) % 2 == parity).ToList();
            byte Median(Func<(byte R, byte G, byte B), byte> channel) => cells.Select(c => channel(colours[c])).Order().ElementAt(16);
            var (r, g, b) = (Median(c => c.R), Median(c => c.G), Median(c => c.B));
            var gaps = cells.Select(c => (Cell: c, Gap: Math.Abs(colours[c].R - r) + Math.Abs(colours[c].G - g) + Math.Abs(colours[c].B - b))).OrderBy(c => c.Gap).ToList();
            // Marble or metal boards are uneven by nature: a highlight must stand out from that too.
            found.AddRange(gaps.Where(c => c.Gap > 45 + 3 * gaps[16].Gap).Select(c => c.Cell));
        }
        found.Sort();
        return found;
    }
}
