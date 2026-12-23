namespace Stockmate.Core;

/// <summary>A square board in any 2D space (screen pixels, WPF units...). Every arrow and highlight position derives from it.</summary>
public readonly record struct BoardRect(double X, double Y, double Size)
{
    public double Cell => Size / 8;

    /// <summary>Top-left corner of a cell as displayed, for either orientation.</summary>
    public (double X, double Y) Corner(int cell, bool whiteAtBottom)
    {
        var shown = whiteAtBottom ? cell : 63 - cell;
        return (X + shown % 8 * Cell, Y + shown / 8 * Cell);
    }

    public (double X, double Y) Center(int cell, bool whiteAtBottom)
    {
        var (x, y) = Corner(cell, whiteAtBottom);
        return (x + Cell / 2, y + Cell / 2);
    }

    /// <summary>The cell under a point, or -1 outside the board.</summary>
    public int CellAt(double x, double y, bool whiteAtBottom)
    {
        var (column, row) = ((int)Math.Floor((x - X) / Cell), (int)Math.Floor((y - Y) / Cell));
        if (column is < 0 or > 7 || row is < 0 or > 7) return -1;
        return whiteAtBottom ? row * 8 + column : 63 - row * 8 - column;
    }

    /// <summary>Outline of an arrow whose tail is at the centre of <paramref name="from"/> and whose tip is at the centre of <paramref name="to"/>.</summary>
    /// <param name="thickness">Shaft width, as a fraction of a cell.</param>
    /// <param name="head">Head length, as a fraction of a cell.</param>
    public (double X, double Y)[] Arrow(int from, int to, bool whiteAtBottom, double thickness, double head)
    {
        var (start, tip) = (Center(from, whiteAtBottom), Center(to, whiteAtBottom));
        var (dx, dy) = (tip.X - start.X, tip.Y - start.Y);
        var length = Math.Sqrt(dx * dx + dy * dy);
        var (ux, uy) = (dx / length, dy / length);
        var (half, wing, neck) = (thickness * Cell / 2, Math.Max(head * .5, thickness) * Cell, length - head * Cell);
        (double, double) At(double along, double side) => (start.X + ux * along - uy * side, start.Y + uy * along + ux * side);
        return [At(0, half), At(neck, half), At(neck, wing), tip, At(neck, -wing), At(neck, -half), At(0, -half)];
    }
}
