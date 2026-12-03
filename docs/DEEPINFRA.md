# Models on DeepInfra

DeepInfra serves many open and hosted models behind an OpenAI-compatible endpoint. The arena reaches it as a **custom model**
with `ProviderType` `openai`: one `Arena:CustomModels` entry per model. The gateway code is in
[src/Chess.Llm/README.md](../src/Chess.Llm/README.md) (custom models), the key handling and the viewer menu are in
[REQUESTS.md](REQUESTS.md) section 1, and benchmarks against a custom model are in [BENCHMARK.md](BENCHMARK.md) section 4.

## What can run

The arena plays chess by sending a text prompt and reading a text reply, over the `chat-completions` wire API. So only the
**text (LLM) models** of DeepInfra can play. These cannot:

- embedding models (Qwen3-Embedding, BAAI bge, sentence-transformers, e5, gte, and the like);
- image, video, speech-to-text and text-to-speech models;
- classifiers such as Llama-Guard-4-12B, which answer "safe" or "unsafe" and never a move.

A model that is not on the endpoint's `/v1/openai/models` list cannot be used either. DeepInfra's catalogue changes often, so the
list below is a snapshot, not a promise.

> **Status of this list.** It was copied from the owner's listing of the endpoint, which was summarised by a model, so a single
> id may be missing or wrong. It was **not** checked against the live endpoint when it was written (the build environment had no
> route to `api.deepinfra.com`), and **none of these models has been played in the arena**. Before a long run, read the
> current ids at <https://deepinfra.com/models> and play one short game per model.

## Text models in the snapshot

The `Model` field of an entry takes the id exactly as the endpoint lists it (usually `vendor/Name`). The names below are the
families and versions of the snapshot, not ids.

| Vendor | Models |
|---|---|
| DeepSeek | V3, V3.1, V3.2, R1-0528, V4-Flash, V4-Flash-0731, V4-Pro, V4-Pro-0813, V4.1-Flash, V4.1-Flash-1017 |
| Qwen | Qwen3 14B, 32B, 30B-A3B, 235B-A22B-Instruct-2507, Next-80B-A3B, Coder-480B-A35B-Turbo; Qwen3.5 9B, 27B, 35B-A3B, 397B-A17B; Qwen3.6 27B, 35B-A3B; Qwen3.7-Max; Qwen3.8 Max, 27B, Flash; Qwen4-Max; Qwen2.5-72B-Instruct |
| Meta | Llama-3.3-70B-Turbo, Llama-3.1-8B-Turbo, Llama-4-Scout-17B-16E, Muse-Glimmer-30B |
| Google | Gemini 2.5 flash and pro; Gemini 3.1 flash-lite and pro; Gemini 3.5-flash; Gemini 3.7-flash; Gemma 3 4b, 12b, 27b; Gemma 4 26B-A4B, 31B, 31B-turbo, 31B-Ultra |
| Anthropic | claude-haiku-4-5, sonnet-4-6, sonnet-5, sonnet-5-5, opus-4-7, opus-4-8, opus-5, opus-5-5, fable-5 |
| OpenAI | gpt-oss-20b, gpt-oss-120b, gpt-oss-120b-Ultra |
| Moonshot (Kimi) | K2.6, K3, K3.1-Pro |
| Z.ai (GLM) | GLM-4.6, 4.7, 5.2, 5.3, 5.3-Flash |
| MiniMax | MiniMax-M3 |
| Xiaomi MiMo | V2.6-Pro, V2.6-Flash |
| NVIDIA | Nemotron-3-Ultra-550B, Nemotron-3-Super-120B, Nemotron-3.5-Lightning |
| Mistral | Mistral-Small-24B-2501, Mistral-Small-3.2-24B, Mistral-Nemo |
| Microsoft | phi-4 |
| ByteDance | Seed-2.0 pro, Seed-2.0 code |
| Tencent | Hy4, Hy4-flash |
| inclusionAI | Ling-3.0-flash |
| Thinking Machines | Inkling-2-Mini, Inkling-2-Small, Inkling-Small |
| RadixArk | DaisyRose-27B |
| Sao10K | Euryale-v2.2, Lunaris-v1-Turbo |

Vision-language variants in the same listing (DeepSeek V4-Flash-Vision-Exp, Qwen3-VL 30B-A3B and 235B-A22B, Nemotron-3.5-Super-VL,
Ling-3.0-flash-VL, LingSante-3.1-air-VL) accept text too, but the arena sends no image, so they gain nothing from the vision part.
They are left out of the table.

Models that **reason** (R1, the thinking variants of Qwen, Kimi, GLM and gpt-oss) may return their thinking in a separate field or
inside the reply, and they cost many output tokens per move. Check one game before you queue a series, and read the cost
figures in the game's usage summary ([COST.md](COST.md)).

## Add one model

Each model is one entry at its own index. The Id is yours (no `@`, no spaces, unique, not the id of a Copilot model). The
commands are the ones from [REQUESTS.md](REQUESTS.md) section 1, with DeepInfra's values:

```bash
dotnet user-secrets set --project src/Chess.AppHost "Arena:CustomModels:0:Id" deepinfra-main
dotnet user-secrets set --project src/Chess.AppHost "Arena:CustomModels:0:ProviderType" openai
dotnet user-secrets set --project src/Chess.AppHost "Arena:CustomModels:0:BaseUrl" "https://api.deepinfra.com/v1/openai"
dotnet user-secrets set --project src/Chess.AppHost "Arena:CustomModels:0:Model" "<id exactly as the endpoint lists it>"
dotnet user-secrets set --project src/Chess.AppHost "Arena:CustomModels:0:UsdPerMillionInput" "<price from deepinfra.com/models>"
dotnet user-secrets set --project src/Chess.AppHost "Arena:CustomModels:0:UsdPerMillionOutput" "<price from deepinfra.com/models>"
dotnet user-secrets set --project src/Chess.AppHost "Parameters:custom-model-deepinfra-main-key" "<your-deepinfra-key>"
```

- The key comes only from the secret parameter `custom-model-<Id>-key`. A plain `ApiKey` stops the AppHost.
- `WireApi` defaults to `chat-completions`, which DeepInfra's OpenAI-compatible endpoint serves.
- The price pair is needed for a model on the viewer menu, and for a cost figure in a benchmark estimate. Without it the model
  still plays an ordinary game, but it is left out of the menu and counted as "without a price" in an estimate.
- Several models share one DeepInfra key, but each entry needs its own secret parameter, named after its own Id.

Then start the app with the default profile (it needs Docker) and check that the model is listed:

```bash
curl -s http://127.0.0.1:5080/api/models | jq -r '.[] | select(.custom) | .id'
```

The `fake` profile lists the entry and serves it with `FakeLlmGateway`, so it proves the configuration but sends nothing to
DeepInfra.

## Benchmark a DeepInfra model

A custom model is a normal candidate or opponent: `scripts/benchmark.sh --candidate deepinfra-main --out-dir ~/benchmarks`
(options in [BENCHMARK.md](BENCHMARK.md)). The benchmark plays real games on your key, so it bills DeepInfra. The scripts refuse
to run under CI.
