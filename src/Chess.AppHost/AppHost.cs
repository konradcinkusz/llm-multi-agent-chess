using Aspire.Hosting.ApplicationModel;
using Chess.AppHost;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

// The fake profile (launchSettings "fake", or ARENA_FAKE=1) needs no Docker: the API runs the fake
// LLM gateway on the InMemory provider and no Postgres is started. E2E tests use it too.
var fake = builder.Configuration["ARENA_FAKE"] is "1" or "true";

var api = builder.AddDotnetProject("api", "../Chess.Api/Chess.Api.csproj")
    .WithHttpEndpoint(port: 5080, targetPort: 5080, name: "http", isProxied: false)
    .WithHttpHealthCheck("/health");

// Custom models (Arena:CustomModels, 03 §12.1): the plain fields are forwarded as environment variables; each API key is a
// secret parameter (Parameters:custom-model-<id>-key, user secrets), never a value written to a file or a log.
foreach (var setting in CustomModelSettings.Fields(builder.Configuration))
{
    api.WithEnvironment(setting.Name, setting.Value);
}

foreach (var key in CustomModelSettings.Keys(builder.Configuration))
{
    api.WithEnvironment(key.Name, builder.AddParameter(key.ParameterName, secret: true));
}

// YouTube intake (03 §15.5, ADR-016). The mode is forwarded when it is set here. The OAuth client id, client secret and refresh
// token are secret parameters (user secrets: Parameters:youtube-*), passed on only when they are set, never written to a file.
if (builder.Configuration["Arena:Requests:Mode"] is { Length: > 0 } requestsMode)
{
    api.WithEnvironment("Arena__Requests__Mode", requestsMode);
}

foreach (var (field, parameter) in new[]
{
    ("ClientId", "youtube-client-id"),
    ("ClientSecret", "youtube-client-secret"),
    ("RefreshToken", "youtube-refresh-token"),
})
{
    if (builder.Configuration[$"Parameters:{parameter}"] is { Length: > 0 })
    {
        api.WithEnvironment($"Arena__Requests__YouTube__{field}", builder.AddParameter(parameter, secret: true));
    }
}

// Results archive (docs/RESULTS-ARCHIVE.md): the folder `POST /api/results/archive/export` writes into, normally results/ of a clone.
if (builder.Configuration["Arena:Results:Archive:ExportFolder"] is { Length: > 0 } archiveFolder)
{
    api.WithEnvironment("Arena__Results__Archive__ExportFolder", archiveFolder);
}

var web = builder.AddDotnetProject("web", "../Chess.Web/Chess.Web.csproj")
    .WithHttpEndpoint(port: 5070, targetPort: 5070, name: "http", isProxied: false)
    .WithExternalHttpEndpoints()
    .WithReference(api)
    .WaitFor(api)
    .WithHttpHealthCheck("/health");

if (fake)
{
    api.WithEnvironment("Llm__Provider", "Fake")
        .WithEnvironment("Database__Provider", "InMemory");

    // Mock requests (03 §15.4): the simulate form works offline. The menu names the fake models, which are not bring-your-own-key,
    // so RequireApiKeyModels is off here only; a real run keeps it on (the default).
    api.WithEnvironment("Arena__Requests__Mode", "Mock")
        .WithEnvironment("Arena__Requests__RequireApiKeyModels", "false")
        .WithEnvironment("Arena__Requests__Menu__0__Code", "fa")
        .WithEnvironment("Arena__Requests__Menu__0__PlayerId", "fake-a")
        .WithEnvironment("Arena__Requests__Menu__1__Code", "fb")
        .WithEnvironment("Arena__Requests__Menu__1__PlayerId", "fake-b")
        .WithEnvironment("Arena__Requests__Menu__2__Code", "fah")
        .WithEnvironment("Arena__Requests__Menu__2__PlayerId", "fake-a@high");
}
else
{
    // An existing Postgres (ConnectionStrings:chess in AppHost user secrets) replaces the container.
    // Aspire 13.6 saves a GenerateParameterDefault value to user secrets only when the AppHost has a
    // UserSecretsId (IUserSecretsManager.IsAvailable; the "PersistentContainerWithoutUserSecrets"
    // warning). Without it a new password is generated per run and the existing volume rejects it.
    var database = builder.Configuration.GetConnectionString("chess") is not null
        ? builder.AddConnectionString("chess")
        : builder.AddPostgres("postgres", password: builder.AddParameter("postgres-password", new GenerateParameterDefault { MinLength = 32 }, secret: true))
            .WithDataVolume("chess-arena-pg")
            .AddDatabase("chess");

    api.WithReference(database)
        .WaitFor(database);

    // Optional: without it the Copilot runtime uses the login already on this machine.
    if (builder.Configuration["Parameters:copilot-github-token"] is { Length: > 0 })
    {
        api.WithEnvironment("Copilot__GitHubToken", builder.AddParameter("copilot-github-token", secret: true));
    }
}

// Game reports: after each broadcast game the reporter comments on a GitHub issue with the figures and a model's commentary
// (docs/BROADCAST.md). Opt-in: it runs only when Reporter:Issue is set (AppHost user secrets or an environment variable), and never
// on the fake profile. It is its own resource, so the dashboard shows it, its log and its state apart from the API.
if (!fake && builder.Configuration["Reporter:Issue"] is { Length: > 0 } reporterIssue)
{
    var reporter = builder.AddDotnetProject("reporter", "../Chess.Reporter/Chess.Reporter.csproj")
        .WithEnvironment("Reporter__ApiBaseUrl", api.GetEndpoint("http"))
        .WithEnvironment("Reporter__Issue", reporterIssue)
        .WaitFor(api);

    foreach (var setting in new[] { "Repository", "Since", "PollSeconds", "DryRun" })
    {
        if (builder.Configuration[$"Reporter:{setting}"] is { Length: > 0 } value)
        {
            reporter.WithEnvironment($"Reporter__{setting}", value);
        }
    }
}

builder.Build().Run();
