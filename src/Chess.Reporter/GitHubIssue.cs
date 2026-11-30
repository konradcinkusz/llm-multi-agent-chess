using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace Chess.Reporter;

/// <summary>
/// The issue, through the GitHub CLI (<c>gh</c>) that the owner is already logged in to: the comment is posted as the owner, and
/// the reporter holds no token. The body goes in on standard input, so no file and no shell quoting is involved.
/// </summary>
public sealed class GitHubIssue(IOptions<ReporterOptions> options) : IIssueComments
{
    public async Task<IReadOnlySet<Guid>> ReportedGamesAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var repository = string.IsNullOrWhiteSpace(settings.Repository) ? "{owner}/{repo}" : settings.Repository;
        var comments = await GhAsync(["api", $"repos/{repository}/issues/{settings.Issue}/comments", "--paginate", "--jq", ".[].body"],
            stdin: null, ct);
        return ReportMarker.Parse(comments);
    }

    public async Task PostAsync(string body, CancellationToken ct)
    {
        var settings = options.Value;
        List<string> args = ["issue", "comment", settings.Issue!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "--body-file", "-"];
        if (!string.IsNullOrWhiteSpace(settings.Repository))
        {
            args.AddRange(["--repo", settings.Repository]);
        }

        await GhAsync(args, body, ct);
    }

    private static async Task<string> GhAsync(IEnumerable<string> arguments, string? stdin, CancellationToken ct)
    {
        var info = new ProcessStartInfo("gh")
        {
            RedirectStandardInput = stdin is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("The GitHub CLI (gh) could not be started.");
        if (stdin is not null)
        {
            await process.StandardInput.WriteAsync(stdin.AsMemory(), ct);
            process.StandardInput.Close();
        }

        var output = process.StandardOutput.ReadToEndAsync(ct);
        var error = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"gh exited with code {process.ExitCode}: {(await error).Trim()}");
        }

        return await output;
    }
}
