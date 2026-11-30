using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Chess.Reporter;

/// <summary>
/// The API over HTTP. Its own reading of the JSON, field by field: the reporter references no other project, so a contract it does
/// not read can change without touching it.
/// </summary>
public sealed class ArenaApi(HttpClient http) : IArenaApi
{
    public async Task<IReadOnlyList<Guid>> BroadcastGameIdsAsync(DateTimeOffset since, CancellationToken ct)
    {
        using var schedules = await http.GetFromJsonAsync<JsonDocument>("api/broadcast/schedules", ct)
            ?? throw new InvalidOperationException("The API returned no schedule list.");
        var ids = new List<Guid>();
        foreach (var schedule in schedules.RootElement.EnumerateArray())
        {
            if (schedule.GetProperty("endsAt").GetDateTimeOffset() < since)
            {
                continue;
            }

            var id = schedule.GetProperty("id").GetGuid();
            using var detail = await http.GetFromJsonAsync<JsonDocument>($"api/broadcast/schedules/{id}", ct)
                ?? throw new InvalidOperationException($"The API returned no schedule {id}.");
            foreach (var slot in detail.RootElement.GetProperty("slots").EnumerateArray())
            {
                if (slot.GetProperty("state").GetString() == "finished"
                    && slot.TryGetProperty("gameId", out var gameId) && gameId.ValueKind == JsonValueKind.String)
                {
                    ids.Add(gameId.GetGuid());
                }
            }
        }

        return ids;
    }

    public async Task<GameInfo?> GetGameAsync(Guid gameId, CancellationToken ct)
    {
        using var response = await http.GetAsync($"api/games/{gameId}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        using var game = await response.Content.ReadFromJsonAsync<JsonDocument>(ct)
            ?? throw new InvalidOperationException($"The API returned no game {gameId}.");
        var summary = game.RootElement.GetProperty("summary");
        return new GameInfo(
            summary.GetProperty("state").GetString() ?? "",
            summary.GetProperty("result").GetString() ?? "*",
            summary.TryGetProperty("termination", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null,
            summary.TryGetProperty("finishedAt", out var f) && f.ValueKind == JsonValueKind.String ? f.GetDateTimeOffset() : null);
    }

    public async Task<ReportAnswer> RequestReportAsync(Guid gameId, CancellationToken ct)
    {
        using var response = await http.PostAsync($"api/games/{gameId}/report", content: null, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            // Not decided, or Stockfish has not scored every move yet: the API says which in the problem's detail.
            using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(ct);
            var detail = problem is not null && problem.RootElement.TryGetProperty("detail", out var d) ? d.GetString() : null;
            return new ReportAnswer(null, detail ?? "The API answered 409.");
        }

        response.EnsureSuccessStatusCode();
        using var report = await response.Content.ReadFromJsonAsync<JsonDocument>(ct)
            ?? throw new InvalidOperationException($"The API returned no report for game {gameId}.");
        return new ReportAnswer(report.RootElement.GetProperty("markdown").GetString(), "");
    }
}
