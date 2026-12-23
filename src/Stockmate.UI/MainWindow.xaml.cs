using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Stockmate.BoardDetection;
using Stockmate.Core;
using Stockmate.Engine;
using Stockmate.Overlay;
using Stockmate.Settings;

namespace Stockmate.UI;

public partial class MainWindow : Window
{
    private readonly Session _session;
    private readonly BoardOverlay _overlay = new();
    private readonly Shortcuts _shortcuts;
    private readonly ChessComGames _chessCom = new();
    private bool _overlayHidden, _closed;
    private string? _notice;                 // one-off message, replaced by the normal state at the next user action
    private char[]? _correction;             // pieces being corrected by hand, null outside of the correction
    private char _brush = 'P';
    private int _selected = -1;
    private string? _movesShown;
    private bool _reportAfterImport;
    private int _displayedSettings;          // changes with the language and the theme: the report must be drawn again
    private (GameReport?, int, int) _reportShown;

    public MainWindow(AppSettings settings)
    {
        InitializeComponent();
        (Width, Height) = (Math.Min(Width, SystemParameters.WorkArea.Width), Math.Min(Height, SystemParameters.WorkArea.Height));
        _session = new Session(settings, action => Dispatcher.BeginInvoke(action));
        _session.Changed += Display;
        _overlay.Edited += OnPlaced;
        Board.CellClicked += OnCell;
        _shortcuts = new Shortcuts(this);
        foreach (var piece in "KQRBNPkqrbnp.") Palette.Children.Add(PaletteButton(piece));
        RegisterShortcuts();
        Display();
    }

    private AppSettings Settings => _session.Settings;

    private OverlayStyle ArrowStyle => new((Color)ColorConverter.ConvertFromString(Settings.ArrowColor), Settings.ArrowThickness / 100.0,
        Settings.ArrowOpacity / 100.0, Settings.ArrowHead / 100.0, (Color)ColorConverter.ConvertFromString(Settings.SquareColor));

    // ---- Display -------------------------------------------------------------------------------------------------

    private void Display()
    {
        if (_closed) return;
        var (game, best) = (_session.Game, _session.Best);
        if (best is not null && best.Fen != game.Fen) best = null;

        StatusText.Text = Texts.Get(_session.InReport && !_session.Halted ? _session.Report is null ? "ReportRunning" : "ReportReady" : _session.Halted || !_session.Active ? _session.HasRun ? "Stopped" : "Ready" : "Active");
        StatusLight.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, _session.Halted ? "Warning" : _session.Active || _session.InReport ? "Accent" : "Muted");
        Detail.Text = _notice ?? Describe();
        TrainingMode.IsChecked = !_session.Review;
        ReviewMode.IsChecked = _session.Review;

        BestMove.Text = best?.Move.San ?? "–";
        ConfidenceText.Text = best is null ? "–" : string.Format(Texts.Culture, Texts.Culture.Name.StartsWith("fr") ? "{0} %" : "{0}%", best.Confidence);
        Animate(ConfidenceBar, (best?.Confidence ?? 0) / 100.0 * ((FrameworkElement)ConfidenceBar.Parent).ActualWidth);
        Evaluation.Text = best?.Score.Format(Texts.Culture) ?? "–";
        Depth.Text = best?.Depth.ToString() ?? "–";
        Elapsed.Text = best is null ? "–" : best.Elapsed.TotalSeconds.ToString("0.0", Texts.Culture) + " s";
        EngineText.Text = Texts.Get("Engine" + _session.Engine);

        AnalysisButton.Content = Texts.Get(_session.Active ? "Stop" : "Start");
        OverlayButton.Content = Texts.Get(_overlayHidden ? "ShowOverlay" : "HideOverlay");
        TurnText.Text = Texts.Get(game.WhiteToMove ? "WhiteToMove" : "BlackToMove");
        TurnDisc.Fill = game.WhiteToMove ? Brushes.White : Brushes.Black;
        Navigation.IsEnabled = !_session.FromScreen;
        ShowMoves();
        ShowReport();

