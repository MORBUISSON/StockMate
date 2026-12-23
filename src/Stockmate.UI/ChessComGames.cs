using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Stockmate.UI;

public enum GameResult { Won, Lost, Drawn }

public sealed record FinishedGame(string Opponent, int Rating, GameResult Result, bool PlayedWhite, string TimeClass, DateTime End, string Pgn);

/// <summary>
/// Finished games of a player, from Chess.com's public data service: no password, no account, and games in progress are not listed there.
/// The only part of Stockmate that uses the Internet, and only when the user asks for it.
/// </summary>
public sealed partial class ChessComGames(HttpMessageHandler? handler = null)
{
    private const string Service = "https://api.chess.com/pub/player/";
    private const int Enough = 40, MostMonths = 6;

    private readonly HttpClient _http = Prepare(new HttpClient(handler ?? new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }));

    private static HttpClient Prepare(HttpClient http)
    {
        http.Timeout = TimeSpan.FromSeconds(20);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Stockmate");
        return http;
    }

    public static bool IsName(string name) => Name().IsMatch(name);

    /// <returns>The latest games, newest first; null when the player does not exist.</returns>
    /// <exception cref="HttpRequestException">The service cannot be reached or refuses to answer.</exception>
    public async Task<List<FinishedGame>?> LatestAsync(string player, CancellationToken cancel = default)
    {
        if (!IsName(player)) return null;
        using var index = await GetAsync($"{Service}{player.ToLowerInvariant()}/games/archives", cancel);
        if (index is null) return null;
        var games = new List<FinishedGame>();
        foreach (var month in index.RootElement.GetProperty("archives").EnumerateArray().Reverse().Take(MostMonths))
        {
            if (games.Count >= Enough) break;
            if (month.GetString() is not { } address || !address.StartsWith(Service)) continue;
            using var page = await GetAsync(address, cancel);
            if (page is null) continue;
            games.AddRange(page.RootElement.GetProperty("games").EnumerateArray().Select(g => Read(g, player)).OfType<FinishedGame>().OrderByDescending(g => g.End));
        }
        return [.. games.Take(Enough)];
    }

    // Variants (Chess960, bughouse...) and games without moves cannot be reviewed.
    private static FinishedGame? Read(JsonElement game, string player)
    {
        if (game.GetProperty("rules").GetString() != "chess" || !game.TryGetProperty("pgn", out var pgn) || !FirstMove().IsMatch(pgn.GetString()!)) return null;
        var (white, black) = (game.GetProperty("white"), game.GetProperty("black"));
        var isWhite = string.Equals(white.GetProperty("username").GetString(), player, StringComparison.OrdinalIgnoreCase);
        var (mine, other) = isWhite ? (white, black) : (black, white);
        bool Won(JsonElement side) => side.GetProperty("result").GetString() == "win";
        return new(other.GetProperty("username").GetString()!, other.GetProperty("rating").GetInt32(), Won(mine) ? GameResult.Won : Won(other) ? GameResult.Lost : GameResult.Drawn,
            isWhite, game.GetProperty("time_class").GetString()!, DateTimeOffset.FromUnixTimeSeconds(game.GetProperty("end_time").GetInt64()).LocalDateTime, pgn.GetString()!);
    }

    private async Task<JsonDocument?> GetAsync(string address, CancellationToken cancel)
    {
        try
        {
            using var answer = await _http.GetAsync(address, cancel);
            if (answer.StatusCode == HttpStatusCode.NotFound) return null;
            answer.EnsureSuccessStatusCode();
            return await JsonDocument.ParseAsync(await answer.Content.ReadAsStreamAsync(cancel), cancellationToken: cancel);
        }
        catch (JsonException e) { throw new HttpRequestException(e.Message, e); }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested) { throw new HttpRequestException(e.Message, e); }      // too slow
    }

    [GeneratedRegex(@"^\d+\.", RegexOptions.Multiline)] private static partial Regex FirstMove();
    [GeneratedRegex(@"^[A-Za-z0-9_-]{2,40}$")] private static partial Regex Name();
}
