using System.Text.RegularExpressions;

namespace Stockmate.Core;

public enum PageAccess
{
    /// <summary>Free board: analysis page, unrated puzzle, game against the computer, or a site without live games.</summary>
    Training,
    /// <summary>Finished game being reviewed.</summary>
    Review,
    /// <summary>A page of a playing site that is, or could be, a game in progress.</summary>
    LivePlay,
    /// <summary>The page address could not be read.</summary>
    Unreadable,
}

/// <summary>
/// Decides from the page address whether a board on screen may be analysed. On playing sites only pages known to be safe are
/// accepted; anything else, including an unreadable address, is refused. There is deliberately no setting to turn this off.
/// </summary>
public static partial class FairPlay
{
    public static bool IsAllowed(PageAccess access) => access is PageAccess.Training or PageAccess.Review;

    /// <summary>
    /// Verdict for a window from every address read in it, most trustworthy first. A single live page is enough to refuse:
    /// it may share the window (split screen) or be hidden behind an address typed but not yet opened.
    /// </summary>
    public static PageAccess Judge(IEnumerable<string> addresses)
    {
        var verdicts = addresses.Select(Judge).Where(v => v != PageAccess.Unreadable).ToList();
        return verdicts.Count == 0 ? PageAccess.Unreadable : verdicts.Contains(PageAccess.LivePlay) ? PageAccess.LivePlay : verdicts[0];
    }

    public static PageAccess Judge(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return PageAccess.Unreadable;
        address = address.Trim();
        if (!address.Contains("://"))
        {
            if (!SiteName().IsMatch(address)) return PageAccess.Unreadable;    // a word typed in the address bar, not a site
            address = "https://" + address;                                    // browsers hide the scheme
        }
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return PageAccess.Unreadable;
        // The browser's own pages (chrome://, edge://, extensions) say nothing about the board on screen.
        if (uri.Scheme is not ("http" or "https" or "file")) return PageAccess.Unreadable;

        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
        var path = Language().Replace(uri.AbsolutePath.ToLowerInvariant(), "/");
        if (host == "chess.com" || host.EndsWith(".chess.com"))
        {
            // Chess.com forbids engines in rated puzzles, Puzzle Rush and Puzzle Battle, and allows them in unrated puzzles:
            // https://support.chess.com/en/articles/8583921
            // A daily game can still be running while its analysis page is open, so /analysis/game/daily is not in the list.
            if (ChessComReview().IsMatch(path)) return PageAccess.Review;
            return ChessComTraining().IsMatch(path) ? PageAccess.Training : PageAccess.LivePlay;
        }
        if (host == "lichess.org" || host.EndsWith(".lichess.org"))
            return LichessTraining().IsMatch(path) ? PageAccess.Training : PageAccess.LivePlay;
        return PageAccess.Training;
    }

    [GeneratedRegex(@"^(localhost|[^/?#:]+\.[^/?#:]+)([/?#:]|$)")] private static partial Regex SiteName();
    [GeneratedRegex(@"^/[a-z]{2}(?:[-_][a-z]{2,4})?/")] private static partial Regex Language();
    [GeneratedRegex(@"^/(analysis/game/(live|computer|pgn|master)/|games/view/)")] private static partial Regex ChessComReview();
    [GeneratedRegex(@"^/(analysis(?!/game)|practice|play/computer|game/computer|lessons|openings|library|puzzles/(learning|custom|problem)|daily-chess-puzzle)(/|$)")] private static partial Regex ChessComTraining();
    [GeneratedRegex(@"^/(analysis|study|practice|learn|editor)(/|$)")] private static partial Regex LichessTraining();
}
