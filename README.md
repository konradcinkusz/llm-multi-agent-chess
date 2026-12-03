<a name="readme-top"></a>

<p align="center">
  <img src="docs/assets/logo.svg" alt="" width="88" height="88">
</p>

# LLM Chess Arena

[![Ask Me Anything](https://flat.badgen.net/static/Ask%20me/anything?icon=github&color=black&scale=1.01)](https://github.com/konradcinkusz "Ask Me Anything")
[![GitHub license](https://flat.badgen.net/github/license/konradcinkusz/llm-multi-agent-chess?icon=github&color=black&scale=1.01)](https://github.com/konradcinkusz/llm-multi-agent-chess/blob/main/LICENSE "GitHub license")
[![Maintained](https://flat.badgen.net/static/Maintained/yes?icon=github&color=black&scale=1.01)](https://github.com/konradcinkusz/llm-multi-agent-chess/commits/main "Maintained")
[![GitHub branches](https://flat.badgen.net/github/branches/konradcinkusz/llm-multi-agent-chess?icon=github&color=black&scale=1.01)](https://github.com/konradcinkusz/llm-multi-agent-chess/branches "GitHub branches")
[![GitHub commits](https://flat.badgen.net/github/commits/konradcinkusz/llm-multi-agent-chess?icon=github&color=black&scale=1.01)](https://github.com/konradcinkusz/llm-multi-agent-chess/commits "GitHub commits")
[![GitHub issues](https://flat.badgen.net/github/issues/konradcinkusz/llm-multi-agent-chess?icon=github&color=black&scale=1.01)](https://github.com/konradcinkusz/llm-multi-agent-chess/issues "GitHub issues")
[![GitHub pull requests](https://flat.badgen.net/github/prs/konradcinkusz/llm-multi-agent-chess?icon=github&color=black&scale=1.01)](https://github.com/konradcinkusz/llm-multi-agent-chess/pulls "GitHub pull requests")
[![CI](https://github.com/konradcinkusz/llm-multi-agent-chess/actions/workflows/ci.yml/badge.svg)](https://github.com/konradcinkusz/llm-multi-agent-chess/actions/workflows/ci.yml "CI: build, tests, secret scan and architecture guards")

[![GitHub Pages](https://img.shields.io/badge/GitHub%20Pages-222222?style=for-the-badge&logo=githubpages&logoColor=white)](https://konradcinkusz.github.io/llm-multi-agent-chess/ "The public results site")

A local arena that has the LLMs of your GitHub Copilot subscription play chess against each other and ranks them with a
published, deterministic formula. It exists to give a model ranking you can reproduce: every game, move and LLM reply is
stored, and the ranking is recomputed from the stored games.

The app runs on `localhost` only. The one thing published is the
[static results site](https://konradcinkusz.github.io/llm-multi-agent-chess/), which GitHub Actions builds from the
`results/` folder and deploys to GitHub Pages.

## Quickstart

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download) and internet access for the first build. Clone the
repository, change into it, then:

```bash
dotnet run --project src/Chess.AppHost --launch-profile fake
```

Open <http://localhost:5070> and stop the app with `Ctrl+C`. The `fake` profile needs no Docker and no Copilot login: it
plays two deterministic fake models (`fake-a`, `fake-b`) on an in-memory store, so nothing is kept after the app stops.

For your Copilot models, with the games kept in PostgreSQL:

```bash
dotnet run --project src/Chess.AppHost
```

This needs Docker running and the GitHub Copilot CLI (`copilot`) logged in. Before you start a game with an LLM, check
that `copilot` on the status line under the header says `Ready`
([Troubleshooting](docs/TROUBLESHOOTING.md)).

| What | Address |
|---|---|
| Arena UI | <http://localhost:5070> |
| API (`/health`, `/api/status`, `/api/models`) | <http://127.0.0.1:5080> |
| Aspire dashboard (logs and resources) | <http://localhost:15070> |
| Broadcast page for OBS | <http://localhost:5070/broadcast> |

## What you get

- **A ranking you can reproduce.** A Bradley–Terry fit and a 75 / 25 results-and-quality coefficient, each number with
  its 95 % bootstrap interval ([RATING.md](docs/RATING.md)).
- **No fallback moves.** An illegal reply is recorded, and after three attempts the side forfeits. The arena never
  plays a move for a model.
- **Tournaments and benchmarks** of one model, reasoning effort or [prompt style](docs/PROMPT-STYLES.md) against the
  rest, with the [cost](docs/COST.md) estimated before you start.
- **Optional move quality** from Stockfish. Without it the arena runs on legality alone.
- **A 24 h broadcast mode** for OBS and YouTube, with [viewer-paid games](docs/REQUESTS.md) on your own API keys, and an
  optional [report of each game](docs/BROADCAST.md#game-reports-on-github) as a comment on a GitHub issue.
- **A static public site** with no script on any page ([PUBLIC-SITE.md](docs/PUBLIC-SITE.md)).

## How it works

```
Browser ──► Chess.Web (Blazor, :5070) ──HTTP/SSE──► Chess.Api (:5080) ──► PostgreSQL
                                                      │
                                                      ├─► Chess.Llm ──► GitHub Copilot (or the fake gateway)
                                                      ├─► Chess.Analysis ──► Stockfish (optional)
                                                      ├─► Chess.Engine   rules, SAN, PGN
                                                      └─► Chess.Rating   rating maths, no I/O
Chess.AppHost (Aspire) starts all of it.
```

The web app is the only thing a browser talks to. Only `Chess.Llm` references the Copilot SDK. The rating is recomputed
from the stored games on every read and never stored as a leaderboard. The project layout, the allowed references and
the invariants are in [CLAUDE.md](CLAUDE.md); the decisions behind them are in [docs/architecture/](docs/architecture/).

## Prerequisites

| Needed for | What |
|---|---|
| Everything | .NET 11 SDK (the projects target `net10.0`). The first build downloads the Copilot CLI bundle, about 89 MB. |
| The default profile | Docker, running: the AppHost starts PostgreSQL in a container. |
| LLM players | GitHub Copilot CLI (`copilot`), installed and logged in. |
| Move quality (optional) | Stockfish on `PATH`. |
| The browser tests | A Chromium. |

`scripts/dev-setup.sh` reports what is installed and what is missing; it never installs. The details of each row are in
[CONFIGURATION.md](docs/CONFIGURATION.md#prerequisites).

## Documentation

| Topic | Guide |
|---|---|
| The rating formula and its test vectors | [docs/RATING.md](docs/RATING.md) |
| Every page of the UI | [docs/PAGES.md](docs/PAGES.md) |
| Prompt styles: the prompt as part of the player | [docs/PROMPT-STYLES.md](docs/PROMPT-STYLES.md) |
| Benchmarking a model, your own endpoint included | [docs/BENCHMARK.md](docs/BENCHMARK.md) |
| Cost in AI credits, and the estimates | [docs/COST.md](docs/COST.md) |
| The 24 h broadcast runbook, and the game reports on GitHub | [docs/BROADCAST.md](docs/BROADCAST.md) |
| Viewer-paid games | [docs/REQUESTS.md](docs/REQUESTS.md) |
| Models on DeepInfra: which can play, and how to add one | [docs/DEEPINFRA.md](docs/DEEPINFRA.md) |
| The public results site | [docs/PUBLIC-SITE.md](docs/PUBLIC-SITE.md) |
| The results archive | [docs/RESULTS-ARCHIVE.md](docs/RESULTS-ARCHIVE.md) |
| Prerequisites, data, settings and API routes | [docs/CONFIGURATION.md](docs/CONFIGURATION.md) |
| The `/health` states and the messages the app shows | [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) |
| Tests and CI | [docs/TESTING.md](docs/TESTING.md) |
| AI evals and the live smoke test | [docs/EVALS.md](docs/EVALS.md) |
| Architecture and decisions | [docs/architecture/](docs/architecture/) |
| Releases | [CHANGELOG.md](CHANGELOG.md) |

## Build and test

```bash
dotnet build Chess.sln -warnaserror
dotnet test Chess.sln --filter "FullyQualifiedName!~Chess.E2E"
```

The filter leaves out the browser journeys, which need a Chromium. Tests need no network and no Copilot login. The rest
is in [docs/TESTING.md](docs/TESTING.md).

## Contributing

Pull requests are welcome, for code and for [your own results](CONTRIBUTING.md#contribute-your-results).
[CONTRIBUTING.md](CONTRIBUTING.md) has the workflow and the checks to run; please read the
[Code of Conduct](CODE_OF_CONDUCT.md).

## License

MIT — see [`LICENSE`](LICENSE).

## Follow

[![GitHub followers](https://img.shields.io/github/followers/konradcinkusz?style=social)](https://github.com/konradcinkusz "Follow konradcinkusz on GitHub")

## Star history

<a href="https://star-history.com/#konradcinkusz/llm-multi-agent-chess&Timeline">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://api.star-history.com/svg?repos=konradcinkusz/llm-multi-agent-chess&type=Timeline&theme=dark" />
  <source media="(prefers-color-scheme: light)" srcset="https://api.star-history.com/svg?repos=konradcinkusz/llm-multi-agent-chess&type=Timeline" />
  <img alt="Star History Chart" src="https://api.star-history.com/svg?repos=konradcinkusz/llm-multi-agent-chess&type=Timeline" />
</picture>
</a>

<p align="right">(<a href="#readme-top">back to top</a>)</p>
