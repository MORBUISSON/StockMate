using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Stockmate.Core;

namespace Stockmate.Overlay;

/// <param name="Thickness">Fraction of a cell.</param>
/// <param name="Head">Fraction of a cell.</param>
public sealed record OverlayStyle(Color Arrow, double Thickness, double Opacity, double Head, Color Square);

/// <summary>
/// Transparent window laid exactly over the board of another application. It shows one arrow at most, lets every click through
/// and never takes the focus. All positions are physical pixels, so it stays aligned whatever the scaling of each screen.
/// </summary>
public sealed class BoardOverlay : Window
{
    private readonly ArrowLayer _layer = new();
    private readonly Native.WinEventProc _onMoved;           // kept in a field: Windows calls it for as long as the hook lives
    private readonly nint _handle;
    private nint _hook, _target;
    private (int Width, int Height) _targetSize;
    private BoardRect _board;
    private bool _wanted, _editing;

    /// <summary>Raised when the user has finished placing the frame by hand; screen pixels, or null when cancelled.</summary>
    public event Action<BoardRect?>? Edited;

    public BoardOverlay()
    {
        (Title, WindowStyle, ResizeMode, AllowsTransparency, Background) = ("Stockmate overlay", WindowStyle.None, ResizeMode.NoResize, true, Brushes.Transparent);
        (Topmost, ShowInTaskbar, ShowActivated, Focusable, Content) = (true, false, false, false, _layer);
        (Left, Top, Width, Height) = (-10000, -10000, 100, 100);
        _onMoved = (_, _, window, item, _, _, _) => { if (window == _target && item == 0) Align(); };
        _handle = new WindowInteropHelper(this).EnsureHandle();
        SetInteractive(false);
    }

    /// <summary>Follows a board from now on.</summary>
    /// <param name="board">In client coordinates of <paramref name="window"/>.</param>
    public void Attach(nint window, BoardRect board)
    {
        if (_editing) return;
        _board = board;
        if (window != _target)
        {
            Detach();
            _target = window;
            const uint locationChange = 0x800B, outOfContext = 0;
            var thread = Native.GetWindowThreadProcessId(window, out var process);
            _hook = Native.SetWinEventHook(locationChange, locationChange, 0, _onMoved, process, thread, outOfContext);
        }
        _targetSize = ClientSize();
        Align();
    }

    /// <summary>Draws the only arrow, replacing the previous one.</summary>
    public void Point(int from, int to, bool whiteAtBottom, string label, OverlayStyle style)
    {
        _layer.Draw(from, to, whiteAtBottom, label, style);
        _wanted = true;
        Align();
    }

    /// <summary>Removes everything from the screen at once.</summary>
    public void Clear()
    {
        _wanted = false;
        if (!_editing) Align();
    }

    /// <summary>Lets the user drag and resize a frame over the board: Enter to accept, Escape to cancel.</summary>
    public void Edit(BoardRect start, string help)
    {
        _editing = true;
        _layer.Frame = help;
        SetInteractive(true);
        Move(start);
        Show();
        Activate();
        Focus();
    }

