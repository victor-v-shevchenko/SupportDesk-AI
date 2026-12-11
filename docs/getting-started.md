# Getting started

The fastest way to see the app is the README's [quick start](../README.md#quick-start): Docker Compose with the fake provider, with no API key and no Ollama. This page covers the rest: the dev container, real model providers, larger local models and telemetry. The full command list, including tests and the evaluation, is the table in [CLAUDE.md](../CLAUDE.md#commands).

- [Prerequisites](#prerequisites)
- [Stopping and resetting](#stopping-and-resetting)
- [Dev container (VS Code)](#dev-container-vs-code)
- [Switching providers](#switching-providers)
- [Larger local models](#larger-local-models)
- [Traces, metrics and logs](#traces-metrics-and-logs)

## Prerequisites

Every path needs Docker and a copy of the settings file:

```bash
git clone https://github.com/victor-v-shevchenko/SupportDesk-AI.git
cd SupportDesk-AI
cp .env.example .env    # then set POSTGRES_PASSWORD to any value
```

Run one path at a time: Docker Compose and the dev container both use ports 4200, 5080 and 5432.

## Stopping and resetting

Data is kept in the `pgdata` volume. Docker Compose and the dev container share it, so a reset clears both:

```bash
docker compose down       # stops the app, keeps the data
docker compose down -v    # DESTRUCTIVE: also deletes the database volume and everything in it
```

PostgreSQL applies `POSTGRES_PASSWORD` only when it creates the volume. After changing it in `.env`, the API can't sign in to the old database until you run `docker compose down -v` (which deletes the data). The next start creates and seeds a new database.

## Dev container (VS Code)

1. Open the folder in VS Code and run **Dev Containers: Reopen in Container**. It starts the dev container and the database, and restores the .NET tools, NuGet and npm packages and the Playwright browser
2. Start the API with the fake model:
   ```bash
   AI__Chat__Provider=Fake AI__Embeddings__Provider=Fake Retrieval__MinSimilarity=0 dotnet run --project src/SupportDesk.Api
   ```
3. In a second terminal: `npm --prefix web start`, then open http://localhost:4200

The fake provider plays the scripted answers in `tests/fixtures/fake-scenarios.json`, the same ones as in the Docker Compose quick start. `Retrieval__MinSimilarity=0` is needed because the fake embeddings are hashes: at the default 0.5 every chunk is dropped and replies cite nothing.

## Switching providers

| Provider | Dev container (`dotnet run`) | Docker Compose (`.env`) |
| --- | --- | --- |
| Ollama (the default; free and local) | Install [Ollama](https://ollama.com) on the host, `ollama pull qwen2.5:1.5b` and `ollama pull mxbai-embed-large`, then `dotnet run --project src/SupportDesk.Api` | `AI_CHAT_PROVIDER=Ollama`, `AI_EMBEDDINGS_PROVIDER=Ollama`, with the same two models pulled on the host. Or Ollama in a container: `docker compose --profile ollama up -d ollama`, `docker compose exec ollama ollama pull qwen2.5:1.5b`, the same for `mxbai-embed-large`, and `OLLAMA_ENDPOINT=http://ollama:11434` |
| Anthropic chat | `dotnet user-secrets set AI:Anthropic:ApiKey <key> --project src/SupportDesk.Api`, then `AI__Chat__Provider=Anthropic` | `AI_CHAT_PROVIDER=Anthropic`, `ANTHROPIC_API_KEY=<key>` |
| OpenAI chat or embeddings | `AI:OpenAI:ApiKey` in user secrets, `AI__Chat__Provider=OpenAI AI__Chat__Model=<model>` and/or `AI__Embeddings__Provider=OpenAI` | `AI_CHAT_PROVIDER=OpenAI` with `AI_CHAT_MODEL=<model>`, and/or `AI_EMBEDDINGS_PROVIDER=OpenAI`; `OPENAI_API_KEY=<key>` |
| Voyage embeddings | `AI:Voyage:ApiKey` in user secrets, `AI__Embeddings__Provider=Voyage` | `AI_EMBEDDINGS_PROVIDER=Voyage`, `VOYAGE_API_KEY=<key>` |

- Chat and embeddings are chosen separately, so Anthropic chat with local Ollama embeddings works
- Startup embeds the articles, so with Ollama embeddings the API stops at startup unless `mxbai-embed-large` is pulled. Changing the embedding model re-embeds the articles at startup
- On a Linux host without Docker Desktop, Ollama listens only on 127.0.0.1, which containers can't reach: start it with `OLLAMA_HOST=0.0.0.0`
- Keys never go in `appsettings.json`. The dev container keeps `ANTHROPIC_API_KEY` out of its environment so Claude Code doesn't pick it up, which is why `dotnet run` uses user secrets
- A hosted model needs its price in `AI:Pricing` for the cost readout and the daily spending limit to count it ([PLAN.md 6.6](../PLAN.md#66-usage-and-cost))
- Every setting is in [PLAN.md 6.1](../PLAN.md#61-providers-and-config)

## Larger local models

Larger local models need longer timeouts on CPU. The commands for `qwen2.5:7b` and `qwen3:8b` (the local model that calls the reply's tools) are in [CLAUDE.md](../CLAUDE.md#commands); the timeouts are explained in [PLAN.md 6.5](../PLAN.md#65-retries-and-timeouts). How these models did on the evaluation is in [testing.md](testing.md#evaluation).

## Traces, metrics and logs

`docker compose --profile telemetry up -d telemetry` starts the .NET Aspire dashboard, and `OTEL_EXPORTER_OTLP_ENDPOINT=http://telemetry:18889` (in `.env` for Docker Compose, or in front of `dotnet run` in the dev container) makes the API send it traces, metrics and logs. Open http://localhost:18888:

- **Traces:** follow a reply from the HTTP request through retrieval, each model call and tool call, down to the SQL
- **Metrics:** counters for model calls, tokens and cost by feature and model, errors by code, injection-guard hits, tool calls and follow-up proposals, plus Microsoft.Extensions.AI's token usage and operation duration and ASP.NET Core's request metrics. They export every 60 seconds; `OTEL_METRIC_EXPORT_INTERVAL=5000` (milliseconds) makes it faster locally
- **Structured logs:** the app's log lines with their placeholders (`TicketId`, `ReplyRunId`, ...) as attributes; each line links to the trace of the request that wrote it

Without the variable nothing is exported. Traces hold IDs, counts, codes and token usage, metrics hold counts and codes, and logs hold messages with IDs, counts and codes; none holds ticket, prompt or reply text, and logged exceptions are exported as their type only, unless `Telemetry__CaptureMessageContent=true`. What each signal holds, and why, is in [architecture.md](architecture.md#telemetry) and [PLAN.md 14](../PLAN.md#14-telemetry).
