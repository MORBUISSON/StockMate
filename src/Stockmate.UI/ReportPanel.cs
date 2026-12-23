using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Stockmate.Core;
using Stockmate.Engine;

namespace Stockmate.UI;

/// <summary>Round mark of a move class, on the board, in the graph and in the tables.</summary>
public sealed class ClassBadge(MoveClass kind) : FrameworkElement
{
    private static readonly Typeface Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets"), Letters = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Dictionary<MoveClass, (string Glyph, Brush Brush)> Looks = new()
    {
        [MoveClass.Brilliant] = ("!!", Solid("#0E938A")),
        [MoveClass.Great] = ("!", Solid("#3F75B5")),
        [MoveClass.Book] = ("\uE82D", Solid("#94704F")),
        [MoveClass.Best] = ("\uE735", Solid("#3B8E3F")),
        [MoveClass.Excellent] = ("\uE8E1", Solid("#4B9A4E")),
        [MoveClass.Good] = ("\uE73E", Solid("#5F8F6B")),
        [MoveClass.Forced] = ("\uE72A", Solid("#6C7780")),
        [MoveClass.Inaccuracy] = ("?!", Solid("#B98500")),
        [MoveClass.Mistake] = ("?", Solid("#D26A1B")),
        [MoveClass.Miss] = ("\uE711", Solid("#D4574A")),
        [MoveClass.Blunder] = ("??", Solid("#C2302C")),
    };

    public static Brush Color(MoveClass kind) => Looks[kind].Brush;

    public static bool IsKey(MoveClass kind) => kind is MoveClass.Brilliant or MoveClass.Great or MoveClass.Mistake or MoveClass.Miss or MoveClass.Blunder;

