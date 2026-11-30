# Tests and CI

```bash
dotnet build Chess.sln -warnaserror
dotnet test Chess.sln
```

`dotnet test Chess.sln` runs every test project, the browser journeys included, so it needs a Chromium for the journeys (below). Read
the result per project: each prints `Passed!` or `Failed!` with its Failed, Passed and Skipped counts, and any Failed above 0 is a
failure. This guide gives no totals, because they went stale with every pull request.

Some tests are skipped on purpose. The Stockfish integration tests run only when `STOCKFISH_PATH` names a Stockfish binary (CI
installs one, so they run there). The PostgreSQL tests (`Chess.Api.Tests.Postgres`) run only when `ARENA_TEST_POSTGRES` is set (see
below). A skipped test is not a pass: a project that shows Skipped without those two variables is as expected.

The unit tests and the browser journeys run separately:

```bash
# Unit tests only: no browser. This is what the CI "build and test" job runs.
dotnet test Chess.sln --no-build --filter "FullyQualifiedName!~Chess.E2E"

# The browser journeys only, with a Chromium you already have.
E2E_CHROMIUM_PATH=/path/to/chromium dotnet test tests/Chess.E2E
```

The six journeys in `tests/Chess.E2E` (live game, replay, the Results Big picture, a round-robin tournament, a tiny benchmark to its report, and a simulated viewer request that the stage names) start the AppHost on the fake gateway and drive a real Chromium. They never download a browser. `ArenaFixture` uses `E2E_CHROMIUM_PATH` when it is set, then the Playwright cache. When neither holds a browser, the run fails and names the command to run.

The offline AI evals (30 scripted positions) are part of the unit run. To run only them:

```bash
dotnet test tests/Chess.Api.Tests --filter "FullyQualifiedName~Chess.Api.Tests.Evals"
```

Tests need no network and no Copilot login. They use the `FakeLlmGateway`, the in-memory store and fixtures.

The in-memory provider cannot show a query that Npgsql cannot translate, or a model that drifted from its migrations. The PostgreSQL tests (`tests/Chess.Api.Tests/Postgres`) run the real app on the fake gateway against a PostgreSQL server: the host applies every migration, a game, a tournament and a benchmark are played to their ends, every read endpoint answers 200, and the broadcast planner and the request queue run their PostgreSQL paths. Each test creates its own database on the server and drops it. They run only when `ARENA_TEST_POSTGRES` holds a connection string whose role may create databases:

```bash
ARENA_TEST_POSTGRES='Host=localhost;Port=5432;Username=postgres;Password=<password>;Database=postgres' \
  dotnet test tests/Chess.Api.Tests --filter "FullyQualifiedName~Chess.Api.Tests.Postgres"
```

The model and the migrations must agree. After a change to an entity or to `ArenaDbContext`, run this; it fails when a migration is missing (`dotnet tool restore` installs `dotnet-ef` once):

```bash
dotnet tool restore
dotnet ef migrations has-pending-model-changes --project src/Chess.Api
```

[`.github/workflows/ci.yml`](../.github/workflows/ci.yml) runs on every pull request and on pushes to `main`. It has seven jobs; a run on a pull request is cancelled by a newer push, and every job has a timeout:

- **build and test**: `dotnet build Chess.sln -warnaserror`, then the unit tests (the `Chess.E2E` filter above) with Stockfish installed, with the results uploaded. It needs no browser.
- **secret scan (gitleaks)**: gitleaks over every commit reachable from `HEAD`.
- **kernel size guard**: `Chess.ServiceDefaults` stays at or below 400 lines of C#.
- **Copilot SDK only in Chess.Llm**: no other project may reference `GitHub.Copilot.SDK`, and no code outside `Chess.Llm` may use a `GitHub.Copilot` namespace.
- **solution and AppHost**: every project is in `Chess.sln`, and every web project is registered in the AppHost.
- **end-to-end journeys**: builds `tests/Chess.E2E`, installs Chromium with its system dependencies, and runs the six journeys.
- **PostgreSQL tests and model drift**: a `postgres:17` service container, the model check above, and the PostgreSQL tests with `ARENA_TEST_POSTGRES` set.

Two other workflows run on `main`, not on pull requests: [`publish-site.yml`](../.github/workflows/publish-site.yml) builds and deploys the public site (see [Public results site](PUBLIC-SITE.md)), and [`deploy-pages.yml`](../.github/workflows/deploy-pages.yml) only checks that the one-page description (`docs/index.html`) still assembles; it deploys nothing.

The live Copilot check is a script for the owner, not a CI job, because every move is billed in AI credits: [`scripts/smoke-copilot.sh`](../scripts/smoke-copilot.sh) plays one game against a model and refuses to run under CI.
