using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Stockmate.UI;

/// <summary>Keyboard shortcuts that work while the browser has the focus.</summary>
internal sealed partial class Shortcuts : IDisposable
{
    private readonly HwndSource _source;
    private Action[] _actions = [];

    public Shortcuts(Window window)
    {
        _source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle());
        _source.AddHook(OnMessage);
    }

    /// <returns>The shortcuts that Windows refused because another application owns them.</returns>
    public IReadOnlyList<string> Register(params (string Shortcut, Action Action)[] shortcuts)
    {
        Clear();
        _actions = [.. shortcuts.Select(s => s.Action)];
        const uint noRepeat = 0x4000;
        return [.. shortcuts.Where((s, i) => Parse(s.Shortcut) is var (modifiers, key) && !RegisterHotKey(_source.Handle, i, (uint)modifiers | noRepeat, (uint)KeyInterop.VirtualKeyFromKey(key))).Select(s => s.Shortcut)];
    }

    /// <summary>Reads "Ctrl+Alt+A"; null when empty or without a modifier, which would steal a plain key from every application.</summary>
    public static (ModifierKeys Modifiers, Key Key)? Parse(string shortcut)
    {
        var parts = shortcut.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            if (part is not ("Ctrl" or "Alt" or "Shift")) return null;
            modifiers |= part switch { "Ctrl" => ModifierKeys.Control, "Alt" => ModifierKeys.Alt, _ => ModifierKeys.Shift };
        }
        return modifiers != 0 && Enum.TryParse<Key>(parts[^1], out var key) && key != Key.None ? (modifiers, key) : null;
    }

    public static string? Format(ModifierKeys modifiers, Key key)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return null;
        var text = (modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + key;
        return Parse(text) is null ? null : text;
    }

    public void Dispose()
    {
        Clear();
        _source.RemoveHook(OnMessage);
    }

    private void Clear()
    {
        for (var i = 0; i < _actions.Length; i++) UnregisterHotKey(_source.Handle, i);
        _actions = [];
    }

    private nint OnMessage(nint window, int message, nint id, nint data, ref bool handled)
    {
        const int hotKey = 0x312;
        if (message != hotKey || id < 0 || id >= _actions.Length) return 0;
        handled = true;
        _actions[id]();
        return 0;
    }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool UnregisterHotKey(nint window, int id);
}