    public static void Paint(DrawingContext context, MoveClass kind, Point center, double radius, double dpi)
    {
        var (glyph, brush) = Looks[kind];
        context.DrawEllipse(brush, null, center, radius, radius);
        var icon = glyph[0] >= '\uE000';
        var text = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, icon ? Icons : Letters, radius * (icon ? 1.05 : 1.3), Brushes.White, dpi);
        context.DrawText(text, new(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    protected override Size MeasureOverride(Size available) => new(18, 18);

    protected override void OnRender(DrawingContext context) => Paint(context, kind, new(9, 9), 9, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static SolidColorBrush Solid(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}

/// <summary>White's winning chances through the game. A click goes to a move.</summary>
public sealed class ReportGraph(GameReport report, int ply, Action<int> go) : FrameworkElement
{
    protected override Size MeasureOverride(Size available) => new(available.Width, 72);

    private double X(int position) => 4 + (ActualWidth - 8) * position / Math.Max(1, report.Chances.Count - 1);
    private double Y(int position) => ActualHeight * (1 - report.Chances[position] / 100);

    protected override void OnRender(DrawingContext context)
    {
        context.PushClip(new RectangleGeometry(new Rect(RenderSize), 6, 6));
        context.DrawRectangle(Brushes.DimGray, null, new Rect(RenderSize));
        var area = new StreamGeometry();
        using (var pen = area.Open())
        {
            pen.BeginFigure(new(X(0), ActualHeight), true, true);
            for (var i = 0; i < report.Chances.Count; i++) pen.LineTo(new(X(i), Y(i)), false, true);
            pen.LineTo(new(X(report.Chances.Count - 1), ActualHeight), false, false);
        }
        context.DrawGeometry(Brushes.WhiteSmoke, null, area);
        context.DrawLine(new Pen(Brushes.Gray, 1), new(0, ActualHeight / 2), new(ActualWidth, ActualHeight / 2));
        context.DrawLine(new Pen((Brush)FindResource("Accent"), 2), new(X(ply), 0), new(X(ply), ActualHeight));
        for (var i = 0; i < report.Moves.Count; i++)
            if (ClassBadge.IsKey(report.Moves[i].Class))
                context.DrawEllipse(ClassBadge.Color(report.Moves[i].Class), new Pen(Brushes.White, 1), new(X(i + 1), Math.Clamp(Y(i + 1), 5, ActualHeight - 5)), 4, 4);
        context.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) =>
        go(Math.Clamp((int)Math.Round((e.GetPosition(this).X - 4) / (ActualWidth - 8) * (report.Chances.Count - 1)), 0, report.Moves.Count));
}

/// <summary>The game report: the summary before the first move, then a comment on each move.</summary>
internal static class ReportPanel
{
    public static UIElement Create(GameReport report, GameTracker game, Action<int> go)
    {
        var panel = new StackPanel();
        var graph = new ReportGraph(report, game.Ply, go) { Margin = new(0, 10, 0, 12), Cursor = Cursors.Hand };
        AutomationProperties.SetName(graph, Texts.Get("ReportGraph"));
        ToolTipService.SetToolTip(graph, Texts.Get("ReportGraph"));
        panel.Children.Add(Table(
            [game.Headers.GetValueOrDefault("White") ?? Texts.Get("ReportWhite"), null, game.Headers.GetValueOrDefault("Black") ?? Texts.Get("ReportBlack")],
            [Score(report.White.Accuracy, true), Label("ReportAccuracy"), Score(report.Black.Accuracy, false)]));
        panel.Children.Add(graph);
        panel.Children.Add(new Border
        {
            CornerRadius = new(10), Padding = new(16, 12, 16, 12), Margin = new(0, 0, 0, 12), MinHeight = 132,
            Child = game.Ply == 0 ? Summary(report) : Comment(report.Moves[game.Ply - 1], (game.Ply == 1 ? game.StartFen : game.Moves[game.Ply - 2].FenAfter).Split(' ')[5]),
        }.With("Panel"));
        return panel;
    }

    private static StackPanel Summary(GameReport report)
    {
        var rows = Enum.GetValues<MoveClass>().Where(k => report.White.Counts.ContainsKey(k) || report.Black.Counts.ContainsKey(k)).Select(kind => new object?[]
        {
            report.White.Counts.GetValueOrDefault(kind).ToString(), Named(kind), report.Black.Counts.GetValueOrDefault(kind).ToString(),
        });
        var phases = new[] { "ReportOpening", "ReportMiddlegame", "ReportEndgame" }.Select((name, i) => new object?[] { Percent(report.White.Phases[i]), Label(name), Percent(report.Black.Phases[i]) });
        var panel = new StackPanel();
        if (report.Opening is not null) panel.Children.Add(Paragraph(report.Opening, bold: true));
        panel.Children.Add(Table([.. rows]));
        panel.Children.Add(new Separator { Margin = new(0, 6, 0, 6), Opacity = .3 });
        panel.Children.Add(Table([.. phases]));
        return panel;

        static StackPanel Named(MoveClass kind)
        {
            var text = Label("Class" + kind);
            text.Margin = new(8, 0, 0, 0);
            return new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Width = 124, Children = { new ClassBadge(kind), text } };
        }
    }

    private static StackPanel Comment(ReviewedMove move, string number)
    {
        var score = Paragraph(move.Move.San.EndsWith('#') ? "#" : move.After.Format(Texts.Culture), bold: true);
        DockPanel.SetDock(score, Dock.Right);
        var badge = new ClassBadge(move.Class) { VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 1, 10, 0) };
        var title = Paragraph($"{number}{(move.White ? "." : "…")} {move.Move.San} : {Texts.Get("Class" + move.Class).ToLower(Texts.Culture)}", bold: true);
        var panel = new StackPanel { Children = { new DockPanel { Children = { score, badge, title } } } };
        foreach (var sentence in Explain(move)) panel.Children.Add(Paragraph(sentence));
        AutomationProperties.SetLiveSetting(title, AutomationLiveSetting.Polite);
        return panel;
    }

    /// <summary>Only says what the engine has shown; no guess about the player's intentions.</summary>
    internal static IEnumerable<string> Explain(ReviewedMove move)
    {
        int? Mate(Score score) => move.White ? score.MateIn : -score.MateIn;
        yield return Texts.Get("Say" + move.Class);
        if (Mate(move.After) < 0 && Mate(move.Before) is not < 0) yield return Texts.Get("ReportAllowsMate", -Mate(move.After));
        else if (move.Hanging is { } cell) yield return Texts.Get("ReportHanging", Texts.Get("Piece" + char.ToUpperInvariant(Cells.FromFen(move.Move.FenAfter)[cell])), Cells.Name(cell));
        if (move.Best is null || move.Class is MoveClass.Book or MoveClass.Forced) yield break;
        if (Mate(move.Before) > 0 && Mate(move.After) is not > 0) yield return Texts.Get("ReportMissedMate", Mate(move.Before));
        yield return Texts.Get("ReportBetter", move.Best.San);
        if (move.Line.Count > 1) yield return Texts.Get("ReportLine", string.Join(' ', move.Line.Skip(1).Select(m => m.San)));
    }

    // ---- Small pieces of interface -------------------------------------------------------------------------------------------

    private static string Percent(double? value) => value is { } v ? v.ToString("0.0", Texts.Culture) : "–";

    private static TextBlock Label(string key) => new TextBlock { Text = Texts.Get(key), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.With("Muted");

    private static TextBlock Paragraph(string text, bool bold = false) => new()
        { Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, FontSize = bold ? 15 : 13.5, Margin = new(0, 0, 0, 5) };

    // The same look in both themes: a white and a black player.
    private static Border Score(double? accuracy, bool white) => new()
    {
        CornerRadius = new(6), Padding = new(12, 3, 12, 5), HorizontalAlignment = HorizontalAlignment.Center, BorderThickness = new(1), BorderBrush = Brushes.Gray,
        Background = white ? Brushes.WhiteSmoke : Brushes.Black,
        Child = new TextBlock { Text = Percent(accuracy), FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = white ? Brushes.Black : Brushes.White },
    };

    /// <summary>Rows of three cells: White, what is compared, Black.</summary>
    private static Grid Table(params object?[][] rows)
    {
        var grid = new Grid();
        foreach (var width in new[] { 1.0, 1.4, 1.0 }) grid.ColumnDefinitions.Add(new() { Width = new(width, GridUnitType.Star) });
        for (var row = 0; row < rows.Length; row++)
        {
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto, MinHeight = 22 });
            for (var column = 0; column < 3; column++)
            {
                if (rows[row][column] is not { } content) continue;
                var cell = content as FrameworkElement ?? new TextBlock { Text = (string)content, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                if (cell is not Border) cell.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }
        return grid;
    }

    private static T With<T>(this T element, string brush) where T : FrameworkElement
    {
        element.SetResourceReference(element is Border ? Border.BackgroundProperty : TextBlock.ForegroundProperty, brush);
        return element;
    }
}
