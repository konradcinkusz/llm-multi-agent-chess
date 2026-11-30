using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Chess.Reporter;

/// <summary>Looks at the broadcast every <see cref="ReporterOptions.PollSeconds"/> seconds, for as long as the host runs.</summary>
public sealed class ReporterWorker(ReportPoster poster, IOptions<ReporterOptions> options, ILogger<ReporterWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        logger.LogInformation("Reporter started: issue {Issue}, repository {Repository}, every {Seconds} s{DryRun}",
            settings.Issue?.ToString() ?? "(none)", string.IsNullOrWhiteSpace(settings.Repository) ? "(of the working folder)" : settings.Repository,
            settings.PollSeconds, settings.DryRun ? ", dry run" : "");

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, settings.PollSeconds)));
        do
        {
            try
            {
                await poster.RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // The API may be down or restarting, and a timeout is not the host stopping: log it and look again at the next tick.
                logger.LogWarning(ex, "The reporter could not look at the broadcast; it tries again at the next tick");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            return await timer.WaitForNextTickAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
