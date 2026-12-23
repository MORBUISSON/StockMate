using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stockmate.Core;
using Stockmate.Engine;
using Stockmate.Overlay;

namespace Stockmate.UI;

/// <summary>The board inside Stockmate: mirrors the followed position, and serves to play moves or to correct pieces.</summary>
public sealed class BoardView : FrameworkElement
{
    private static readonly Brush Light = Solid("#E6EAE3"), Dark = Solid("#6F9079"), LastMove = Solid("#59F2C94C"), Selection = Solid("#802ECC71"), Hint = Solid("#592B2F33");
    private static readonly Dictionary<char, BitmapImage> Pieces = "PNBRQKpnbrqk".ToDictionary(c => c, c =>
        new BitmapImage(new Uri($"pack://application:,,,/Assets/Pieces/{(char.IsUpper(c) ? 'w' : 'b')}{char.ToUpperInvariant(c)}.png")));

    private string _cells = Cells.FromFen(Rules.StartFen);
    private bool _white = true;
    private LegalMove? _last;
    private (int From, int To, string Label, OverlayStyle Style)? _arrow;
    private MoveClass? _judged;
    private int _selected = -1;
    private IReadOnlyList<int> _targets = [];

    public event Action<int>? CellClicked;

    public BoardView() => RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

    public static BitmapImage Piece(char piece) => Pieces[piece];

    public void Display(string cells, bool whiteAtBottom, LegalMove? last, (int, int, string, OverlayStyle)? arrow, MoveClass? judged = null)
    {
        if ((_cells, _white, _last, _arrow, _judged) == (cells, whiteAtBottom, last, arrow, judged)) return;
        (_cells, _white, _last, _arrow, _judged) = (cells, whiteAtBottom, last, arrow, judged);
        InvalidateVisual();
    }

    public void Select(int cell, IReadOnlyList<int> targets)
    {
        (_selected, _targets) = (cell, targets);
        InvalidateVisual();
    }

    private BoardRect Area => new(0, 0, Math.Min(ActualWidth, ActualHeight));

    protected override Size MeasureOverride(Size available)
    {
        var side = Math.Min(available.Width, available.Height);
        return double.IsInfinity(side) ? new(400, 400) : new(side, side);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var point = e.GetPosition(this);
        if (Area.CellAt(point.X, point.Y, _white) is >= 0 and var cell) CellClicked?.Invoke(cell);
    }

    protected override void OnRender(DrawingContext context)
    {
        var board = Area;
        if (board.Size < 8) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        context.PushClip(new RectangleGeometry(new Rect(0, 0, board.Size, board.Size), 6, 6));
        for (var cell = 0; cell < 64; cell++)
        {
            var (x, y) = board.Corner(cell, _white);
            var square = new Rect(x, y, board.Cell, board.Cell);
            var dark = (cell / 8 + cell % 8) % 2 == 1;
            context.DrawRectangle(dark ? Dark : Light, null, square);
            if (_last is not null && (cell == _last.From || cell == _last.To)) context.DrawRectangle(LastMove, null, square);
            if (cell == _selected) context.DrawRectangle(Selection, null, square);

            var shown = _white ? cell : 63 - cell;
            if (shown % 8 == 0) Coordinate(Cells.Name(cell)[1..], x + board.Cell * .05, y + board.Cell * .02);
            if (shown / 8 == 7) Coordinate(Cells.Name(cell)[..1], x + board.Cell * .82, y + board.Cell * .74);

            if (_cells[cell] != '.') context.DrawImage(Pieces[_cells[cell]], square);
            if (_targets.Contains(cell)) context.DrawEllipse(Hint, null, new(x + board.Cell / 2, y + board.Cell / 2), board.Cell * .14, board.Cell * .14);

            void Coordinate(string text, double left, double top) => context.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI Semibold"), board.Cell * .17, dark ? Light : Dark, dpi), new(left, top));
        }
        if (_arrow is var (from, to, label, style)) BoardOverlay.Paint(context, board, from, to, _white, label, style, dpi);
        if (_judged is { } kind && _last is not null)
        {
            var (x, y) = board.Corner(_last.To, _white);
            var radius = board.Cell * .19;                    // top right corner of the square, kept inside the board
            ClassBadge.Paint(context, kind, new(Math.Min(x + board.Cell * .94, board.Size - radius), Math.Max(y + board.Cell * .06, radius)), radius, dpi);
        }
        context.Pop();
    }

    private static SolidColorBrush Solid(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