        // One arrow at most, and only for the position that is really on screen.
        var judged = game.Ply > 0 ? _session.Report?.Moves[game.Ply - 1] : null;
        var better = judged is { Best: { } move, Class: MoveClass.Good or MoveClass.Inaccuracy or MoveClass.Mistake or MoveClass.Miss or MoveClass.Blunder } ? move : null;
        var arrow = better is not null ? (better.From, better.To, "", ArrowStyle) : best is null ? ((int, int, string, OverlayStyle)?)null : (best.Move.From, best.Move.To, ConfidenceText.Text, ArrowStyle);
        var invalid = _session.FromScreen && _session.Screen?.State == WatchState.Following && !game.MatchesScreen;
        if (_correction is not null) Board.Display(new string(_correction), game.WhiteAtBottom, null, null);
        else Board.Display(invalid && game.SeenCells is { } seen ? seen : Cells.FromFen(game.Fen), game.WhiteAtBottom, invalid ? null : game.LastMove, arrow, judged?.Class);

        if (_session is { FromScreen: true, Screen: { State: WatchState.Following, Visible: true, Window: { } window } screen } && best is not null && !_overlayHidden)
        {
            _overlay.Attach(window.Handle, screen.Board);
            _overlay.Point(best.Move.From, best.Move.To, game.WhiteAtBottom, ConfidenceText.Text, ArrowStyle);
        }
        else _overlay.Clear();
    }

    private void ShowReport()
    {
        var (report, game) = (_session.Report, _session.Game);
        var normal = _session.InReport ? Visibility.Collapsed : Visibility.Visible;
        (BestPanel.Visibility, Actions.Visibility) = (normal, normal);
        ReportHost.Visibility = ReportActions.Visibility = _session.InReport ? Visibility.Visible : Visibility.Collapsed;
        Turn.IsEnabled = CorrectButton.IsEnabled = !_session.InReport;             // they would replace the game being reviewed
        KeyMomentButton.IsEnabled = report is not null && NextKeyMoment() is not null;
        ReportWait.Visibility = _session.InReport && report is null && !_session.Halted ? Visibility.Visible : Visibility.Collapsed;
        ReportBar.Value = _session.ReportProgress;
        ReportPercent.Text = _session.ReportProgress.ToString("P0", Texts.Culture);
        // Nearly every position uses all its time. Rounded up to 5 seconds.
        ReportWaitText.Text = Texts.Get("ReportWait", Math.Ceiling((1 - _session.ReportProgress) * (game.Moves.Count + 1) * GameReviewer.Effort.Time!.Value.TotalSeconds / 5) * 5);
        SideContent.MinHeight = report is not null && game.Ply == 0 ? 780 : 690;    // the summary is the tallest thing shown there
        if (report is null) ReportHost.Content = null;
        else if (ReportHost.Content is null || _reportShown != (report, game.Ply, _displayedSettings))
            ReportHost.Content = ReportPanel.Create(report, game, ply => Act(() => _session.Do(g => g.GoTo(ply))));
        _reportShown = (report, game.Ply, _displayedSettings);
    }

    private int? NextKeyMoment() => _session.Report is { } report && Enumerable.Range(_session.Game.Ply + 1, report.Moves.Count - _session.Game.Ply)
        .FirstOrDefault(ply => ClassBadge.IsKey(report.Moves[ply - 1].Class)) is > 0 and var next ? next : null;

    private string Describe()
    {
        if (_session.Engine == EngineState.Failed) return Texts.Get("EngineError", _session.EngineError);
        if (_session.Halted) return Texts.Get("Live");
        if (_session.FromScreen)
        {
            if (!_session.Watching) return Texts.Get("Hint");
            if (_session.Screen is not { State: WatchState.Following } screen) return Texts.Get(_session.Screen?.Access == PageAccess.Unreadable ? "Unreadable" : "Searching");
            if (screen.Reading is not null && !_session.Game.MatchesScreen) return Texts.Get("Invalid");
            if (Ending() is { } over) return over;
            if (!screen.Visible) return Texts.Get("Covered");
            return Texts.Get(screen.Access == PageAccess.Review ? "FollowedReview" : "Followed", screen.Window!.Browser);
        }
        if (Ending() is { } end) return end;
        var headers = _session.Game.Headers;
        return headers.TryGetValue("White", out var white) && headers.TryGetValue("Black", out var black) ? $"{white} – {black}" : Texts.Get("Imported");
    }

    private string? Ending() => _session.Game.Status is var status and not (GameStatus.Ongoing or GameStatus.Check) ? Texts.Get(status.ToString()) : null;

    private void ShowMoves()
    {
        var game = _session.Game;
        var report = _session.Report;
        var state = $"{report is not null}|{game.StartFen}|{game.Ply}|{string.Join(' ', game.Moves.Select(m => m.Uci))}";
        if (state == _movesShown) return;
        _movesShown = state;
        Moves.Inlines.Clear();
        var fields = game.StartFen.Split(' ');
        var (number, white) = (int.Parse(fields[5]), fields[1] == "w");
        for (var i = 0; i < game.Moves.Count; i++, white = !white)
        {
            if (white || i == 0) Moves.Inlines.Add(new Run($"{number}{(white ? "." : "…")} ") { Foreground = (Brush)FindResource("Muted") });
            if (!white) number++;
            var ply = i + 1;
            var move = new Hyperlink(new Run(game.Moves[i].San)) { TextDecorations = null, Focusable = false, FontWeight = ply == game.Ply ? FontWeights.Bold : FontWeights.Normal };
            move.SetResourceReference(TextElement.ForegroundProperty, ply == game.Ply ? "Accent" : "Ink");
            move.Click += (_, _) => { if (!_session.FromScreen) Act(() => _session.Do(g => g.GoTo(ply))); };
            Moves.Inlines.Add(move);
            if (report?.Moves[i].Class is { } kind and not (MoveClass.Best or MoveClass.Excellent or MoveClass.Good or MoveClass.Book or MoveClass.Forced))
                Moves.Inlines.Add(new InlineUIContainer(new ClassBadge(kind) { LayoutTransform = new ScaleTransform(.8, .8), Margin = new(3, 0, 0, -3) }));
            Moves.Inlines.Add(new Run("  "));
        }
        if (game.Ply == game.Moves.Count) MovesScroll.ScrollToEnd();
    }

    private static void Animate(FrameworkElement bar, double width) =>
        bar.BeginAnimation(WidthProperty, new DoubleAnimation(width, TimeSpan.FromMilliseconds(180)) { EasingFunction = new QuadraticEase() });

    /// <summary>Every user action clears the previous one-off message.</summary>
    private void Act(Action action)
    {
        _notice = null;
        action();
        Display();
    }

    private void Notify(string message)
    {
        _notice = message;
        Display();
    }

    // ---- Main actions --------------------------------------------------------------------------------------------

    private void OnAnalysis(object sender, RoutedEventArgs e) => ToggleAnalysis();
    private void OnOverlay(object sender, RoutedEventArgs e) => ToggleOverlay();
    private void OnSearch(object sender, RoutedEventArgs e) => Search();

    private void ToggleAnalysis() => Act(() => { if (_session.Active) _session.Stop(); else _session.Activate(); });
    private void ToggleOverlay() => Act(() => _overlayHidden = !_overlayHidden);
    private void Search() => Act(() => _session.Search());

    // Also raised when the display itself moves the selector: nothing to do then, it already shows the current mode.
    private void OnTraining(object sender, RoutedEventArgs e)
    {
        if (_session?.Review == true) Search();
    }

    private void OnReview(object sender, RoutedEventArgs e)
    {
        if (_session.Review) return;
        _reportAfterImport = false;
        OpenImport("Pgn");
        Dispatcher.BeginInvoke(Display);                     // the mode only changes once a game has been imported
    }

    private void OnNavigate(object sender, RoutedEventArgs e) => Navigate((string)((Button)sender).Tag);

    private void Navigate(string where)
    {
        var game = _session.Game;
        var ply = where switch { "First" => 0, "Previous" => game.Ply - 1, "Next" => game.Ply + 1, "Key" => NextKeyMoment() ?? game.Ply, _ => game.Moves.Count };
        if (!_session.FromScreen) Act(() => _session.Do(g => g.GoTo(ply)));
    }

    private void OnTurn(object sender, RoutedEventArgs e) => Act(() => ShowError(_session.Do(g => g.SetTurn(!g.WhiteToMove))));
    private void OnFlip(object sender, RoutedEventArgs e) => Act(() => _session.Do(g => g.Flip()));

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText((string)((Button)sender).Tag == "Fen" ? _session.Game.Fen : _session.Game.ToPgn()); }
        catch (System.Runtime.InteropServices.COMException error) { Notify(error.Message); }      // clipboard held by another application
    }

    private void ShowError(FenError error)
    {
        if (error != FenError.None) _notice = Texts.Get(error.ToString());
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (ImportLayer.IsVisible)
        {
            if (e.Key == Key.Escape) Close(ImportLayer);
            return;
        }
        if (GamesLayer.IsVisible)
        {
            if (e.Key == Key.Escape) Close(GamesLayer);
            return;
        }
        if (PromotionLayer.IsVisible && e.Key == Key.Escape) Close(PromotionLayer);
        else if (SettingsHost.IsVisible)
        {
            if (e.Key == Key.Escape && e.OriginalSource is not TextBox) CloseSettings();
        }
        else if (_correction is null && e.Key is Key.Left or Key.Right) Navigate(e.Key == Key.Left ? "Previous" : "Next");
    }

    private static void Close(UIElement layer) => layer.Visibility = Visibility.Collapsed;

    // ---- Import --------------------------------------------------------------------------------------------------

    private void OnImport(object sender, RoutedEventArgs e)
    {
        _reportAfterImport = false;
        OpenImport((string)((Button)sender).Tag);
    }

    private void OnReport(object sender, RoutedEventArgs e)
    {
        ShownGameButton.Visibility = _session.Game.Moves.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (PlayerName.Text == "") PlayerName.Text = Settings.ChessComName;
        GamesLayer.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => PlayerName.Focus());
    }

    private void OnGamesClosed(object sender, RoutedEventArgs e) => Close(GamesLayer);

    private void OnShownGame(object sender, RoutedEventArgs e)
    {
        Close(GamesLayer);
        Act(() => _session.OpenReport());
    }

    private void OnPasteGame(object sender, RoutedEventArgs e)
    {
        Close(GamesLayer);
        _reportAfterImport = true;
        OpenImport("Pgn");
    }

    private void OnPlayerKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && GamesButton.IsEnabled) OnGames(sender, e);
    }

    private async void OnGames(object sender, RoutedEventArgs e)
    {
        var name = PlayerName.Text.Trim();
        GamesButton.IsEnabled = false;
        GamesMessage.Text = Texts.Get("GamesLoading");
        GamesList.Children.Clear();
        try
        {
            var games = await _chessCom.LatestAsync(name);
            GamesMessage.Text = games is null ? Texts.Get("GamesNoPlayer") : games.Count == 0 ? Texts.Get("GamesNone") : "";
            foreach (var game in games ?? []) GamesList.Children.Add(GameButton(game));
            if (games is not null && Settings.ChessComName != name)
            {
                Settings.ChessComName = name;
                try { Settings.Save(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* the name will have to be typed again */ }
            }
        }
        catch (Exception error) { GamesMessage.Text = Texts.Get("GamesError", error.Message); }      // whatever it is: the list must not stay on "Loading"
        GamesButton.IsEnabled = true;
    }

    private Button GameButton(FinishedGame game)
    {
        var kind = Application.Current.TryFindResource("Games" + game.TimeClass) as string ?? game.TimeClass;
        var button = new Button
        {
            Style = (Style)FindResource("Action"),
            Content = Texts.Get("GamesItem", Texts.Get("Games" + game.Result), game.Opponent, game.Rating, kind, game.End.ToString("g", Texts.Culture)),
        };
        button.Click += (_, _) => Act(() =>
        {
            GamesMessage.Text = _session.OpenFinishedGame(game.Pgn, game.PlayedWhite) ? "" : Texts.Get("GamesUnreadable");
            if (GamesMessage.Text != "") return;
            Close(GamesLayer);
            CancelCorrection();
        });
        return button;
    }

    private void OnReportClosed(object sender, RoutedEventArgs e) => Act(_session.CloseReport);

    private void OpenImport(string kind)
    {
        ImportTitle.Text = Texts.Get("Import" + kind);
        ImportHint.Text = Texts.Get(kind + "Hint");
        (ImportText.Text, ImportError.Text) = ("", "");
        ImportText.Height = kind == "Fen" ? 60 : 220;
        ImportLayer.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => ImportText.Focus());
    }

    private void OnImportCancelled(object sender, RoutedEventArgs e) => Close(ImportLayer);

    private void OnImportDone(object sender, RoutedEventArgs e)
    {
        var error = _session.Import(ImportText.Text.Trim());
        ImportError.Text = error == FenError.None ? "" : Texts.Get(error.ToString());
        if (error != FenError.None) return;
        Close(ImportLayer);
        CancelCorrection();
        Act(() => { if (_reportAfterImport) _session.OpenReport(); });
    }

    // ---- Board: moves and correction -----------------------------------------------------------------------------

    private void OnCell(int cell)
    {
        if (_correction is not null)
        {
            _correction[cell] = _correction[cell] == _brush ? '.' : _brush;
            Display();
            return;
        }
        if (_session.FromScreen || _session.InReport) return;    // the real board is in the browser: moves are played there
        var moves = Rules.LegalMoves(_session.Game.Fen).ToList();
        var chosen = moves.Where(m => m.From == _selected && m.To == cell).ToList();
        _selected = chosen.Count == 0 && cell != _selected && moves.Any(m => m.From == cell) ? cell : -1;
        Board.Select(_selected, [.. moves.Where(m => m.From == _selected).Select(m => m.To)]);
        if (chosen.Count == 1) Play(chosen[0].Uci);
        else if (chosen.Count > 1) AskPromotion(chosen);
    }

    private void Play(string uci) => Act(() => _session.Do(g => g.Play(uci)));

    private void AskPromotion(List<LegalMove> moves)
    {
        PromotionChoices.Children.Clear();
        foreach (var move in moves.OrderBy(m => "qrbn".IndexOf(m.Uci[4])))
        {
            var piece = _session.Game.WhiteToMove ? char.ToUpperInvariant(move.Uci[4]) : move.Uci[4];
            var button = new Button { Content = new Image { Source = BoardView.Piece(piece), Width = 52 }, Height = 64, Padding = new(6, 0, 6, 0), Margin = new(4, 0, 4, 0) };
            System.Windows.Automation.AutomationProperties.SetName(button, move.San);
            button.Click += (_, _) => { Close(PromotionLayer); Play(move.Uci); };
            PromotionChoices.Children.Add(button);
        }
        PromotionLayer.Visibility = Visibility.Visible;
    }

    private RadioButton PaletteButton(char piece)
    {
        var button = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "Palette", IsChecked = piece == _brush };
        if (piece == '.') button.SetResourceReference(ToolTipProperty, "Eraser");
        button.Content = piece == '.' ? new TextBlock { Text = "\uE75C", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 16, Margin = new(-7, 1, -7, 1) }
            : new Image { Source = BoardView.Piece(piece), Width = 22, Height = 22, Margin = new(-9, -2, -9, -2) };
        System.Windows.Automation.AutomationProperties.SetName(button, piece == '.' ? Texts.Get("Eraser") : piece.ToString());
        button.Checked += (_, _) => _brush = piece;
        return button;
    }

    private void OnCorrect(object sender, RoutedEventArgs e) => Act(() =>
    {
        var game = _session.Game;
        _correction = (_session.FromScreen && !game.MatchesScreen && game.SeenCells is { } seen ? seen : Cells.FromFen(game.Fen)).ToCharArray();
        ShowCorrection();
    });

    private void OnCorrectionDone(object sender, RoutedEventArgs e)
    {
        var cells = new string(_correction);
        var error = _session.Do(g => g.Load($"{Cells.ToPlacement(cells)} {(g.WhiteToMove ? "w" : "b")} {(Rules.PossibleCastling(cells) is { Length: > 0 } castling ? castling : "-")} - 0 1"));
        if (error == FenError.None) CancelCorrection();
        Act(() => ShowError(error));
    }

    private void OnCorrectionCancelled(object sender, RoutedEventArgs e) => Act(CancelCorrection);

    private void CancelCorrection()
    {
        _correction = null;
        ShowCorrection();
    }

    private void ShowCorrection()
    {
        _selected = -1;
        Board.Select(-1, []);
        CorrectionBar.Visibility = _correction is null ? Visibility.Collapsed : Visibility.Visible;
        NavigationBar.Visibility = _correction is null ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- Overlay placed by hand ----------------------------------------------------------------------------------

    private void OnPlace(object sender, RoutedEventArgs e)
    {
        var area = _session.Screen is { State: WatchState.Following, Window: { } window } screen
            ? screen.Board with { X = window.Origin.X + screen.Board.X, Y = window.Origin.Y + screen.Board.Y }
            : BrowserWindow.FindAll().FirstOrDefault() is { } first ? new BoardRect(first.Origin.X + 120, first.Origin.Y + 140, 560) : new BoardRect(200, 160, 560);
        WindowState = WindowState.Minimized;                 // out of the way of the browser
        _overlay.Edit(area, Texts.Get("PlaceHelp"));
    }

    private void OnPlaced(BoardRect? placed)
    {
        WindowState = WindowState.Normal;
        Activate();
        if (placed is not { } area) return;
        var (x, y) = (area.X + area.Size / 2, area.Y + area.Size / 2);
        var window = BrowserWindow.FindAll().FirstOrDefault(w => w.Contains(x, y));
        if (window is null) Notify(Texts.Get("NoBrowser"));
        else Act(() => _session.Search(window, area with { X = area.X - window.Origin.X, Y = area.Y - window.Origin.Y }));
    }

    // ---- Settings ------------------------------------------------------------------------------------------------

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        SettingsHost.Content = new SettingsPage(Settings, Apply, Reset, () => OnSettings(sender, e), CloseSettings);
        SettingsHost.Visibility = Visibility.Visible;
        Main.Visibility = Visibility.Collapsed;
    }

    private void CloseSettings()
    {
        SettingsHost.Visibility = Visibility.Collapsed;
        SettingsHost.Content = null;
        Main.Visibility = Visibility.Visible;
        Display();
    }

    private void Reset()
    {
        _session.Settings = new AppSettings { Language = Settings.Language };
        Apply();
        OnSettings(this, new());
    }

    private void Apply()
    {
        _notice = null;
        App.UseTheme(Settings.DarkTheme);
        Texts.Use(Settings.Language);
        RegisterShortcuts();
        try
        {
            Settings.Save();
            AppSettings.RegisterStartup(Settings.StartWithWindows, Environment.ProcessPath!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _notice = e.Message; }
        _movesShown = null;
        _displayedSettings++;
        _session.Apply();
    }

    private void RegisterShortcuts()
    {
        var taken = _shortcuts.Register((Settings.AnalysisShortcut, ToggleAnalysis), (Settings.OverlayShortcut, ToggleOverlay), (Settings.SearchShortcut, Search));
        if (taken.Count > 0) _notice = Texts.Get("ShortcutTaken", string.Join(", ", taken));
    }

    protected override async void OnClosed(EventArgs e)
    {
        _closed = true;
        base.OnClosed(e);
        _shortcuts.Dispose();
        _overlay.Close();
        await _session.DisposeAsync();
        Application.Current.Shutdown();
    }
}
