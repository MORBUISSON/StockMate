using System.Runtime.InteropServices;
using Accessibility;

namespace Stockmate.BoardDetection;

[StructLayout(LayoutKind.Sequential)]
internal struct Rect { public int Left, Top, Right, Bottom; }

[StructLayout(LayoutKind.Sequential)]
internal struct Point { public int X, Y; }

[StructLayout(LayoutKind.Sequential)]
internal struct BitmapHeader
{
    public int Size, Width, Height;
    public short Planes, BitCount;
    public int Compression, SizeImage, XPerMeter, YPerMeter, ColorsUsed, ColorsImportant;
}

internal static partial class Native
{
    public delegate bool EnumWindowsProc(nint window, nint data);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, nint data);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(nint parent, EnumWindowsProc callback, nint data);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindow(nint window);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindowVisible(nint window);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsIconic(nint window);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetClientRect(nint window, out Rect rect);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool ClientToScreen(nint window, ref Point point);
    [LibraryImport("user32.dll")] public static partial nint WindowFromPoint(Point point);
    [LibraryImport("user32.dll")] public static partial nint GetAncestor(nint window, uint flags);
    [LibraryImport("user32.dll")] public static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)] public static partial int GetClassName(nint window, [Out] char[] name, int size);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)] public static partial int GetWindowText(nint window, [Out] char[] name, int size);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool PrintWindow(nint window, nint dc, uint flags);
    [LibraryImport("user32.dll")] public static partial nint GetDC(nint window);
    [LibraryImport("user32.dll")] public static partial int ReleaseDC(nint window, nint dc);
    [DllImport("oleacc.dll")] public static extern int AccessibleObjectFromWindow(nint window, uint item, in Guid kind, [MarshalAs(UnmanagedType.Interface)] out object? element);
    [DllImport("oleacc.dll")] public static extern int AccessibleChildren(IAccessible element, int first, int count, [Out] object[] children, out int found);
    [LibraryImport("gdi32.dll")] public static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteDC(nint dc);
    [LibraryImport("gdi32.dll")] public static partial nint CreateDIBSection(nint dc, in BitmapHeader info, uint usage, out nint bits, nint section, uint offset);
    [LibraryImport("gdi32.dll")] public static partial nint SelectObject(nint dc, nint item);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteObject(nint item);
    [LibraryImport("dwmapi.dll")] public static partial int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
}
