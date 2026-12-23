using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stockmate.BoardDetection;

namespace Stockmate.Tests;

/// <summary>Pictures of a web page with a board on it, drawn here so that the right answer is known exactly.</summary>
internal static class TestPage
{
    private static readonly Dictionary<char, BitmapImage> Pieces = "PNBRQKpnbrqk".ToDictionary(c => c, c =>
    {
        var image = new BitmapImage();
        image.BeginInit();
        (image.CacheOption, image.UriSource) = (BitmapCacheOption.OnLoad, new Uri(Path.Combine(EngineTests.RepositoryRoot(), "src", "Stockmate.UI", "Assets", "Pieces", $"{(char.IsUpper(c) ? 'w' : 'b')}{char.ToUpperInvariant(c)}.png")));
        image.EndInit();
        image.Freeze();
        return image;
    });

    /// <param name="cells">Right way up; null for a page without a board.</param>
    public static Frame Draw(int width, int height, BoardRect board, string? cells, bool white = true, string light = "#EBECD0", string dark = "#739552",
        bool coordinates = true, int[]? highlighted = null)
    {
        static Brush Paint(string colour) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour));
        FormattedText Text(string text, double size, Brush brush) => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, brush, 1);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Paint("#302E2B"), null, new(0, 0, width, height));
            for (var i = 0; i < 12; i++) context.DrawText(Text($"{i + 1}. e4 e5  Nf3 Nc6", 15, Brushes.LightGray), new(width - 190, 20 + 24 * i));
            for (var cell = 0; cells is not null && cell < 64; cell++)
            {
                var (x, y) = board.Corner(cell, white);
                var isDark = (cell / 8 + cell % 8) % 2 == 1;
                context.DrawRectangle(Paint(isDark ? dark : light), null, new(x, y, board.Cell, board.Cell));
                if (highlighted?.Contains(cell) == true) context.DrawRectangle(Paint("#80FFFF33"), null, new(x, y, board.Cell, board.Cell));
                var shown = white ? cell : 63 - cell;
                if (coordinates && shown % 8 == 0) context.DrawText(Text(Cells.Name(cell)[1..], board.Cell * .19, Paint(isDark ? light : dark)), new(x + board.Cell * .05, y + board.Cell * .01));
                if (cells[cell] != '.') context.DrawImage(Pieces[cells[cell]], new(x, y, board.Cell, board.Cell));
            }
        }
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var pixels = new byte[width * height * 4];
        target.CopyPixels(pixels, width * 4, 0);
        return new Frame(width, height, pixels);
    }
}

public class DetectionTests
{
    private const string Middlegame = "r4rk1/1pp1qppp/p1np1n2/2b1p1B1/2B1P1b1/P1NP1N2/1PP1QPPP/R4RK1";
    private static readonly string Start = Cells.FromFen(Rules.StartFen);

    [Theory]
    [InlineData(1280, 720, 40, 30, 320)]
    [InlineData(1366, 768, 200.5, 60, 560)]
    [InlineData(1920, 1080, 311, 97, 736)]
    [InlineData(2560, 1440, 700, 150, 1096)]
    [InlineData(3840, 2160, 900, 200, 1720)]
    public void The_board_and_its_64_squares_are_found_at_every_size(int width, int height, double x, double y, double size)
    {
        var truth = new BoardRect(x, y, size);
        foreach (var white in new[] { true, false })
        {
            var frame = TestPage.Draw(width, height, truth, Cells.FromFen(Middlegame), white);
            var found = BoardLocator.Locate(frame);
            Assert.NotNull(found);
            for (var cell = 0; cell < 64; cell++)
            {
                var (expected, actual) = (truth.Center(cell, white), found.Value.Center(cell, white));
                Assert.InRange(actual.X, expected.X - 1.5, expected.X + 1.5);
                Assert.InRange(actual.Y, expected.Y - 1.5, expected.Y + 1.5);
            }
            var again = BoardLocator.Locate(frame, found);                // the quick search around the last place agrees
            Assert.True(again is { } b && Math.Abs(b.X - found.Value.X) < .5 && Math.Abs(b.Y - found.Value.Y) < .5 && Math.Abs(b.Size - found.Value.Size) < .5);
        }
    }

