# Prompt styles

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
| `deep-strategy` | as `strategy`, plus the prior candidate comparison and an explicit re-plan trigger, with the last three deep decisions | first compare the opponent's actual move with the prediction, challenge three legal candidates with a likely reply and risk for each, then write `Strategy:`, `Candidates:`, `Plan:`, `Expect:`, `Watch:`, `Trigger:` and `Move:` | one per move |

Board, think, strategy and deep-strategy open one conversation per move. Each of their prompts already carries the whole game, so one conversation per
game would resend every earlier prompt. No style gets engine help: nothing says what is attacked, hanging or best, so a style
measures the model, not Stockfish. The notes of `strategy` are the model's own text, carried by the player: each note is cut at
250 characters, and a strategy the model does not restate is kept. Deep strategy keeps the same core limits, allows 600
characters for `Candidates:`, retains omitted structured fields and bounds its journal to three earlier decisions.

A style costs what its prompt and reply cost. `think` writes more output tokens: on the fake profile it averaged about 43
output tokens a move, against about 13 for `classic`, and `strategy` about 71. Deep strategy deliberately has a larger
deliberation budget, currently estimated at 3 400 input and 1 800 output tokens per move until observed history is available.
The cost estimate uses the player's own token history when it has any, else its model's, and it says which one it used.

Every page that starts games has a style picker: Play (one per side), Tournaments and the broadcast planner (a multi-select,
so every chosen model plays every chosen style), and Benchmark (one for the candidate, one for the opponents). To compare
styles, run a tournament with two of them and read **Prompt styles compared** on the Results page, or benchmark a styled
candidate. The method and a recorded fake run are in [BENCHMARK.md §8](BENCHMARK.md#8-prompt-styles-candidates-and-opponents).
