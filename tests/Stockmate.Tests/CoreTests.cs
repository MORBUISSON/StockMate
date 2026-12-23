namespace Stockmate.Tests;

public class BoardRectTests
{
    [Fact]
    public void All_64_cells_tile_the_board_in_both_orientations()
    {
        foreach (var size in new[] { 160.0, 367.5, 736, 1431 })
        foreach (var white in new[] { true, false })
        {
            var board = new BoardRect(12.25, 40, size);
            for (var cell = 0; cell < 64; cell++)
            {
                var (x, y) = board.Center(cell, white);
                Assert.Equal(cell, board.CellAt(x, y, white));
            }
            Assert.Equal(64, Enumerable.Range(0, 64).Select(c => board.Corner(c, white)).Distinct().Count());
        }
    }

    [Theory]
    [InlineData("g1", "f3", true, 650, 750, 550, 550)]       // the example of the specification: knight g1 to f3
    [InlineData("g1", "f3", false, 150, 50, 250, 250)]
    [InlineData("a8", "h1", true, 50, 50, 750, 750)]
    public void Arrow_goes_from_the_centre_of_the_piece_to_the_centre_of_its_destination(string from, string to, bool white, double x1, double y1, double x2, double y2)
    {
        var arrow = new BoardRect(0, 0, 800).Arrow(Cells.Index(from), Cells.Index(to), white, .2, .4);
        Assert.Equal(7, arrow.Length);
        Assert.Equal((x1, y1), ((arrow[0].X + arrow[6].X) / 2, (arrow[0].Y + arrow[6].Y) / 2));
        Assert.Equal(x2, arrow[3].X, 9);
        Assert.Equal(y2, arrow[3].Y, 9);
        var shaft = Math.Sqrt(Math.Pow(arrow[0].X - arrow[6].X, 2) + Math.Pow(arrow[0].Y - arrow[6].Y, 2));
        Assert.Equal(20, shaft, 9);
    }

    [Fact]
    public void Cells_and_placements_round_trip()
    {
        Assert.Equal("a8", Cells.Name(0));
        Assert.Equal("h1", Cells.Name(63));
        for (var i = 0; i < 64; i++) Assert.Equal(i, Cells.Index(Cells.Name(i)));
        const string placement = "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R";
        Assert.Equal(placement, Cells.ToPlacement(Cells.FromFen(placement)));
    }
}

public class ConfidenceTests
{
    private static List<Iteration> Search(int depth, Func<int, (string Move, int Score)> at) =>
        [.. Enumerable.Range(1, depth).Select(d => new Iteration(d, at(d).Move, at(d).Score, TimeSpan.FromMilliseconds(20 * d * d)))];

    [Fact]
    public void A_deep_stable_search_is_trusted_and_a_young_one_is_not()
    {
        Assert.Equal(0, Confidence.Estimate([]));
        Assert.InRange(Confidence.Estimate(Search(24, _ => ("g1f3", 80))), 92, 99);
        Assert.InRange(Confidence.Estimate(Search(3, _ => ("g1f3", 80))), 1, 60);
    }

    [Fact]
    public void Changing_its_mind_or_its_score_lowers_the_confidence()
    {
        var stable = Confidence.Estimate(Search(20, _ => ("g1f3", 30)));
        var newMove = Confidence.Estimate(Search(20, d => (d < 19 ? "e2e4" : "g1f3", 30)));
        var swinging = Confidence.Estimate(Search(20, d => ("g1f3", d % 2 == 0 ? 150 : -150)));
        Assert.True(newMove < stable - 25, $"{newMove} / {stable}");
        Assert.True(swinging < stable - 15, $"{swinging} / {stable}");
    }

    [Fact]
    public void It_does_not_depend_on_who_is_winning()
    {
        var losing = Confidence.Estimate(Search(22, _ => ("e1e2", -900)));
        var winning = Confidence.Estimate(Search(22, _ => ("e1e2", 900)));
        Assert.Equal(winning, losing);
    }
}

