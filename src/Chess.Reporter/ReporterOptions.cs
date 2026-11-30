namespace Chess.Reporter;

/// <summary>Bound from <c>Reporter</c>. The AppHost forwards the settings it has as <c>Reporter__*</c> environment variables.</summary>
public sealed class ReporterOptions
{
    /// <summary>The API the games are read from. The AppHost passes the API's own address.</summary>
    public string ApiBaseUrl { get; set; } = "http://127.0.0.1:5080";

    /// <summary>The GitHub issue the reports are commented on. Without it the reporter does nothing.</summary>
    public int? Issue { get; set; }

    /// <summary><c>owner/name</c> of the repository the issue is in. Empty: the repository of the working folder, as <c>gh</c> finds it.</summary>
    public string? Repository { get; set; }

    /// <summary>
    /// Only games that finished at or after this time are reported. Empty: the moment the reporter started, so starting it never
    /// posts the games that were played before. Set it to the start of a broadcast to report the games already played.
    /// </summary>
    public DateTimeOffset? Since { get; set; }

    /// <summary>Seconds between two looks at the broadcast.</summary>
    public int PollSeconds { get; set; } = 30;

    /// <summary>Minutes a request for one report may take: the API asks a model for the commentary.</summary>
    public int ReportTimeoutMinutes { get; set; } = 5;

    /// <summary>How many times a report that fails is tried before the game is given up on.</summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>Write the report to the log and post nothing.</summary>
    public bool DryRun { get; set; }
}
