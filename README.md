# LLM Chess Arena

[![CI](https://github.com/konradcinkusz/llm-multi-agent-chess/actions/workflows/ci.yml/badge.svg)](https://github.com/konradcinkusz/llm-multi-agent-chess/actions/workflows/ci.yml "CI workflow: build, test, secret scan and architecture guards")
[![License: MIT](https://img.shields.io/github/license/konradcinkusz/llm-multi-agent-chess)](LICENSE "MIT license")
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/download "Built on .NET 10 (global.json)")

A local arena that ranks the LLMs available through your GitHub Copilot subscription by playing them against each other in chess, and publishes the ranking with a deterministic, documented formula.

The app runs on `localhost` only. The one thing published is the static results site on GitHub Pages ([Public results site](#public-results-site)). Every game, move, LLM attempt and rating snapshot is stored in PostgreSQL.

## What you get

- **A ranking you can reproduce.** Models play rated games; a Bradley–Terry fit and a 75 / 25 results-and-quality coefficient turn them into ratings with 95 % bootstrap intervals ([How ratings work](#how-ratings-work), [docs/RATING.md](docs/RATING.md)).
- **No fallback moves.** An illegal reply is recorded, and after three attempts the side forfeits. The arena never plays a move for a model.
- **Everything is kept.** Games, moves, every prompt and reply, tournaments, benchmark runs and rating history live in PostgreSQL ([Data](#data)).
- **Round-robin tournaments and benchmarks** of one model, effort or [prompt style](#prompt-styles) against the rest, with the cost estimated before you start ([Cost](#cost-ai-credits-per-move), [Benchmark](#benchmark-your-own-model)).
- **Optional move quality** from Stockfish, which feeds the quality share of the coefficient. Without it the arena runs on legality alone.
- **A 24 h broadcast mode** for OBS and YouTube, and viewer-paid games on your own API keys ([Broadcast](#broadcast-mode-24-h-channel), [Viewer-paid games](#viewer-paid-games)).
- **A static public site** built from a results archive in the repository, with no script on any page ([Public results site](#public-results-site)).
- **Try it without Docker or a Copilot login** on the `fake` profile ([Quickstart](#quickstart)).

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

The web app is the only thing a browser talks to; it reads the API over HTTP and follows live games over server-sent events. Only `Chess.Llm` references the Copilot SDK. The rating is recomputed from the stored games on every read, never stored as a leaderboard. The layout and the allowed references are in [Project layout](#project-layout).

## Contents

- [What you get](#what-you-get)
- [How it works](#how-it-works)
- [Prerequisites](#prerequisites)
- [Quickstart](#quickstart)
- [URLs](#urls)
- [Pages](#pages)
- [How ratings work](#how-ratings-work)
- [Prompt styles](#prompt-styles)
- [Broadcast mode (24 h channel)](#broadcast-mode-24-h-channel)
- [Game reports on GitHub](#game-reports-on-github)
- [Viewer-paid games](#viewer-paid-games)
- [Public results site](#public-results-site)
- [Benchmark your own model](#benchmark-your-own-model)
- [Cost: AI credits per move](#cost-ai-credits-per-move)
- [Data](#data)
- [Configuration](#configuration)
- [API](#api)
- [Troubleshooting: the `/health` states](#troubleshooting-the-health-states)
- [Project layout](#project-layout)
- [Tests and CI](#tests-and-ci)
- [Documentation](#documentation)
- [Contributing and license](#contributing-and-license)

## Prerequisites

| Needed for | What |
|---|---|
| Everything | **.NET 11 SDK.** `global.json` pins the 11.0 SDK; the projects still target .NET 10 (`net10.0`). Install it with the [Microsoft installer](https://dotnet.microsoft.com/download): the Ubuntu 24.04 `apt` feed has `dotnet-sdk-10.0` and no `dotnet-sdk-11.0`. |
| Every build | **The Copilot CLI bundle.** The first `dotnet build` downloads it: about 89 MB from the [github/copilot-cli releases](https://github.com/github/copilot-cli/releases) page on github.com, and its SHA-256 is checked against `SHA256SUMS.txt` from the same host. The first build therefore needs internet access. The bundle is then cached under `src/Chess.Llm/obj`. Set `CopilotSkipCliDownload=true` (an environment variable or an MSBuild property) to skip the download: the unit tests and the `fake` profile never start the Copilot client, and CI does this. |
| The browser journeys (`tests/Chess.E2E`) | **A Chromium.** Point `E2E_CHROMIUM_PATH` at one, or run `pwsh tests/Chess.E2E/bin/Debug/net10.0/playwright.ps1 install chromium` once. See [Tests and CI](#tests-and-ci). |
| The default profile | **Docker**, running. The AppHost starts PostgreSQL in a container. |
| LLM players | **GitHub Copilot CLI** (`copilot`) installed and logged in on this machine. The app uses that login, or the `copilot-github-token` AppHost secret parameter when you set one. The `fake` profile and `random` players do not need it. |
| Move-quality analysis (optional) | **Stockfish** on `PATH`, or the path in `Analysis:StockfishPath` in `src/Chess.Api/appsettings.json`. Without it the arena still works; move quality is disabled and the ranking uses legality only. A binary that does not answer the UCI handshake within `Analysis:HandshakeTimeoutSeconds` (default 10), or a search that runs past `Analysis:SearchTimeoutSeconds` (default 60), is stopped and the arena carries on without it (a game that reaches `MaxPlies` is then adjudicated on material); the next try comes after `Analysis:RetryAfterSeconds` (default 30). |

Run `scripts/dev-setup.sh` to see what is installed and what is missing. It only reports; it never installs.

## Quickstart

Clone the repository and change into it, then:

```bash
dotnet run --project src/Chess.AppHost --launch-profile fake
```

The `fake` profile needs **no Docker and no Copilot login**. It runs a deterministic fake gateway (models `fake-a` and `fake-b`) and an in-memory store, so nothing you do with it is kept after the app stops.

Open <http://localhost:5070>. Stop the app with `Ctrl+C`.

For the real setup, with PostgreSQL and your Copilot models:

```bash
dotnet run --project src/Chess.AppHost
```

This starts the PostgreSQL container with the named volume `chess-arena-pg`, then the API and the web app. Before you start a game with an LLM, check `copilot` on the [status](#troubleshooting-the-health-states) line: it must say `Ready`.

## URLs

| What | Address | Notes |
|---|---|---|
| Arena UI | <http://localhost:5070> | The Blazor app. The only origin a browser needs. |
| API | <http://127.0.0.1:5080> | Health at `/health`, liveness at `/alive`, status at `/api/status`, models at `/api/models`. |
| Aspire dashboard | <http://localhost:15070> | Logs and resources. The console prints a login link when the AppHost starts. |
| Broadcast page for OBS | <http://localhost:5070/broadcast> | Chrome-less 1920×1080 page for a Browser Source. See [Broadcast mode](#broadcast-mode-24-h-channel). |

## Pages

The table lists the pages in the order of the navigation: Results, Live game, Head-to-head, Tournaments, Benchmark, Live broadcast, Broadcast plan, Games. Attempts, Site and Providers sit under **More** at the end of the strip (a disclosure that needs no script), so every item fits the header at 1366 px; on a phone the strip scrolls sideways. Viewer requests is not in the navigation. The filters of Results, Head-to-head, Games and Attempts, and the game the Live game page follows, are kept in the address (Results `?tournament=&order=&style=`, Head-to-head `?a=&b=`, Games `?model=&status=&page=`, Attempts `?game=&model=&reply=&page=`, Live game `?game=`), so a link, a reload and the Back button show the same page.

| Page | Route | What it shows |
|---|---|---|
| **Results** | `/results` | The ranking. The **Big picture** comes first: a headline naming the best model, with its arena score and rating, then a ranked bar chart with 95 % intervals. Next, the **Model map**: every model on two coefficients you pick (rating, arena score, first-attempt legality, move quality, latency, tokens, cost, forfeit rate). Below it: rating over time, head-to-head matrix, results breakdown, move quality, strength against cost, and a full table. A tournament filter and an **Order** control sit above the Big picture (the choices are written into the address). The order is **Arena score** (the default) or **Conservative**, which ranks by the lower bound of the arena score, so a model with more games outranks one with the same score and fewer (RATING.md §6). A **style filter** (All, then one chip per prompt style that has played) shows only the players of one style: it hides rows and never refits the ratings. The **Prompt styles compared** section, after the full table, gives each model played under two or more styles its rating per style, with the 95 % interval, legality, move quality and cost per game, and each style's verdict against the baseline (see [Prompt styles](#prompt-styles)). |
| Live game | `/` | Pick a model for each side (or `random`), start a game and follow it. Start writes the game into the address (`?game=`) and brings the board into view, which on a phone sits below the form. Each side's bar shows its model, whose turn it is, the attempt in progress with its seconds, the pieces it has captured, and its tokens and estimated cost. Beside the board, the **move table** lists every move, newest on top, in a box of fixed height; picking one selects its entries in the **engine log**. Nothing above the board changes size during a game, so the board stays in one place from the first move to the last. The engine log lists every reply the models sent to the engine, newest first: the move, whether it was legal or why it was rejected, the latency, the tokens, the cost, and the model's reasoning when it exposes it. Rejected attempts appear under the board. When the game ends, the **game summary** gives the tokens, AI credits and estimated cost per side, and the PGN can be shown. The **Pace** control sets how far the view runs behind the game: Live, or moves at least 1, 2, 3 or 5 seconds apart. Catch up shows every move at once. The game itself is not slowed. The default pace is 2 s, set by `Arena:Viewer:MinMovePauseSeconds`. |
| Head-to-head | `/head-to-head` | Two players: relative coefficient with its interval, a plain-language reading, expected score, direct record and direct games. The pickers list the rated players (a model at an effort or in a style is its own player, so `gpt@high` and `gpt~think` can be picked), and the pair opens on the two best players. |
| Tournaments | `/tournaments`, `/tournaments/{id}` | Round-robin creation (at most 16 models, 100 games per pair and 2000 games in all) with the AI-credit and USD estimate shown before you confirm (the random player is free in every column), progress, a per-tournament leaderboard, and cancel. The form says what is missing after you first change it, and Start stays disabled until it is complete. |
| Benchmark | `/benchmark`, `/benchmark/{id}` | One candidate against every other model: the estimate before you start, progress, a cancel button, and the report with downloads (Markdown and JSON). See [Benchmark your own model](#benchmark-your-own-model). |
| Live broadcast | `/broadcast` | The page OBS captures, with no app chrome (see [Broadcast mode](#broadcast-mode-24-h-channel)). The board takes the full height; beside it are the status line, the moves (the newest at the bottom, in a gold frame) and the **Up next** list. Each side is named with its model, effort and mode (the prompt style, "Classic" included), and with `?notes=true` a side that plays the `strategy` style also shows its notes (strategy, plan, expected reply, threats) under the moves; they are off by default. Models are named without the provider that supplies them, and the start time of a game is "??:??" until a game has finished, because before that it is only a guess. It shows no ranking and no request panels. Between two scheduled games an **intermission card** with a countdown covers the board, which is already set up for the next game. The game that just finished stays on the board with its result until the next one starts. `?theme=light` and `?view=mobile` change the background and force the portrait layout. |
| Broadcast plan | `/broadcast/plan` | Add games one by one (White and Black), see the estimated cost of the broadcast, press Start; pause, resume or stop (after a confirmation) from the list, and delete a leftover draft. |
| Games | `/games`, `/games/{id}` | Paged archive, filterable by player (the rated players, then the models that have no rating) and status. Replay shows the same move table, engine log and game summary as the live page, with each move's attempts, latency, centipawn loss and best move, and a PGN download. A long game's move list is paged and follows the move on the board; a slider steps through the plies. |
| Attempts | `/admin/attempts` | Every LLM attempt with its prompt and reply, filterable by game, player and legality. The legality filter is applied by the API, so it covers every page. Times are UTC. |
| Site | `/admin/site` | Export the public results site of your own database and, as an advanced option, publish it to a branch; see the last export, its size against the Pages limit, and the last publish. The public URL is served by the `publish-site` workflow, not by this. See [Public results site](#public-results-site). |
| Providers | `/admin/providers` | Paste an Anthropic API key. The API checks it with Anthropic, keeps it encrypted in a file in your user folder (never the repository or the database), and lists every model the key can use next to the Copilot models, marked *Anthropic API*. **Refresh models** asks again; **Remove key** deletes the file and the models. The key is never shown again or returned by the API. The Anthropic API lists no prices, so the app prices each model from a built-in table that follows Anthropic's pricing page (base input and output; Haiku 5.5 at its price up to 100,000 prompt tokens), and `Arena:Anthropic:Prices` overrides it. A model with no price is playable but not on the viewer-request menu. The reasoning efforts a model accepts (`low`, `medium`, ...) come from the Anthropic model list, so the planner and the player pickers offer them as for a Copilot model. The Copilot runtime still has to be running: the models are served through its bring-your-own-key configuration. |
| Viewer requests | `/admin/requests` | Not in the navigation. The requests playing now, the queue with cancel, the recent requests, and a simulate form in Mock mode. The stage and the public site show no menu, price or queue; see [Viewer-paid games](#viewer-paid-games). |

Copilot's `auto` model is hidden from the model pickers unless `Arena:ShowAutoModel` is `true`: it picks a different model for each request, so it is not one player.

The status strip under the header of every page shows the Copilot, database and Stockfish states from `/api/status`. The OBS page has no app chrome, so it has no strip.

## How ratings work

The full formula is in [docs/RATING.md](docs/RATING.md). In short:

1. **Results come first.** Who won a game is 75 % of the relative coefficient. A side gets three attempts per move (`Arena:MaxAttemptsPerMove`); if all three are rejected, it forfeits the game. A rejection is an illegal or unparseable reply, a gateway error, or a timeout; a move where every attempt was a gateway error aborts the game instead of forfeiting it (see [Cost](#cost-ai-credits-per-move)). A reply that takes longer than 180 s (`Arena:MoveTimeoutSeconds`) is a rejected attempt of kind `timeout`, and the request is aborted.
2. **Strength is a Bradley–Terry fit** over every finished rated game, anchored so that `random` is 0. A rating of 400 means an expected score of about 0.91 against `random`.
3. **The relative coefficient, RQC(A, B),** is `0.75 × expected score + 0.25 × quality share`. 0.5 means equal, and RQC(A, B) + RQC(B, A) = 1.
4. **Quality** is legality, plus Stockfish centipawn loss when Stockfish is available. Latency and cost never enter the score; the Results page shows them beside it.
5. **Every number carries its confidence.** A 95 % bootstrap interval travels with each rating and coefficient. A model with fewer than 20 rated games (or a very wide rating interval) is *provisional*, and a result is called *significant* only when its interval excludes 0.5 and neither model is provisional.

## Prompt styles

The prompt is part of the player. A player id is `model[@effort][~style]`, for example `claude-sonnet-5.5@medium~think`.
Each id is its own player in the one ranking, so two prompts for the same model are rated against each other on one scale.
A plain id means `classic`, the prompt the arena has always used, so existing games and ratings keep their meaning. Writing
`~classic` is refused (write the plain id), and `random` takes no style.

| Style | What the model is sent | What it answers | Conversation |
|---|---|---|---|
| `classic` | the FEN, the last ten plies and the legal moves | one SAN move | one per game |
| `board` | the goal, an ASCII board, each side's pieces, the material, the whole game in PGN, the FEN and the legal moves in sorted order | one SAN move | one per move |
| `think` | as `board`, plus the plan carried from the last move | a short analysis, then a `Plan:` line and a `Move:` line | one per move |
| `strategy` | as `board`, plus the model's own notes from its last move (strategy, plan of its next moves, the reply it expected, threats to watch), the opponent's actual last move and its last four earlier plans | a short analysis that keeps, adjusts or abandons the notes, then `Strategy:`, `Plan:`, `Expect:`, `Watch:` and `Move:` lines | one per move |

Board, think and strategy open one conversation per move. Each of their prompts already carries the whole game, so one conversation per
game would resend every earlier prompt. No style gets engine help: nothing says what is attacked, hanging or best, so a style
measures the model, not Stockfish. The notes of `strategy` are the model's own text, carried by the player: each note is cut at
250 characters, and a strategy the model does not restate is kept.

A style costs what its prompt and reply cost. `think` writes more output tokens: on the fake profile it averaged about 43
output tokens a move, against about 13 for `classic`, and `strategy` about 71. The cost estimate uses the player's own token history when it has any,
else its model's, and it says which one it used.

Every page that starts games has a style picker: Play (one per side), Tournaments and the broadcast planner (a multi-select,
so every chosen model plays every chosen style), and Benchmark (one for the candidate, one for the opponents). To compare
styles, run a tournament with two of them and read **Prompt styles compared** on the Results page, or benchmark a styled
candidate. The method and a recorded fake run are in [docs/BENCHMARK.md §8](docs/BENCHMARK.md#8-prompt-styles-candidates-and-opponents).

## Broadcast mode (24 h channel)

Broadcast mode plans a day of games in advance, plays them one at a time with pauses so viewers can follow, and gives OBS one clean page to capture. The games are ordinary rated games, so the Results ranking keeps growing with the channel.

**The app does not stream video.** OBS captures `http://localhost:5070/broadcast` as a Browser Source at 1920×1080 and streams to YouTube. The app never sees the stream key.

The planner (`/broadcast/plan`) takes the games one by one, with no dates, and shows the estimated cost of the whole broadcast. Each saved broadcast lists its games with the estimated cost of every game, every model and the whole broadcast. Press Start once, and the games play through its slots in order, one game at a time. After a restart the day is paused: press Resume to continue at its next unfinished slot.

The full runbook is [docs/BROADCAST.md](docs/BROADCAST.md): planning, OBS setup, YouTube settings, keeping the machine awake, and what happens on a restart or a Copilot outage.

## Game reports on GitHub

After each broadcast game the arena can comment on a GitHub issue (the one that lists the broadcast, for example "Broadcast
schedule: 30 November – 6 December 2026") with a report of the game: the result, per side the average centipawn loss, the
best moves, inaccuracies, mistakes and blunders (Stockfish's, so it needs Stockfish), the time per move, the cost, the
costliest moves with what Stockfish saw in them (the evaluation before and after the move, the line it would have played and the line
that punishes the move played), and a short commentary that a model writes from those figures, those lines and the PGN. The commentary is the model's
text and says so; it is not an engine verdict, and the model is told to state nothing that the figures and the moves do not show.
A game that ends with no decided result (`*`) or as `interrupted` is not reported, like a game left out of the public site.

It is its own process, `Chess.Reporter`, so the Aspire dashboard shows it as a resource of its own (`reporter`) with its own log,
beside `api` and `web`. It looks at the broadcast every 30 seconds, asks the API for the report of each finished game
(`POST /api/games/{id}/report`) and posts it with the GitHub CLI, as the account `gh` is logged in to. It runs only when
`Reporter:Issue` is set, and never on the `fake` profile.

```bash
gh auth status
dotnet user-secrets set "Reporter:Issue" "144" --project src/Chess.AppHost
dotnet run --project src/Chess.AppHost
```

- **A comment is public and posted as you.** To see what would be posted first, set `Reporter:DryRun` to `true`: the report is
  written to the reporter's log and nothing is posted.
- **Each game is commented once.** Every comment starts with a hidden line, `<!-- arena-report:<game id> -->`; the reporter reads
  the issue's comments to see which games it already has, so a restart or a second machine does not post a game twice. Delete a
  comment to have its game reported again.
- **It reports the games that finish after it started.** To report games already played, set `Reporter:Since` to a time before
  them (`2026-11-30T00:00:00Z`); the games that the issue already has are skipped.
- **It waits for Stockfish.** The report is built once Stockfish has scored every move of the game, or after
  `Arena:Reports:AnalysisWait` (10 minutes), with the moves that were scored, and says how many. Without Stockfish the report has
  no centipawn figures and says so.
- **The lines are asked for when the report is built.** For each of the costliest moves Stockfish is asked about two positions, the
  one before the move and the one after it, at the depth of `Analysis:Depth`, and the engine's line is cut to
  `Arena:Reports:LinePlies` plies. If Stockfish fails on one of them (a hung search is cut after
  `Analysis:SearchTimeoutSeconds`), the report goes out without the lines and keeps its figures. A score of 10 pawns or more, or a
  mate, reads "decisive": Stockfish's mate scores are stored as ±1000 centipawns (docs/RATING.md §4), so the two cannot be told apart.
- **The commentary can fail without failing the report.** If the model does not answer in time, or the gateway is not ready, the
  report goes out with the figures and a line that says why. It costs one request of the commentary model per game, which is not
  part of the game's cost and never enters a rating.

| Key | Default | Meaning |
|---|---|---|
| `Reporter:Issue` | none | The issue number. Without it nothing runs. Set in the AppHost's user secrets. |
| `Reporter:Repository` | the repository `gh` finds from the working folder | `owner/name`, when the issue is in another repository. |
| `Reporter:Since` | the moment the reporter started | Only games that finished at or after it are reported. |
| `Reporter:DryRun` | `false` | Log the reports and post nothing. |
| `Reporter:PollSeconds` | `30` | Seconds between two looks at the broadcast. |
| `Arena:Reports:Model` | `claude-sonnet-4-6` | The model that writes the commentary; empty turns the commentary off. |
| `Arena:Reports:ReasoningEffort` | none | The model's reasoning effort for the commentary. |
| `Arena:Reports:Language` | `English` | The language of the commentary. |
| `Arena:Reports:CommentaryTimeout` | `00:02:00` | How long the commentary may take. |
| `Arena:Reports:AnalysisWait` | `00:10:00` | How long after a game ends the report waits for Stockfish. |
| `Arena:Reports:WorstMoves` | `5` | How many of the costliest moves the report lists. |
| `Arena:Reports:LinePlies` | `6` | Plies of the engine's line shown for each of them, before and after the move; `0` leaves the lines out. |

## Viewer-paid games

Viewers can pay a YouTube Super Chat to choose a game for the stream, for example `!g ca vs oa think`. The price comes from the owner's menu of models and is the smallest tier that covers the game's expected cost. With `Arena:Requests:RequireApiKeyModels` on (the default), paid games run only on your own API keys at Anthropic, OpenAI or DeepInfra, never on the Copilot subscription. A payment is either played or kept as credit, and nothing is refunded through Super Chat.

**What is in the app and what is not.** The intake, the price check, the payer ledger, the queue, the budget stop and the admin
page `/admin/requests` are in the app and work. The viewer-facing views were removed: the stage (`/broadcast`) shows no request
queue, menu or rejections (it names the payer in its status line while a requested game is on the board), and the public site has
no menu or price page. A viewer therefore cannot look up the menu or the prices in the app: you tell them in the stream description
or the chat. The owner is deferring the decision whether to bring those views back or to retire the feature, so use it as the
owner's own tool.

The owner's setup is in [docs/REQUESTS.md](docs/REQUESTS.md): the API keys, the provider spend limits, the YouTube OAuth steps, the menu, the tiers and the currency table, the viewer's rules to show on stream, and a recorded run on the fake profile. The fake profile runs the whole path offline with `dotnet run --project src/Chess.AppHost --launch-profile fake`, and the simulate form on `/admin/requests` sends a message through the same intake as YouTube. The broadcast runner plays the queue before the planned slots: see [BROADCAST.md §8](docs/BROADCAST.md#8-viewer-paid-requests-on-the-stream).

## Public results site

The results, head-to-head, games, tournaments and this one-page description are published as a static site on GitHub Pages
([ADR-013](docs/architecture/05-DECISIONS.md)). Nothing runs online: no server, no database and no script on the public side.
The live game stays on YouTube.

**The public URL is deployed by the `publish-site` GitHub Actions workflow** (`.github/workflows/publish-site.yml`). It builds
the site from the results archive in `results/` ([docs/RESULTS-ARCHIVE.md](docs/RESULTS-ARCHIVE.md)): it starts the API on the
fake profile, imports the archive (games and their rating snapshots), exports the site and deploys it. It runs on a push to
`main` that changes `results/`, the code that makes the site, or the workflow itself, and by hand (Actions, publish-site, Run
workflow). The site is the archive's ranking: it shows the archived games, without prompts or replies, and not the games in
your own database.

**One-time setup.** On GitHub: Settings → Pages → Source: *GitHub Actions*. Until you set it, the build job of the workflow
runs and the deploy job fails. The `deploy-pages` workflow deploys nothing; it only checks that `docs/index.html` still
assembles.

**What becomes public.** The archive holds only the moves and figures of finished rated games, no prompts, replies or
reasoning. Games that ended undecided (aborted: a cancelled tournament's queued games, a game cut off by a restart) are not on
the site, and neither are their attempts.

### Publishing from the app (advanced)

The app can also export the site of **your own database**, with prompts, replies, reasoning and costs, and push it to a branch.
This is not what serves the public URL: with the Pages source set to GitHub Actions, a branch is not served at all. Use it to
look at your own site (*Export*), or to host the export somewhere that serves a branch.

Open `/admin/site`. *Export* writes the site to `Arena:Site:ExportDirectory` (a folder the export made is emptied first; a
folder with other content is refused). *Publish* exports afresh and force-pushes the export to `Arena:Site:Branch` as one
commit, so the branch never grows a history. The app uses the `git` on your machine and its existing credentials; it stores
none. A failed step is shown on the page with git's message. `main` and your working tree are never touched, and the
publisher refuses to write the remote's default branch, `main`, `master`, or a branch whose last commit it did not make.
Everything in this export is public, including prompts, replies, reasoning and costs; no configuration or secrets are sent.

| Option (`Arena:Site:…`) | Default | Meaning |
|---|---|---|
| `Remote` | the `origin` of the repository the app runs from | Where to push. A local path also works. |
| `Branch` | `gh-pages` | The branch the in-app *Publish* force-pushes to. Never the remote's default branch, `main` or `master`. |
| `WorkDir` | a folder in the system temp directory | The publisher's own clone, deleted and recreated on each publish. Give it a folder of its own, outside the repository. |
| `ExportDirectory` | a folder in the system temp directory | Where the export is written, emptied before each export. Outside the repository, and not inside `WorkDir`. |
| `PublicUrl` | `https://<owner>.github.io/<repo>/`, derived from a GitHub remote | The address shown on the page, and the canonical address in each page of the export. |
| `AutoPublishMinutes` | `0` (off) | Publish every N minutes when the number of finished games has changed since the last publish. A restart does not publish by itself. |
| `YouTubeUrl` | unset | The "Watch live" link. Not shown when empty or not an http(s) address. |
| `SupportLinks` | none | Support links, each with a `Label` and a `Url`. Only http(s) links are shown. |
| `FullLogGames` | `300` | The newest this many games keep their engine log on the site. Older games say so instead of showing a log. |

### Results archive

Finished rated games can also live as files in `results/`. Anyone adds their games by pull request, and CI builds the
public site from the folder. Export your games with `POST /api/results/archive/export`, then follow
[Contribute your results](CONTRIBUTING.md#contribute-your-results).

## Benchmark your own model

Benchmark one model, or one model at one reasoning effort (`model@effort`, such as `fake-a@high` on the fake profile), against
the other models: 30 rated games against each opponent, colours alternating. By default the opponents are every enabled model
except the candidate's own model (at any effort and style), the random player included, and Copilot's `auto` model is never one.
The candidate may carry a prompt style too (`--candidate fake-a@high~think`), and so may each opponent. The result is a Markdown
report to share, and the same numbers as JSON. The `/benchmark` page runs the same benchmark with a progress view.
Your own model works too, behind any OpenAI-compatible endpoint (vLLM, Ollama, LM Studio).

With the fake profile running (`dotnet run --project src/Chess.AppHost --launch-profile fake`), this writes the report to
`~/benchmarks`:

```bash
scripts/benchmark.sh --candidate fake-a@high --out-dir ~/benchmarks
```

On Windows or in PowerShell 7, use `pwsh ./scripts/benchmark.ps1 -Candidate fake-a@high -OutDir ~/benchmarks`. For Copilot models,
run the default profile and use an id from `/api/models`. The scripts refuse to run under CI.

The guide covers the cost and how to cut it, configuring a custom model and keeping its key out of files, and how to read the
intervals: [docs/BENCHMARK.md](docs/BENCHMARK.md).

## Cost: AI credits per move

Copilot bills the models by tokens, in **AI credits**. Each move costs its input and output tokens at the model's token prices,
and each rejected attempt is billed the same way. The app shows the cost of every reply, game and estimate in AI credits, with a
US-dollar figure at `Arena:Cost:UsdPerAiCredit` (default **0.01 USD** per credit). Both are estimates. The app does not check the
rate against your invoice.

- **Where a game's figures come from.** A game's cost is the sum of its replies. Each reply uses the credits the runtime reports
  for it; when the runtime reports none, the app prices the reply from the model's token prices. The game summary's *Basis*
  column says what it had: `reported` (the runtime reported every reply), `estimated` (the app priced at least one reply from
  token prices), `partial` (some replies had no cost), `unknown` (none had one), or `free` (the random side).
- **Unverified conversion.** The runtime reports usage in nano-AI units. The app assumes 1 AI unit = 1 AI credit. The owner's live
  run has not confirmed it yet; [`scripts/smoke-copilot.sh`](scripts/smoke-copilot.sh) prints the credits each request reports and the game's usage from `GET /api/games/{id}/usage`.
- **Estimates before you commit.** The tournament form, the benchmark page and the broadcast planner estimate the cost before
  anything is saved. The estimate is the expected moves per side (40) × the tokens per move × the model's prices. A model with
  stored moves uses its own average tokens per move; one without is assumed to use 700 input and 300 output tokens per move.
  A model whose prices are not listed shows an unknown cost, and the total leaves it out.
- **Premium requests.** A model that still reports a premium multiplier also gets a premium-request figure on the estimate forms.
  A model that does not shows that figure as unknown.
- **Cost never affects the ranking.** It is shown beside the score, and the rating formula leaves it out ([RATING.md §8](docs/RATING.md#8-what-is-deliberately-not-in-the-score)).
- `random` players and the `fake` profile cost nothing.
- `Arena:MaxConcurrentGames` (default 2) caps how many games run at once when they come from `POST /api/games` or a tournament. A broadcast plays one game at a time **outside** that cap, by decision (ADR-011). So a tournament running during a broadcast adds LLM requests on top of the broadcast's. Do not run both at once, or lower the tournament's concurrency.
- A gateway error that leaves a move without any reply (the Copilot runtime failed or is not connected) aborts the game instead of rating a forfeit, and a tournament or benchmark then starts no new game for 15 s, doubling up to 2 minutes (`Arena:TechnicalCooldown`, `Arena:MaxTechnicalCooldown`). See [RATING.md §2](docs/RATING.md#2-outcome-of-a-game).
- A game that reaches the 200-ply cap plays up to 100 moves a side, 2.5 times the estimate, because the estimate assumes a normal game length. Retries are billed too and are not in the estimate, so a real bill can be higher. The planning guide has the numbers: [docs/BROADCAST.md §2](docs/BROADCAST.md#2-cost).

Check the USD estimate on the planner before you run a day.

## Data

Everything is in PostgreSQL: games, every move, every LLM attempt with its prompt and reply, tournaments and benchmark runs, the rating history (`rating_snapshots`), and broadcast schedules and slots.

- The default profile keeps the data in the Docker named volume **`chess-arena-pg`**, so it survives restarts of the app and of the container.
- The leaderboard is computed from the stored games, never stored. The API keeps the last computation in memory (not in the database) and replaces it as soon as a rated game finishes or a move gets its Stockfish annotation, so a read always shows the numbers of the games as they are now. Every number on screen can be reproduced from the games table. The rating history chart (`/api/ratings/history`) sends at most 200 points per model, thinned at a fixed stride and always including each model's first and latest snapshot.
- The `fake` profile and the tests use an in-memory store. Its data is gone when the app stops.
- To use an existing PostgreSQL instead of the container, set the AppHost connection string `ConnectionStrings:chess` in the AppHost user secrets. No container is started then.

## Configuration

The API reads its settings from `src/Chess.Api/appsettings.json` and from the usual .NET sources (environment variables, user secrets). These are the defaults in that file; later sections of this README describe the other `Arena:` keys where they matter.

| Key | Default | Meaning |
|---|---|---|
| `Llm:Provider` | `Copilot` | `Fake` is what the `fake` profile sets. |
| `Database:Provider` | `PostgreSQL` | `InMemory` is what the `fake` profile sets. |
| `Arena:MaxConcurrentGames` | `2` | Games running at once from `POST /api/games` and tournaments. Broadcast is outside it ([Cost](#cost-ai-credits-per-move)). |
| `Arena:MaxAttemptsPerMove` | `3` | Attempts a side gets per move before it forfeits. |
| `Arena:MaxPlies` | `200` | A game that reaches it is adjudicated. |
| `Arena:MoveTimeoutSeconds` | `180` | A longer reply is a rejected attempt of kind `timeout`. |
| `Arena:ShowAutoModel` | `false` | Show Copilot's `auto` model in the pickers. |
| `Arena:Cost:UsdPerAiCredit` | `0.01` | The dollar figure shown beside AI credits. |
| `Analysis:StockfishPath` | empty | Empty means look for Stockfish on `PATH`. |
| `Analysis:Depth` | `12` | Stockfish search depth. |
| `Arena:Reports:*`, `Reporter:*` | see the table | The game reports ([Game reports on GitHub](#game-reports-on-github)). |
| `Arena:Anthropic:KeyFolder` | `llm-chess-arena` in the user's local application data | Where the key saved on the Providers page is kept (`anthropic.key`, encrypted with Data Protection, next to its `keys` folder). Outside the repository. |
| `Arena:Anthropic:BaseUrl` | `https://api.anthropic.com` | The Anthropic API the key is checked against. |
| `Arena:Anthropic:Prices:<model id>:UsdPerMillionInput` and `:UsdPerMillionOutput` | built-in table | The price of a model the built-in table lacks or has wrong. Both values are needed. |
| `Arena:AllowedOrigins` | none | Extra origins the [403 guard](#troubleshooting-the-health-states) accepts. |

Secrets (the Copilot token, PostgreSQL password) are AppHost secret parameters; none belongs in a file. An Anthropic key is typed on the Providers page and kept encrypted in your user folder, outside the repository.

## API

The API listens on <http://127.0.0.1:5080> and every route is under `/api`. The web app uses nothing else, so anything the UI does you can do with `curl`. Requests from another site are refused ([403 `Cross-origin request rejected`](#troubleshooting-the-health-states)).

| Area | Routes |
|---|---|
| Games | `POST /api/games`, `GET /api/games`, `GET /api/games/{id}`, `GET /api/games/{id}/events` (SSE), `GET /api/games/{id}/pgn`, `GET /api/games/{id}/usage`, `POST /api/games/{id}/report` (the report of a decided game as Markdown; 409 while the result is undecided or Stockfish has not scored every move), `DELETE /api/games/{id}` |
| Tournaments | `POST` and `GET /api/tournaments`, `GET` and `DELETE /api/tournaments/{id}` |
| Benchmarks | `POST` and `GET /api/benchmarks`, `GET /api/benchmarks/{id}`, `GET /api/benchmarks/{id}/report`, `POST /api/benchmarks/{id}/cancel` |
| Ratings | `GET /api/ratings`, `/api/ratings/history`, `/api/ratings/matrix`, `/api/ratings/pairwise`, `/api/results/breakdown` |
| Anthropic key | `GET /api/anthropic` (saved or not, model count, never the key), `PUT /api/anthropic` (`{"apiKey": "…"}`, checked before it is saved), `POST /api/anthropic/refresh`, `DELETE /api/anthropic` |
| Catalog and status | `GET /api/models`, `/api/prompt-styles`, `/api/status`, `/api/attempts`, `/api/cost/inputs` |
| Broadcast | `POST /api/broadcast/plan`, `POST` and `GET /api/broadcast/schedules`, `GET` and `DELETE /api/broadcast/schedules/{id}`, `PUT …/slots`, `POST …/start`, `…/pause`, `…/resume`, `…/stop`, `GET /api/broadcast/now` |
| Viewer requests | `GET /api/requests/menu`, `/quote`, `/queue`, `POST /api/requests/simulate` (Mock mode only), `POST /api/requests/{id}/cancel` (see [Viewer-paid games](#viewer-paid-games)) |
| Results archive | `POST /api/results/archive/export`, `GET /api/results/archive/status` |

`/health` and `/alive` are at the root. This table lists the routes in the code; the request and response shapes are the DTOs in `src/Chess.Api/Contracts`.

## Troubleshooting: the `/health` states

`/health` reports three integrations. `/api/status` returns the same states as JSON: `copilot` is the gateway's own state (`Ready`, `Fake`, `NotAuthenticated` or `Unavailable`), `database` is the database check, and `stockfish` is `available` or `absent`. The app keeps running in every state: a missing Copilot login only disables LLM players.

```bash
curl -s http://127.0.0.1:5080/api/status
curl -s http://127.0.0.1:5080/health
```

| Check | State | Meaning and what to do |
|---|---|---|
| `copilot` | `Ready` (Healthy, *Signed in as …*) | LLM players are available. |
| `copilot` | `Fake` (Healthy) | The `fake` profile is running. No Copilot is used. |
| `copilot` | `NotAuthenticated` (Degraded, *Not authenticated*) | Run `copilot` in a terminal and log in, then restart the AppHost. Until then only `random` plays, and `/api/models` answers with a `Warning` header. |
| `copilot` | `Unavailable` (Degraded, *Copilot runtime is starting*) | The runtime starts in the background, so the API answers at once. Wait until it reports Ready or says why it could not start. |
| `copilot` | `Unavailable` (Degraded, *Copilot runtime unavailable: …*) | The runtime could not start. The detail names the cause. Check that the Copilot CLI is installed, or the path in `Copilot:CliPath`. A game with an LLM side is refused with a 503 that says to run `copilot` and log in. |
| `database` | Healthy, *ready* | Migrations ran. |
| `database` | Degraded, *migrating* | Wait a few seconds; the app is applying migrations on start. |
| `database` | Unhealthy, with the error message | PostgreSQL is not reachable or the migration failed. Check that Docker is running (default profile) and read the error in the Aspire dashboard. |
| `stockfish` | Healthy, *available* | Move quality is computed for finished games. `/api/status` reports `"stockfish": "available"`. |
| `stockfish` | Degraded, *binary does not work — move quality disabled: …* | A binary is configured or on `PATH`, but it could not start or did not answer the UCI handshake in time. The detail names the cause. Check `Analysis:StockfishPath` points at a Stockfish (or another UCI engine). `/api/status` reports `"stockfish": "degraded"`. |
| `stockfish` | Healthy, *absent — move quality disabled* | Normal without Stockfish. `/api/status` reports `"stockfish": "absent"`. Install it, or set `Analysis:StockfishPath`. |

The Copilot check is never Unhealthy, and `/health` answers HTTP 200 even when a check is Degraded. Tell the states apart by the `status` field of each check, not by the HTTP code.

**403 `Cross-origin request rejected`.** The API and the web app refuse any request whose `Origin` header names another site, or whose `Sec-Fetch-Site` is `cross-site` (ADR-006, amended). A browser sends those headers when a page on another site makes the call. A 403 therefore means a foreign page reached the app through your browser, not that the app is broken. Open the arena at <http://localhost:5070> or <http://127.0.0.1:5070>. To allow another origin of your own, add it to `Arena:AllowedOrigins` in the API's configuration. Requests with no `Origin` header, such as `curl`, are allowed.

**403 `Host rejected`.** The same guard refuses a request whose `Host` header is not the arena's own: `localhost`, `127.0.0.1` or `[::1]` (on port 5070 for the web app, 5080 for the API), the API's service name `api`, or the host of an `Arena:AllowedOrigins` entry. This stops DNS rebinding, where a page on `attacker.example:5080` is pointed at 127.0.0.1 and reads the API as if it were its own site. If you reach the arena through another name (a hosts-file alias, a tunnel), add that origin to `Arena:AllowedOrigins`; its host is then accepted too.

### Troubleshooting: what the web app shows when the API is away

The web app (port 5070) asks the API (port 5080) for everything it shows. When the API stops, is restarting or hangs, the pages keep working and say so in plain words; none of this needs a reload.

| You see | What it means and what to do |
|---|---|
| The status strip says *The arena API is not answering. Checking again shortly.* (or *…answered with an error…*) | The API did not answer the strip's last check. The strip asks again every 10 seconds and shows the three services again as soon as the API answers. Start the API, or check its log, if it stays. |
| A page shows *Could not load …: The arena API is not answering right now. This page tries again on its own.* | The web app stopped calling the API for a while after repeated failures (a circuit breaker), and the page you opened asked during that time. Lists, tournaments, benchmarks and the request queue ask again every few seconds, keep the last figures they had, and clear the message by themselves once the API answers. The Games page and the replay load once: open them again. |
| *The arena API took too long to answer.* | A call went unanswered for longer than the timeout (60 seconds a try, 150 seconds in all). The page keeps what it had and, where it polls, asks again. |
| *The tournament was not created: …* (also for a benchmark) | The text after the colon is the reason the API gave, for example that the concurrency is above `Arena:MaxConcurrentGames`. Creating something is **not** retried automatically, so a late failure cannot create it several times: check the list before you press the button again. The concurrency starts on 1; raise it up to `Arena:MaxConcurrentGames` (2 by default). |
| *Page not found* inside the normal layout, with a link to Results | The address does not exist (the HTTP status is 404). Use the navigation or the link. |
| *Something went wrong on this page* with a *Reload the page* button | A page threw an unexpected error. The rest of the app is unaffected; pick another page, or reload. |
| A bar at the bottom of the window: *The arena stopped responding on this page. Reload* | The browser lost its live connection to the web app, for example because the web app restarted. Reload the page. |

Each page shows its own *Loading …* line first: the web app does not wait for the API before it sends a page. A live game that goes quiet for 45 seconds (the API sends a heartbeat every 15) reconnects on its own.

## Project layout

```
src/
  Chess.AppHost/          Aspire composition root: PostgreSQL, Chess.Api, Chess.Web
  Chess.ServiceDefaults/  kernel: OpenTelemetry, /health and /alive, problem details (no domain)
  Chess.Engine/           pure chess rules: FEN, SAN, legal moves, status, PGN
  Chess.Llm/              ILlmGateway, CopilotLlmGateway, FakeLlmGateway (the only project that references the Copilot SDK)
  Chess.Analysis/         IMoveQualityAnalyzer, IPositionAnalyzer (one position: its score and the engine's line), Stockfish (UCI) and no-op analyzers
  Chess.Rating/           pure rating mathematics (docs/RATING.md): no I/O, no clock, no EF
  Chess.Api/              the one service: players, game runner, tournaments, benchmarks, results and the results archive, broadcast, viewer requests, cost (usage), persistence, endpoints
  Chess.Reporter/         the game reporter: its own process, comments on a GitHub issue after each broadcast game; reads the API over HTTP, posts with `gh`
  Chess.Web/              Blazor Web App (interactive server rendering): the UI, the public site export and its publishing; talks to the API over HTTP only
tests/
  Chess.Engine.Tests/  Chess.Rating.Tests/  Chess.Llm.Tests/  Chess.Api.Tests/  Chess.Web.Tests/  Chess.Reporter.Tests/
  Chess.E2E/              Playwright journeys on the fake profile (see Tests and CI)
results/                  the results archive: one JSON file per rated game; the public site is built from it
docs/
  RATING.md  RESULTS-ARCHIVE.md  BROADCAST.md  REQUESTS.md  BENCHMARK.md  EVALS.md  architecture/
scripts/                  dev-setup.sh, setup-hooks.sh, smoke-copilot.sh, broadcast-smoke.sh, youtube-smoke.sh, benchmark.sh, benchmark.ps1
.github/workflows/        ci.yml, publish-site.yml, deploy-pages.yml
```

The allowed project references and the dependency budget are in [03-TARGET-ARCHITECTURE §2](docs/architecture/03-TARGET-ARCHITECTURE.md).

## Tests and CI

```bash
dotnet build Chess.sln -warnaserror
dotnet test Chess.sln
```

`dotnet test Chess.sln` runs every test project, the browser journeys included, so it needs a Chromium for the journeys (below). Read
the result per project: each prints `Passed!` or `Failed!` with its Failed, Passed and Skipped counts, and any Failed above 0 is a
failure. This README gives no totals, because they went stale with every pull request.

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

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) runs on every pull request and on pushes to `main`. It has seven jobs; a run on a pull request is cancelled by a newer push, and every job has a timeout:

- **build and test**: `dotnet build Chess.sln -warnaserror`, then the unit tests (the `Chess.E2E` filter above) with Stockfish installed, with the results uploaded. It needs no browser.
- **secret scan (gitleaks)**: gitleaks over every commit reachable from `HEAD`.
- **kernel size guard**: `Chess.ServiceDefaults` stays at or below 400 lines of C#.
- **Copilot SDK only in Chess.Llm**: no other project may reference `GitHub.Copilot.SDK`, and no code outside `Chess.Llm` may use a `GitHub.Copilot` namespace.
- **solution and AppHost**: every project is in `Chess.sln`, and every web project is registered in the AppHost.
- **end-to-end journeys**: builds `tests/Chess.E2E`, installs Chromium with its system dependencies, and runs the six journeys.
- **PostgreSQL tests and model drift**: a `postgres:17` service container, the model check above, and the PostgreSQL tests with `ARENA_TEST_POSTGRES` set.

Two other workflows run on `main`, not on pull requests: [`publish-site.yml`](.github/workflows/publish-site.yml) builds and deploys the public site (see [Public results site](#public-results-site)), and [`deploy-pages.yml`](.github/workflows/deploy-pages.yml) only checks that the one-page description (`docs/index.html`) still assembles; it deploys nothing.

The live Copilot check is a script for the owner, not a CI job, because every move is billed in AI credits: [`scripts/smoke-copilot.sh`](scripts/smoke-copilot.sh) plays one game against a model and refuses to run under CI.

## Documentation

- [docs/RATING.md](docs/RATING.md): the published rating formula and its test vectors.
- [docs/BROADCAST.md](docs/BROADCAST.md): the 24 h channel runbook.
- [docs/REQUESTS.md](docs/REQUESTS.md): viewer-paid games: the owner's keys, spend limits, YouTube sign-in, menu and prices.
- [docs/BENCHMARK.md](docs/BENCHMARK.md): benchmarking a model: options, cost, your own endpoint, and reading the report.
- [docs/EVALS.md](docs/EVALS.md): the AI evals and the live smoke test.
- [docs/RESULTS-ARCHIVE.md](docs/RESULTS-ARCHIVE.md): the results archive: the game file, the checks and how the public site is built from it.
- [docs/architecture/](docs/architecture/): the architecture: current state, target architecture, migration plan, decisions and the atomic task list.
- [CLAUDE.md](CLAUDE.md): the working rules and invariants for contributors and coding agents.
- [CHANGELOG.md](CHANGELOG.md): what changed in each release.

## Contributing and license

See [CONTRIBUTING.md](CONTRIBUTING.md) for the pull request workflow and the checks to run. Please read the [Code of Conduct](CODE_OF_CONDUCT.md).

Released under the [MIT License](LICENSE).

---

[![CI](https://github.com/konradcinkusz/llm-multi-agent-chess/actions/workflows/ci.yml/badge.svg)](https://github.com/konradcinkusz/llm-multi-agent-chess/actions/workflows/ci.yml "CI workflow") [![License: MIT](https://img.shields.io/github/license/konradcinkusz/llm-multi-agent-chess)](LICENSE "MIT license") [![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/download "Built on .NET 10")