    [Theory]
    [InlineData("#EBECD0", "#739552")]
    [InlineData("#F0D9B5", "#B58863")]
    [InlineData("#DEE3E6", "#8CA2AD")]
    [InlineData("#667188", "#28333F")]
    [InlineData("#739552", "#EBECD0")]      // unusual on purpose: nothing may depend on which colour is where
    public void Pieces_orientation_and_last_move_are_read_whatever_the_colours(string light, string dark)
    {
        int[] move = [Cells.Index("e2"), Cells.Index("e1")];
        foreach (var position in new[] { Middlegame, "8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8", "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R" })
        foreach (var white in new[] { true, false })
        {
            var cells = Cells.FromFen(position);
            var board = new BoardRect(120, 48, 640);
            var reading = new BoardReader().Read(TestPage.Draw(1280, 800, board, cells, white, light, dark, highlighted: move), board);
            Assert.Equal(white ? cells : Cells.Rotate(cells), reading.Cells);
            Assert.Equal(white, reading.WhiteAtBottom);
            Assert.Equal(move.Select(c => white ? c : 63 - c).Order(), reading.Highlighted);
        }
    }

    [Fact]
    public void Without_coordinates_the_orientation_is_reported_as_unknown()
    {
        var board = new BoardRect(120, 48, 640);
        Assert.Null(new BoardReader().Read(TestPage.Draw(1280, 800, board, Start, coordinates: false), board).WhiteAtBottom);
    }

    [Fact]
    public void A_page_without_a_board_and_a_tiled_background_are_not_mistaken_for_one()
    {
        Assert.Null(BoardLocator.Locate(TestPage.Draw(1280, 800, default, null)));
        var tiles = new byte[1280 * 800 * 4];
        for (var i = 0; i < 1280 * 800; i++) tiles.AsSpan(i * 4, 4).Fill((byte)((i % 1280 / 60 + i / 1280 / 60) % 2 == 0 ? 220 : 90));
        Assert.Null(BoardLocator.Locate(new Frame(1280, 800, tiles)));
    }

    [Fact]
    public void Only_a_real_change_produces_a_new_reading()
    {
        var board = new BoardRect(120, 48, 640);
        var reader = new BoardReader();
        var before = reader.Read(TestPage.Draw(1280, 800, board, Start), board);
        Assert.Same(before, reader.Read(TestPage.Draw(1280, 800, board, Start), board));

        var after = Cells.FromFen("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR");
        Assert.Equal(after, reader.Read(TestPage.Draw(1280, 800, board, after), board).Cells);
    }

    [Fact]
    public void Castling_en_passant_and_promotion_are_followed_from_pictures()
    {
        var tracker = new GameTracker();
        var reader = new BoardReader();
        var board = new BoardRect(100, 60, 600);
        void Show(string placement)
        {
            var reading = reader.Read(TestPage.Draw(1100, 720, board, Cells.FromFen(placement)), board);
            Assert.Equal(placement, Cells.ToPlacement(reading.Cells));
            var result = tracker.Observe(reading, TimeSpan.FromSeconds(3));
            Assert.True(placement == Cells.ToPlacement(Cells.FromFen(tracker.Fen)), $"{result}: {tracker.Fen}");
        }

        Show("r3k2r/5ppp/8/8/5p2/8/4P1PP/R3K2R");
        Assert.True(tracker.WhiteToMove);
        Show("r3k2r/5ppp/8/8/5p2/8/4P1PP/R4RK1");
        Assert.Equal("O-O", tracker.LastMove!.San);
        Show("2kr3r/5ppp/8/8/5p2/8/4P1PP/R4RK1");
        Assert.StartsWith("O-O-O", tracker.LastMove!.San);

        tracker.ForgetScreen();
        tracker.Load("4k3/1P6/8/8/5p2/8/4P3/4K3 w - - 0 1");
        Show("4k3/1P6/8/8/5p2/8/4P3/4K3");
        Show("4k3/1P6/8/8/4Pp2/8/8/4K3");
        Assert.Contains(" e3 ", tracker.Fen);
        Show("4k3/1P6/8/8/8/4p3/8/4K3");
        Assert.Equal("f4e3", tracker.LastMove!.Uci);
        Show("1Q2k3/8/8/8/8/4p3/8/4K3");
        Assert.Equal("b7b8q", tracker.LastMove!.Uci);
    }
}

