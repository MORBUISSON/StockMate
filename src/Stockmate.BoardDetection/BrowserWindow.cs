using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Stockmate.Core;

namespace Stockmate.BoardDetection;

/// <summary>A visible window of a browser. All coordinates are physical screen pixels.</summary>
public sealed record BrowserWindow(nint Handle, string Browser)
{
    // The first class is also used by Electron applications, hence the names below.
    private const string ChromiumClass = "Chrome_WidgetWin_1", FirefoxClass = "MozillaWindowClass";
    private static readonly Dictionary<string, string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Google Chrome", ["msedge"] = "Microsoft Edge", ["opera"] = "Opera", ["brave"] = "Brave",
        ["vivaldi"] = "Vivaldi", ["chromium"] = "Chromium", ["thorium"] = "Thorium", ["arc"] = "Arc", ["firefox"] = "Firefox",
    };

    /// <summary>Open browser windows, front-most first.</summary>
    public static IReadOnlyList<BrowserWindow> FindAll()
    {
        var found = new List<BrowserWindow>();
        var name = new char[64];
        Native.EnumWindows((window, _) =>
        {
            if (!Native.IsWindowVisible(window) || Native.IsIconic(window)) return true;
            if (new string(name, 0, Native.GetClassName(window, name, name.Length)) is not (ChromiumClass or FirefoxClass)) return true;
            const int cloaked = 14;                                      // hidden by Windows, e.g. on another virtual desktop
            if (Native.DwmGetWindowAttribute(window, cloaked, out var hidden, sizeof(int)) == 0 && hidden != 0) return true;
            if (Native.GetClientRect(window, out var client) && client.Right < 200) return true;
            if (ProcessName(window) is { } process && Browsers.TryGetValue(process, out var browser)) found.Add(new(window, browser));
            return true;
        }, 0);
        return found;
    }

    /// <summary>Whether a point of the screen lies in the page area.</summary>
    public bool Contains(double x, double y) => Native.GetClientRect(Handle, out var r) && x - Origin.X >= 0 && y - Origin.Y >= 0 && x - Origin.X < r.Right && y - Origin.Y < r.Bottom;

    public bool IsOpen => Native.IsWindow(Handle) && Native.IsWindowVisible(Handle) && !Native.IsIconic(Handle);

    /// <summary>Screen position of the client area, which is what <see cref="Capture"/> returns.</summary>
    public (int X, int Y) Origin
    {
        get
        {
            var point = new Point();
            Native.ClientToScreen(Handle, ref point);
            return (point.X, point.Y);
        }
    }

    /// <summary>False when another window covers the board, so that the overlay is never drawn over something else.</summary>
    /// <param name="board">In client coordinates.</param>
    public bool Shows(BoardRect board)
    {
        var (x, y) = Origin;
        const uint root = 2;
        return new[] { (.5, .5), (.1, .1), (.9, .1), (.1, .9), (.9, .9) }.All(p =>
            Native.GetAncestor(Native.WindowFromPoint(new Point { X = x + (int)(board.X + p.Item1 * board.Size), Y = y + (int)(board.Y + p.Item2 * board.Size) }), root) == Handle);
    }

    /// <summary>
    /// Picture of this window alone, even when it is partly covered. The overlay is a separate window, so it is never part of
    /// the picture and does not have to be hidden from screen recording. Nothing is stored or sent anywhere.
    /// </summary>
    /// <param name="reuse">A frame that is no longer needed: its memory is used again when the size has not changed.</param>
    public unsafe Frame? Capture(Frame? reuse = null)
    {
        if (!IsOpen || !Native.GetClientRect(Handle, out var client) || client.Right < 1 || client.Bottom < 1) return null;
        var (width, height) = (client.Right, client.Bottom);
        var screen = Native.GetDC(0);
        var memory = Native.CreateCompatibleDC(screen);
        var header = new BitmapHeader { Size = sizeof(BitmapHeader), Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var bitmap = Native.CreateDIBSection(memory, header, 0, out var bits, 0, 0);
        try
        {
            if (bitmap == 0) return null;
            var previous = Native.SelectObject(memory, bitmap);
            const uint clientOnly = 1, renderFullContent = 2;            // the second flag is what makes GPU-drawn pages visible
            var captured = Native.PrintWindow(Handle, memory, clientOnly | renderFullContent);
            Native.SelectObject(memory, previous);
            if (!captured) return null;
            var frame = reuse is not null && (reuse.Width, reuse.Height) == (width, height) ? reuse : new Frame(width, height, new byte[width * height * 4]);
            Marshal.Copy(bits, frame.Pixels, 0, frame.Pixels.Length);
            return frame;
        }
        finally
        {
            if (bitmap != 0) Native.DeleteObject(bitmap);
            Native.DeleteDC(memory);
            Native.ReleaseDC(0, screen);
        }
    }

    private static string? ProcessName(nint window)
    {
        try
        {
            Native.GetWindowThreadProcessId(window, out var id);
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }
}
