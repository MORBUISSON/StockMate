using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Accessibility;

namespace Stockmate.BoardDetection;

/// <summary>
/// Reads what a browser window is showing, through Windows' accessibility interface. Each source is tried on its own: a single
/// broken element (Opera GX's animated background is one) makes Windows give up a whole search.
/// </summary>
public static class PageAddress
{
    private const string PageClass = "Chrome_RenderWidgetHostHWND";      // child window that holds the page in every Chromium browser

    // Address bar of Chrome, Edge, Brave, Vivaldi and Chromium, then of Opera, then of Firefox.
    private static readonly Condition AddressBar = new OrCondition(
        new PropertyCondition(AutomationElement.ClassNameProperty, "OmniboxViewViews"),
        new PropertyCondition(AutomationElement.ClassNameProperty, "AddressTextfieldView"),
        new PropertyCondition(AutomationElement.AutomationIdProperty, "urlbar-input"));
    private static readonly Condition Document = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document);

    /// <summary>
    /// Every address found: the pages themselves first (several in split screen), then the address bar, which may also hold
    /// something the user is typing. Empty when nothing can be read.
    /// </summary>
    public static IReadOnlyList<string> ReadAll(nint window)
    {
        var root = Attempt(() => AutomationElement.FromHandle(window));
        if (root is null) return [];
        var pages = Pages(window).Select(page => Attempt(() => AutomationElement.FromHandle(page).FindFirst(TreeScope.Subtree, Document))).ToList();
        if (pages.All(p => p is null)) pages = Attempt(() => root.FindAll(TreeScope.Descendants, Document))?.Cast<AutomationElement?>().ToList() ?? [];
        var bar = Attempt(() => root.FindFirst(TreeScope.Descendants, AddressBar));
        List<string> found = [.. pages.Append(bar).Select(Text).OfType<string>()];
        return bar is null ? [.. found, .. Older(window, found.Count > 0)] : found;
    }

    // Largest first: the page itself comes before the side panels.
    private static IEnumerable<nint> Pages(nint window)
    {
        var found = new List<(nint Window, long Area)>();
        var name = new char[64];
        Native.EnumChildWindows(window, (child, _) =>
        {
            if (Native.IsWindowVisible(child) && new string(name, 0, Native.GetClassName(child, name, name.Length)) == PageClass && Native.GetClientRect(child, out var r))
                found.Add((child, (long)r.Right * r.Bottom));
            return true;
        }, 0);
        return found.OrderByDescending(p => p.Area).Select(p => p.Window);
    }

    // ---- Fallback: the older accessibility interface, which gets past elements that break the other one.

    private const int DocumentRole = 15, EditRole = 42, MostElements = 1000;
    private static readonly TimeSpan OlderLifetime = TimeSpan.FromSeconds(5);
    private static readonly ConcurrentDictionary<nint, (string Title, long At, IAccessible? Bar, string[] Found)> OlderReads = [];

    // Walking through the window takes about half a second, so its result is kept for a while; the address bar itself is read again
    // every time. When the page is already known, the bar is only a second opinion: once found, no more walking.
    private static IEnumerable<string> Older(nint window, bool pageKnown)
    {
        var letters = new char[256];
        var title = new string(letters, 0, Native.GetWindowText(window, letters, letters.Length));
        if (OlderReads.TryGetValue(window, out var last))
        {
            var now = last.Bar is null ? null : Address(last.Bar);
            if (pageKnown && now is not null) return [now];
            if (last.Title == title && Stopwatch.GetElapsedTime(last.At) < OlderLifetime) return now is null ? last.Found : last.Found.Append(now);
        }

        const uint client = 0xFFFFFFFC;
        var found = new List<string>();
        IAccessible? bar = null;
        var seen = 0;
        if (Native.AccessibleObjectFromWindow(window, client, typeof(IAccessible).GUID, out var root) == 0 && root is IAccessible start) Walk(start);
        OlderReads[window] = (title, Stopwatch.GetTimestamp(), bar, [.. found]);
        return found;

        void Walk(IAccessible element)
        {
            if (++seen > MostElements) return;
            var role = Attempt(() => element.get_accRole(0)) as int?;
            if (role is EditRole or DocumentRole)
            {
                if (Address(element) is not { } address) return;
                found.Add(address);
                if (role == EditRole) bar ??= element;
                return;
            }
            var children = new object[Attempt(() => (object)element.accChildCount) as int? ?? 0];
            if (children.Length == 0 || Native.AccessibleChildren(element, 0, children.Length, children, out var count) < 0) return;
            foreach (var child in children.Take(count).OfType<IAccessible>()) Walk(child);
        }
    }

    // Other fields of the browser are edits too: only text that looks like an address counts.
    private static string? Address(IAccessible element) => Attempt(() => element.get_accValue(0)) is { } value && value.Contains('.') && !value.Contains(' ') ? value : null;

    private static string? Text(AutomationElement? element) => Attempt(() =>
        element is not null && element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) && ((ValuePattern)pattern).Current.Value is { Length: > 0 } value ? value : null);

    private static T? Attempt<T>(Func<T?> read) where T : class
    {
        try { return read(); }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or COMException or TimeoutException or ArgumentException or InvalidCastException or NotImplementedException) { return null; }
    }
}
