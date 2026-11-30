# Troubleshooting

## The `/health` states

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

## What the web app shows when the API is away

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