    protected override void OnClosed(EventArgs e)
    {
        Detach();
        base.OnClosed(e);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        // WPF has just resized the window for the new screen; the board under it did not change.
        base.OnDpiChanged(oldDpi, newDpi);
        if (!_editing) Dispatcher.BeginInvoke(Align);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!_editing || e.Key is not (Key.Enter or Key.Escape)) return;
        Native.GetWindowRect(_handle, out var r);
        _editing = false;
        _layer.Frame = null;
        SetInteractive(false);
        Align();
        Edited?.Invoke(e.Key == Key.Enter ? new BoardRect(r.Left, r.Top, r.Right - r.Left) : null);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!_editing) return;
        const uint press = 0xA1;                             // hand the drag over to Windows: caption to move, corner to resize
        const int caption = 2, bottomRight = 17;
        var point = e.GetPosition(this);
        Native.ReleaseCapture();
        Native.SendMessage(_handle, press, ActualWidth - point.X < 40 && ActualHeight - point.Y < 40 ? bottomRight : caption, 0);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if (_editing && Math.Abs(info.NewSize.Width - info.NewSize.Height) > .5) Height = Width;
    }

    private void Align()
    {
        if (_editing) return;
        // A window being resized no longer has its board where it was: hidden until the board has been found again.
        if (!_wanted || _target == 0 || !Native.IsWindow(_target) || Native.IsIconic(_target) || ClientSize() != _targetSize)
        {
            if (IsVisible) Hide();
            return;
        }
        var origin = new Native.Point();
        Native.ClientToScreen(_target, ref origin);
        Move(_board with { X = origin.X + _board.X, Y = origin.Y + _board.Y });
        if (!IsVisible) Show();
    }

    private void Move(BoardRect r)
    {
        const uint noActivate = 0x10;
        const nint topmost = -1;
        var size = (int)Math.Round(r.Size);
        Native.SetWindowPos(_handle, topmost, (int)Math.Round(r.X), (int)Math.Round(r.Y), size, size, noActivate);
    }

    private (int, int) ClientSize() => Native.GetClientRect(_target, out var r) ? (r.Right, r.Bottom) : default;

    private void Detach()
    {
        if (_hook != 0) Native.UnhookWinEvent(_hook);
        (_hook, _target) = (0, 0);
    }

    private void SetInteractive(bool interactive)
    {
        const int extendedStyle = -20;
        const nint clickThrough = 0x20, toolWindow = 0x80, layered = 0x80000, neverActive = 0x08000000;
        var style = Native.GetWindowLong(_handle, extendedStyle) | toolWindow | layered;
        Native.SetWindowLong(_handle, extendedStyle, interactive ? style & ~(clickThrough | neverActive) : style | clickThrough | neverActive);
    }

    /// <summary>Draws in the coordinates of a board that fills the window.</summary>
    private sealed class ArrowLayer : FrameworkElement
    {
        private (int From, int To, bool White, string Label, OverlayStyle Style)? _arrow;
        private string? _frame;

        public string? Frame { set { _frame = value; InvalidateVisual(); } }

        public void Draw(int from, int to, bool white, string label, OverlayStyle style)
        {
            if (_arrow == (from, to, white, label, style)) return;
            var moved = (_arrow?.From, _arrow?.To) != (from, to);
            _arrow = (from, to, white, label, style);
            InvalidateVisual();
            if (moved) BeginAnimation(OpacityProperty, new DoubleAnimation(.2, 1, TimeSpan.FromMilliseconds(120)));
        }

        protected override void OnRender(DrawingContext context)
        {
            var board = new BoardRect(0, 0, ActualWidth);
            if (_frame is not null)
            {
                var pen = new Pen(Brushes.LimeGreen, 2);
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), pen, new System.Windows.Rect(1, 1, Math.Max(0, ActualWidth - 2), Math.Max(0, ActualHeight - 2)));
                for (var i = 1; i < 8; i++)
                {
                    context.DrawLine(new Pen(Brushes.LimeGreen, .6), new(i * board.Cell, 0), new(i * board.Cell, ActualHeight));
                    context.DrawLine(new Pen(Brushes.LimeGreen, .6), new(0, i * board.Cell), new(ActualWidth, i * board.Cell));
                }
                context.DrawRectangle(Brushes.LimeGreen, null, new System.Windows.Rect(Math.Max(0, ActualWidth - 22), Math.Max(0, ActualHeight - 22), 22, 22));
                var help = Text(_frame, 14, Brushes.White);
                help.MaxTextWidth = Math.Max(60, ActualWidth - 40);
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb(215, 24, 27, 30)), null, new System.Windows.Rect(12, 12, help.Width + 16, help.Height + 12));
                context.DrawText(help, new(20, 18));
            }
            else if (_arrow is var (from, to, white, label, style))
                Paint(context, board, from, to, white, label, style, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        private FormattedText Text(string text, double size, Brush brush) =>
            new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    /// <summary>The one drawing of a recommendation, shared by the overlay and by the board inside Stockmate.</summary>
    public static void Paint(DrawingContext context, BoardRect board, int from, int to, bool whiteAtBottom, string label, OverlayStyle style, double pixelsPerDip)
    {
        var (x, y) = board.Corner(to, whiteAtBottom);
        var square = new SolidColorBrush(style.Square) { Opacity = .28 };
        context.DrawRectangle(square, new Pen(new SolidColorBrush(style.Square) { Opacity = .75 }, board.Cell * .035), new System.Windows.Rect(x + board.Cell * .018, y + board.Cell * .018, board.Cell * .964, board.Cell * .964));

        var points = board.Arrow(from, to, whiteAtBottom, style.Thickness, style.Head).Select(p => new System.Windows.Point(p.X, p.Y)).ToArray();
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(points[0], true, true);
            path.PolyLineTo(points[1..], true, true);
        }
        var outline = new Pen(new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), Math.Max(1, board.Cell * .012)) { LineJoin = PenLineJoin.Round };
        context.PushOpacity(style.Opacity);
        context.DrawGeometry(new SolidColorBrush(style.Arrow), outline, shape);
        context.Pop();

        if (label == "") return;
        var text = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), Math.Max(9, board.Cell * .17), Brushes.White, pixelsPerDip);
        var pill = new System.Windows.Rect(x + board.Cell - text.Width - board.Cell * .13, y + board.Cell * .03, text.Width + board.Cell * .1, text.Height);
        context.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(225, 24, 27, 30)), null, pill, pill.Height / 2, pill.Height / 2);
        context.DrawText(text, new(pill.X + board.Cell * .05, pill.Y));
    }
}

internal static partial class Native
{
    public delegate void WinEventProc(nint hook, uint kind, nint window, int item, int child, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] public static extern bool GetClientRect(nint window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(nint window, ref Point point);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] public static extern nint SendMessage(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLong(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern nint SetWindowLong(nint window, int index, nint value);
}
