# Cost: AI credits per move

Copilot bills the models by tokens, in **AI credits**. Each move costs its input and output tokens at the model's token prices,
and each rejected attempt is billed the same way. The app shows the cost of every reply, game and estimate in AI credits, with a
US-dollar figure at `Arena:Cost:UsdPerAiCredit` (default **0.01 USD** per credit). Both are estimates. The app does not check the
rate against your invoice.

- **Where a game's figures come from.** A game's cost is the sum of its replies. Each reply uses the credits the runtime reports
  for it; when the runtime reports none, the app prices the reply from the model's token prices. The game summary's *Basis*
  column says what it had: `reported` (the runtime reported every reply), `estimated` (the app priced at least one reply from
  token prices), `partial` (some replies had no cost), `unknown` (none had one), or `free` (the random side).
- **Unverified conversion.** The runtime reports usage in nano-AI units. The app assumes 1 AI unit = 1 AI credit. The owner's live
  run has not confirmed it yet; [`scripts/smoke-copilot.sh`](../scripts/smoke-copilot.sh) prints the credits each request reports and the game's usage from `GET /api/games/{id}/usage`.
- **Estimates before you commit.** The tournament form, the benchmark page and the broadcast planner estimate the cost before
  anything is saved. The estimate is the expected moves per side (40) × the tokens per move × the model's prices. A model with
  stored moves uses its own average tokens per move; one without is assumed to use 700 input and 300 output tokens per move.
  A model whose prices are not listed shows an unknown cost, and the total leaves it out.
- **Premium requests.** A model that still reports a premium multiplier also gets a premium-request figure on the estimate forms.
  A model that does not shows that figure as unknown.
- **Cost never affects the ranking.** It is shown beside the score, and the rating formula leaves it out ([RATING.md §8](RATING.md#8-what-is-deliberately-not-in-the-score)).
- `random` players and the `fake` profile cost nothing.
- `Arena:MaxConcurrentGames` (default 2) caps how many games run at once when they come from `POST /api/games` or a tournament. A broadcast plays one game at a time **outside** that cap, by decision (ADR-011). So a tournament running during a broadcast adds LLM requests on top of the broadcast's. Do not run both at once, or lower the tournament's concurrency.
- A gateway error that leaves a move without any reply (the Copilot runtime failed or is not connected) aborts the game instead of rating a forfeit, and a tournament or benchmark then starts no new game for 15 s, doubling up to 2 minutes (`Arena:TechnicalCooldown`, `Arena:MaxTechnicalCooldown`). See [RATING.md §2](RATING.md#2-outcome-of-a-game).
- A game that reaches the 200-ply cap plays up to 100 moves a side, 2.5 times the estimate, because the estimate assumes a normal game length. Retries are billed too and are not in the estimate, so a real bill can be higher. The planning guide has the numbers: [BROADCAST.md §2](BROADCAST.md#2-cost).

Check the USD estimate on the planner before you run a day.
