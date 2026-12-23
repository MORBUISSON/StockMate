using System.Globalization;
using System.Text.Json;
using Microsoft.Win32;

namespace Stockmate.Settings;

/// <summary>User preferences, kept as JSON in %AppData%\Stockmate. The description of the piece sets met is kept next to it.</summary>
public sealed class AppSettings
{
    public static string DefaultPath { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Stockmate", "settings.json");

    public static string PieceMemoryPath { get; } = Path.Combine(Path.GetDirectoryName(DefaultPath)!, "pieces.json");

    // Engine
    public int MaxDepth { get; set; } = 24;
    public int AnalysisSeconds { get; set; } = 10;
    public int Threads { get; set; } = Math.Clamp(Environment.ProcessorCount / 4, 1, 8);
    public int HashMb { get; set; } = 256;
    /// <summary>Empty for the Stockfish delivered with the application.</summary>
    public string EnginePath { get; set; } = "";

    // Display; sizes are percentages of a square
    public string ArrowColor { get; set; } = "#2ECC71";
    public int ArrowThickness { get; set; } = 17;
    public int ArrowOpacity { get; set; } = 80;
    public int ArrowHead { get; set; } = 40;
    public string SquareColor { get; set; } = "#2ECC71";
    public int RefreshMilliseconds { get; set; } = 150;

    /// <summary>Public Chess.com name, only used to list finished games when the user asks for it.</summary>
    public string ChessComName { get; set; } = "";

    // Interface
    public bool DarkTheme { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public string Language { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en";
    public string AnalysisShortcut { get; set; } = "Ctrl+Alt+A";
    public string OverlayShortcut { get; set; } = "Ctrl+Alt+O";
    public string SearchShortcut { get; set; } = "Ctrl+Alt+D";

    /// <summary>A missing or damaged file gives the default settings; values out of range are brought back into it.</summary>
    public static AppSettings Load(string? path = null)
    {
        AppSettings settings;
        try { settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path ?? DefaultPath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { settings = new(); }
        settings.Clamp();
        return settings;
    }

    public void Save(string? path = null)
    {
        Clamp();
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Written aside, then swapped, so that a crash cannot leave half a file.
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(path + ".new", path, true);
    }

    private void Clamp()
    {
        var fresh = new AppSettings();
        MaxDepth = Math.Clamp(MaxDepth, 1, 60);
        AnalysisSeconds = Math.Clamp(AnalysisSeconds, 1, 600);
        Threads = Math.Clamp(Threads, 1, Environment.ProcessorCount);
        HashMb = Math.Clamp(HashMb, 16, 8192);
        ArrowThickness = Math.Clamp(ArrowThickness, 5, 40);
        ArrowOpacity = Math.Clamp(ArrowOpacity, 20, 100);
        ArrowHead = Math.Clamp(ArrowHead, 20, 80);
        RefreshMilliseconds = Math.Clamp(RefreshMilliseconds, 50, 1000);
        if (Language is not ("fr" or "en")) Language = "en";
        EnginePath ??= "";
        ChessComName ??= "";
        ArrowColor = IsColor(ArrowColor) ? ArrowColor : fresh.ArrowColor;
        SquareColor = IsColor(SquareColor) ? SquareColor : fresh.SquareColor;
        AnalysisShortcut ??= fresh.AnalysisShortcut;
        OverlayShortcut ??= fresh.OverlayShortcut;
        SearchShortcut ??= fresh.SearchShortcut;
    }

    public static bool IsColor(string? text) => text is { Length: 7 } && text[0] == '#' && text.Skip(1).All(char.IsAsciiHexDigit);

    /// <summary>Per-user registration, visible and reversible in the Windows startup settings.</summary>
    public static void RegisterStartup(bool enabled, string executable)
    {
        using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enabled) run.SetValue("Stockmate", $"\"{executable}\" --minimized");
        else run.DeleteValue("Stockmate", false);
    }
}
