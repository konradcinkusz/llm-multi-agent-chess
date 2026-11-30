using Chess.Reporter;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);
// One line per request would fill the log of a process that looks at the API every 30 s for days; a failure is logged by the poster.
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
builder.Services.AddOptions<ReporterOptions>().BindConfiguration("Reporter");
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<IArenaApi, ArenaApi>((provider, client) =>
{
    var settings = provider.GetRequiredService<IOptions<ReporterOptions>>().Value;
    client.BaseAddress = new Uri(settings.ApiBaseUrl.TrimEnd('/') + "/");
    // No resilience handler on purpose: a report asks a model, so a retried POST would cost twice.
    client.Timeout = TimeSpan.FromMinutes(settings.ReportTimeoutMinutes);
});
builder.Services.AddSingleton<IIssueComments, GitHubIssue>();
builder.Services.AddSingleton<ReportPoster>();
builder.Services.AddHostedService<ReporterWorker>();

await builder.Build().RunAsync();