public class FairPlayTests
{
    [Theory]
    // Live, daily, lobby, rated puzzles and anything unknown on a playing site: refused.
    [InlineData("https://www.chess.com/play/online", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/game/live/123456789", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/game/123456789", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/game/daily/123456789", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/analysis/game/daily/123456789", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/live", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/play/online/new?opponent=analysis", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/fr/play/online", PageAccess.LivePlay)]
    [InlineData("chess.com/play/online#/analysis", PageAccess.LivePlay)]
    [InlineData("CHESS.COM/Play/Online", PageAccess.LivePlay)]
    [InlineData("chess.com:443/play/online", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com./play/online", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com//play/online", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/puzzles/rated", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/puzzles", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/puzzles/rush", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/puzzles/battle", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com/puzzles/problems-of-the-day", PageAccess.LivePlay)]
    [InlineData("https://www.chess.com", PageAccess.LivePlay)]
    [InlineData("https://lichess.org/AbCdEfGh", PageAccess.LivePlay)]
    [InlineData("https://lichess.org/AbCdEfGh/black", PageAccess.LivePlay)]
    [InlineData("https://lichess.org/", PageAccess.LivePlay)]
    // Address not readable: refused.
    [InlineData(null, PageAccess.Unreadable)]
    [InlineData("", PageAccess.Unreadable)]
    [InlineData("how to play chess", PageAccess.Unreadable)]
    [InlineData("chess", PageAccess.Unreadable)]
    [InlineData("C:/boards/position.html", PageAccess.Unreadable)]
    [InlineData("127.0.0.1:8080/board", PageAccess.Training)]
    [InlineData("chess.com?x=1", PageAccess.LivePlay)]
    [InlineData("chrome-extension://abcdef/browser.html", PageAccess.Unreadable)]
    [InlineData("edge://newtab/", PageAccess.Unreadable)]
    // Analysis, computer opponent, finished games, other sites: accepted.
    [InlineData("https://www.chess.com/analysis", PageAccess.Training)]
    [InlineData("chess.com/analysis?tab=analysis", PageAccess.Training)]
    [InlineData("https://www.chess.com/pt-BR/analysis", PageAccess.Training)]
    [InlineData("https://www.chess.com/play/computer", PageAccess.Training)]
    [InlineData("https://www.chess.com/game/computer/123456789", PageAccess.Training)]
    [InlineData("https://www.chess.com/practice", PageAccess.Training)]
    [InlineData("https://www.chess.com/puzzles/problem/123456", PageAccess.Training)]
    [InlineData("https://www.chess.com/puzzles/learning", PageAccess.Training)]
    [InlineData("https://www.chess.com/fr/puzzles/custom?theme=fork", PageAccess.Training)]
    [InlineData("https://www.chess.com/daily-chess-puzzle/2026-12-23", PageAccess.Training)]
    [InlineData("https://www.chess.com/analysis/game/live/123456789?tab=review", PageAccess.Review)]
    [InlineData("https://www.chess.com/fr/analysis/game/live/123456789", PageAccess.Review)]
    [InlineData("https://lichess.org/analysis/standard", PageAccess.Training)]
    [InlineData("lichess.org/study/abcd1234", PageAccess.Training)]
    [InlineData("file:///C:/boards/position.html", PageAccess.Training)]
    [InlineData("https://notchess.com/play/online", PageAccess.Training)]
    public void Only_pages_known_to_be_safe_can_be_analysed(string? address, PageAccess expected)
    {
        Assert.Equal(expected, FairPlay.Judge(address));
        Assert.Equal(expected is PageAccess.Training or PageAccess.Review, FairPlay.IsAllowed(expected));
    }

    [Fact]
    public void One_live_page_in_the_window_is_enough_to_refuse()
    {
        const string live = "https://www.chess.com/game/live/1", analysis = "https://www.chess.com/analysis", review = "https://www.chess.com/analysis/game/live/1";
        Assert.Equal(PageAccess.Unreadable, FairPlay.Judge([]));
        Assert.Equal(PageAccess.LivePlay, FairPlay.Judge([live, analysis]));          // typed in the address bar, not opened
        Assert.Equal(PageAccess.LivePlay, FairPlay.Judge([analysis, live]));          // split screen
        Assert.Equal(PageAccess.Review, FairPlay.Judge(["chrome-extension://ui/", review, "best openings"]));
        Assert.Equal(PageAccess.Training, FairPlay.Judge([analysis, review]));
    }
}