public class PieceMemoryTests
{
    private static readonly BoardRect Board = new(40, 40, 512);
    // Another artist: every piece is drawn with the picture of the next one, which no network can guess.
    private static string Disguise(string cells) => string.Concat(cells.Select(c => "PNBRQKpnbrqk".IndexOf(c) is >= 0 and var i ? "NBRQKPnbrqkp"[i] : c));
    private static Frame Draw(string cells, bool white = true, string light = "#EBECD0", string dark = "#739552") => TestPage.Draw(800, 600, Board, Disguise(cells), white, light, dark);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_unusual_set_is_learnt_from_the_starting_position_and_kept(bool white)
    {
        var path = Path.Combine(Path.GetTempPath(), $"stockmate-{Guid.NewGuid():N}", "pieces.json");
        try
        {
            var middlegame = Cells.FromFen("r4rk1/1pp1qppp/p1np1n2/2b1p1B1/2B1P1b1/P1NP1N2/1PP1QPPP/R4RK1");
            string Upright(string cells) => white ? cells : Cells.Rotate(cells);
            var memory = new PieceMemory(path);
            Assert.NotEqual(middlegame, Upright(new BoardReader(memory).Read(Draw(middlegame, white), Board).Cells));

            var reader = new BoardReader(memory);
            var start = Draw(Cells.FromFen(Rules.StartFen), white);
            reader.Read(start, Board);
            Assert.Equal(0, memory.Count);                                             // seen once: something may still be moving
            Assert.Equal(Cells.FromFen(Rules.StartFen), Upright(reader.Read(start, Board).Cells));
            Assert.Equal(1, memory.Count);

            var later = new PieceMemory(path);                                         // the application was restarted
            Assert.Equal(middlegame, Upright(new BoardReader(later).Read(Draw(middlegame, white, "#F0D9B5", "#B58863"), Board).Cells));
        }
        finally { if (Directory.Exists(Path.GetDirectoryName(path))) Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public void Shuffled_pieces_teach_nothing_and_a_damaged_file_is_ignored()
    {
        var memory = new PieceMemory();
        var reader = new BoardReader(memory);
        var shuffled = TestPage.Draw(800, 600, Board, Cells.FromFen("bnrqkrnb/pppppppp/8/8/8/8/PPPPPPPP/BNRQKRNB"));
        reader.Read(shuffled, Board);
        reader.Read(shuffled, Board);
        Assert.Equal(0, memory.Count);

        var path = Path.GetTempFileName();
        File.WriteAllText(path, """[{"Pieces":"P","Traits":[[1]]},null]""");
        Assert.Equal(0, new PieceMemory(path).Count);
        File.Delete(path);
    }
}

public class WatcherTests
{
    private static readonly BrowserWindow Front = new(1, "Front"), Back = new(2, "Back");

    private static WatchUpdate Step(PageAccess front, PageAccess back, bool follow = true)
    {
        using var watcher = new BoardWatcher(() => [Front, Back], window => window == Front ? front : back) { Follow = follow };
        return watcher.Step();
    }

    [Fact]
    public void A_live_game_in_any_window_blocks_everything()
    {
        Assert.Equal(WatchState.Blocked, Step(PageAccess.LivePlay, PageAccess.Training).State);
        Assert.Equal(WatchState.Blocked, Step(PageAccess.Training, PageAccess.LivePlay).State);
        Assert.Equal(WatchState.Blocked, Step(PageAccess.Review, PageAccess.LivePlay, follow: false).State);     // even for an imported position
        Assert.Equal(WatchState.Guarding, Step(PageAccess.Training, PageAccess.Unreadable, follow: false).State);
    }

    [Fact]
    public void Unreadable_pages_are_not_looked_at()
    {
        var update = Step(PageAccess.Unreadable, PageAccess.Unreadable);
        Assert.Equal((WatchState.Searching, PageAccess.Unreadable), (update.State, update.Access));
    }
}
