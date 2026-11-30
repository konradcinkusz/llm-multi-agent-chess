namespace Chess.Api.Reports;

public static class ReportExtensions
{
    public static IHostApplicationBuilder AddReports(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<ReportOptions>().BindConfiguration("Arena:Reports");
        builder.Services.AddSingleton<ReportCommentator>();
        builder.Services.AddSingleton<GameReportService>();
        return builder;
    }

    /// <summary>
    /// Maps <c>POST /games/{id}/report</c> (relative to the <c>/api</c> group). A POST because it asks a model for commentary, so a
    /// repeated call costs again, and the resilience handler never retries a POST. 404 for an unknown game, 409 while the game is
    /// not decided yet or Stockfish has not scored its moves yet.
    /// </summary>
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/games/{id:guid}/report", async (Guid id, GameReportService reports, CancellationToken ct) =>
        {
            var outcome = await reports.BuildAsync(id, ct);
            return outcome.Status switch
            {
                ReportStatus.Ready => (IResult)TypedResults.Ok(outcome.Report),
                ReportStatus.NotFound => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Game not found",
                    detail: $"No game has the id {id}."),
                ReportStatus.NotFinished => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Game not decided",
                    detail: "The game has not ended with a result, so it has no report."),
                _ => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Analysis pending",
                    detail: "Stockfish has not scored every move yet; ask again shortly."),
            };
        });
        return endpoints;
    }
}
