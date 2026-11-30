# Configuration, data and API

What the arena needs on the machine, where it keeps its data, the settings it reads and the routes it serves.

## Prerequisites

| Needed for | What |
|---|---|
| Everything | **.NET 11 SDK.** `global.json` pins the 11.0 SDK; the projects still target .NET 10 (`net10.0`). Install it with the [Microsoft installer](https://dotnet.microsoft.com/download): the Ubuntu 24.04 `apt` feed has `dotnet-sdk-10.0` and no `dotnet-sdk-11.0`. |
| Every build | **The Copilot CLI bundle.** The first `dotnet build` downloads it: about 89 MB from the [github/copilot-cli releases](https://github.com/github/copilot-cli/releases) page on github.com, and its SHA-256 is checked against `SHA256SUMS.txt` from the same host. The first build therefore needs internet access. The bundle is then cached under `src/Chess.Llm/obj`. Set `CopilotSkipCliDownload=true` (an environment variable or an MSBuild property) to skip the download: the unit tests and the `fake` profile never start the Copilot client, and CI does this. |
| The browser journeys (`tests/Chess.E2E`) | **A Chromium.** Point `E2E_CHROMIUM_PATH` at one, or run `pwsh tests/Chess.E2E/bin/Debug/net10.0/playwright.ps1 install chromium` once. See [Tests and CI](TESTING.md). |
| The default profile | **Docker**, running. The AppHost starts PostgreSQL in a container. |
| LLM players | **GitHub Copilot CLI** (`copilot`) installed and logged in on this machine. The app uses that login, or the `copilot-github-token` AppHost secret parameter when you set one. The `fake` profile and `random` players do not need it. |
| Move-quality analysis (optional) | **Stockfish** on `PATH`, or the path in `Analysis:StockfishPath` in `src/Chess.Api/appsettings.json`. Without it the arena still works; move quality is disabled and the ranking uses legality only. A binary that does not answer the UCI handshake within `Analysis:HandshakeTimeoutSeconds` (default 10), or a search that runs past `Analysis:SearchTimeoutSeconds` (default 60), is stopped and the arena carries on without it (a game that reaches `MaxPlies` is then adjudicated on material); the next try comes after `Analysis:RetryAfterSeconds` (default 30). |

Run `scripts/dev-setup.sh` to see what is installed and what is missing. It only reports; it never installs.

## Data

Everything is in PostgreSQL: games, every move, every LLM attempt with its prompt and reply, tournaments and benchmark runs, the rating history (`rating_snapshots`), and broadcast schedules and slots.

- The default profile keeps the data in the Docker named volume **`chess-arena-pg`**, so it survives restarts of the app and of the container.
- The leaderboard is computed from the stored games, never stored. The API keeps the last computation in memory (not in the database) and replaces it as soon as a rated game finishes or a move gets its Stockfish annotation, so a read always shows the numbers of the games as they are now. Every number on screen can be reproduced from the games table. The rating history chart (`/api/ratings/history`) sends at most 200 points per model, thinned at a fixed stride and always including each model's first and latest snapshot.
- The `fake` profile and the tests use an in-memory store. Its data is gone when the app stops.
- To use an existing PostgreSQL instead of the container, set the AppHost connection string `ConnectionStrings:chess` in the AppHost user secrets. No container is started then.

## Configuration

The API reads its settings from `src/Chess.Api/appsettings.json` and from the usual .NET sources (environment variables, user secrets). These are the defaults in that file; the other guides describe the other `Arena:` keys where they matter.

| Key | Default | Meaning |
|---|---|---|
| `Llm:Provider` | `Copilot` | `Fake` is what the `fake` profile sets. |
| `Database:Provider` | `PostgreSQL` | `InMemory` is what the `fake` profile sets. |
| `Arena:MaxConcurrentGames` | `2` | Games running at once from `POST /api/games` and tournaments. Broadcast is outside it ([Cost](COST.md)). |
| `Arena:MaxAttemptsPerMove` | `3` | Attempts a side gets per move before it forfeits. |
| `Arena:MaxPlies` | `200` | A game that reaches it is adjudicated. |
| `Arena:MoveTimeoutSeconds` | `180` | A longer reply is a rejected attempt of kind `timeout`. |
| `Arena:ShowAutoModel` | `false` | Show Copilot's `auto` model in the pickers. |
| `Arena:Cost:UsdPerAiCredit` | `0.01` | The dollar figure shown beside AI credits. |
| `Analysis:StockfishPath` | empty | Empty means look for Stockfish on `PATH`. |
| `Analysis:Depth` | `12` | Stockfish search depth. |
| `Arena:Reports:*`, `Reporter:*` | see the table | The game reports ([Game reports on GitHub](BROADCAST.md#game-reports-on-github)). |
| `Arena:Anthropic:KeyFolder` | `llm-chess-arena` in the user's local application data | Where the key saved on the Providers page is kept (`anthropic.key`, encrypted with Data Protection, next to its `keys` folder). Outside the repository. |
| `Arena:Anthropic:BaseUrl` | `https://api.anthropic.com` | The Anthropic API the key is checked against. |
| `Arena:Anthropic:Prices:<model id>:UsdPerMillionInput` and `:UsdPerMillionOutput` | built-in table | The price of a model the built-in table lacks or has wrong. Both values are needed. |
| `Arena:AllowedOrigins` | none | Extra origins the [403 guard](TROUBLESHOOTING.md) accepts. |

Secrets (the Copilot token, PostgreSQL password) are AppHost secret parameters; none belongs in a file. An Anthropic key is typed on the Providers page and kept encrypted in your user folder, outside the repository.

## API

The API listens on <http://127.0.0.1:5080> and every route is under `/api`. The web app uses nothing else, so anything the UI does you can do with `curl`. Requests from another site are refused ([403 `Cross-origin request rejected`](TROUBLESHOOTING.md)).

| Area | Routes |
|---|---|
| Games | `POST /api/games`, `GET /api/games`, `GET /api/games/{id}`, `GET /api/games/{id}/events` (SSE), `GET /api/games/{id}/pgn`, `GET /api/games/{id}/usage`, `POST /api/games/{id}/report` (the report of a decided game as Markdown; 409 while the result is undecided or Stockfish has not scored every move), `DELETE /api/games/{id}` |
| Tournaments | `POST` and `GET /api/tournaments`, `GET` and `DELETE /api/tournaments/{id}` |
| Benchmarks | `POST` and `GET /api/benchmarks`, `GET /api/benchmarks/{id}`, `GET /api/benchmarks/{id}/report`, `POST /api/benchmarks/{id}/cancel` |
| Ratings | `GET /api/ratings`, `/api/ratings/history`, `/api/ratings/matrix`, `/api/ratings/pairwise`, `/api/results/breakdown` |
| Anthropic key | `GET /api/anthropic` (saved or not, model count, never the key), `PUT /api/anthropic` (`{"apiKey": "…"}`, checked before it is saved), `POST /api/anthropic/refresh`, `DELETE /api/anthropic` |
| Catalog and status | `GET /api/models`, `/api/prompt-styles`, `/api/status`, `/api/attempts`, `/api/cost/inputs` |
| Broadcast | `POST /api/broadcast/plan`, `POST` and `GET /api/broadcast/schedules`, `GET` and `DELETE /api/broadcast/schedules/{id}`, `PUT …/slots`, `POST …/start`, `…/pause`, `…/resume`, `…/stop`, `GET /api/broadcast/now` |
| Viewer requests | `GET /api/requests/menu`, `/quote`, `/queue`, `POST /api/requests/simulate` (Mock mode only), `POST /api/requests/{id}/cancel` (see [Viewer-paid games](REQUESTS.md)) |
| Results archive | `POST /api/results/archive/export`, `GET /api/results/archive/status` |

`/health` and `/alive` are at the root. This table lists the routes in the code; the request and response shapes are the DTOs in `src/Chess.Api/Contracts`.
