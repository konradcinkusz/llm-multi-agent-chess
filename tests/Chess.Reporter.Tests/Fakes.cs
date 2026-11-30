using Chess.Reporter;

namespace Chess.Reporter.Tests;

internal sealed class FakeApi : IArenaApi
{
    public Dictionary<Guid, GameInfo> Games { get; } = [];
    public Dictionary<Guid, string> Reports { get; } = [];
    public HashSet<Guid> NotReady { get; } = [];
    public Dictionary<Guid, int> ReportRequests { get; } = [];
    public bool FailReports { get; set; }
    public int Calls { get; private set; }

    public void Add(Guid id, GameInfo game, string markdown)
    {
        Games[id] = game;
        Reports[id] = markdown;
    }

    public Task<IReadOnlyList<Guid>> BroadcastGameIdsAsync(DateTimeOffset since, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<Guid>>(Games.Keys.ToList());
    }

    public Task<GameInfo?> GetGameAsync(Guid gameId, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(Games.GetValueOrDefault(gameId));
    }

    public Task<ReportAnswer> RequestReportAsync(Guid gameId, CancellationToken ct)
    {
        Calls++;
        ReportRequests[gameId] = ReportRequests.GetValueOrDefault(gameId) + 1;
        if (FailReports)
        {
            throw new HttpRequestException("the API is down");
        }

        return Task.FromResult(NotReady.Contains(gameId)
            ? new ReportAnswer(null, "Stockfish has not scored every move yet")
            : new ReportAnswer(Reports[gameId], ""));
    }
}

internal sealed class FakeIssue : IIssueComments
{
    public HashSet<Guid> Reported { get; } = [];
    public List<string> Posted { get; } = [];
    public bool FailPosts { get; set; }
    public int PostAttempts { get; private set; }

    public Task<IReadOnlySet<Guid>> ReportedGamesAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(Reported.ToHashSet());

    public Task PostAsync(string body, CancellationToken ct)
    {
        PostAttempts++;
        if (FailPosts)
        {
            throw new InvalidOperationException("gh exited with code 1");
        }

        Posted.Add(body);
        return Task.CompletedTask;
    }
}
