# Architecture and design decisions

This page explains how SupportDesk AI is put together and why. [PLAN.md](../PLAN.md) is the full design and the source of truth: every section below links to the part of it that holds the details, the edge cases and the tests that pin them down.

- [Components](#components)
- [One suggested reply, end to end](#one-suggested-reply-end-to-end)
- [One pipeline for every model call](#one-pipeline-for-every-model-call)
- [Why retries live in middleware](#why-retries-live-in-middleware)
- [Streaming and citations](#streaming-and-citations)
- [Proposals, not actions](#proposals-not-actions)
- [Prompt-injection defenses](#prompt-injection-defenses)
- [Token budget and request limits](#token-budget-and-request-limits)
- [Telemetry](#telemetry)
- [Decisions and trade-offs](#decisions-and-trade-offs)

## Components

```mermaid
flowchart LR
    UI["Angular app (web/)<br/>signals, fetch + ReadableStream"]

    subgraph API["SupportDesk.Api"]
        EP["Endpoint groups<br/>rate limit, daily spending limit,<br/>problem details"]
        ROOT["Composition root<br/>provider adapters, options validation"]
        BG["Background services<br/>usage writer, proposal expiry"]
    end

    subgraph CORE["SupportDesk.Core"]
        SVC["Reply, summary and<br/>classification services"]
        GUARD["Injection signals,<br/>prompt builders, citation parser,<br/>output validation"]
        TOOLS["Reply tools<br/>lookup_order_status,<br/>propose_follow_up_task"]
        PIPE["Shared IChatClient pipeline<br/>(middleware chain)"]
        RET["Retrieval and<br/>embedding sync"]
    end

    subgraph DATA["SupportDesk.Data"]
        REPO["EF Core repositories,<br/>migrations, seeding,<br/>order lookup (orders.json)"]
    end

    DB[("PostgreSQL + pgvector")]
    CHAT["Chat providers<br/>Anthropic, OpenAI, Ollama, Fake"]
    EMB["Embedding providers<br/>Ollama, OpenAI, Voyage, Fake"]
    OTEL["OTLP exporter<br/>(optional Aspire dashboard)"]

    UI -- "HTTP/JSON, SSE" --> EP
    EP --> SVC
    SVC --> GUARD
    SVC --> RET
    SVC --> PIPE
    PIPE -- "tool loop" --> TOOLS
    PIPE --> CHAT
    PIPE -. "usage rows" .-> BG
    RET --> EMB
    RET --> REPO
    TOOLS --> REPO
    SVC --> REPO
    BG --> REPO
    REPO --> DB
    ROOT -. "registers" .-> PIPE
    API -. "traces, metrics, logs" .-> OTEL
```

| Project | Holds |
| --- | --- |
| `web/` | Angular app: standalone components, signals, `OnPush`. API calls live in services under `web/src/app/api/`; the reply stream is read with `fetch` and a `ReadableStream` |
| `src/SupportDesk.Api` | Thin Minimal API endpoint groups, the composition root (the only code that references provider SDKs), the background services (the `ModelCalls` writer and proposal expiry), the Voyage embedding client and the telemetry wiring |
| `src/SupportDesk.Core` | The services (reply, summary, classification, retrieval), the LLM pipeline and its middleware, prompt loading, the reply tools, the injection guard, the fake provider, and the app's activity source and metrics. It depends on `IChatClient`, `IEmbeddingGenerator` and repository interfaces, never on a provider SDK |
| `src/SupportDesk.Data` | EF Core, migrations, the pgvector mapping, repositories and seeding |
| `prompts/` | Versioned prompt files (`reply.v6.md`, `classify.v2.md`, `summary.v3.md` are the configured ones). A merged version is never edited |
| `seed/` | The fictional store's tickets, help articles and orders |
| `tools/EmbedFixtures` | Regenerates the committed embedding fixtures the tests and the evaluation use |

Full layout: [PLAN.md 2](../PLAN.md#2-architecture) and [3](../PLAN.md#3-repository-layout). Data model: [PLAN.md 4](../PLAN.md#4-data-model). API: [PLAN.md 5](../PLAN.md#5-api).

## One suggested reply, end to end

```mermaid
sequenceDiagram
    actor Agent as Support agent
    participant UI as Angular app
    participant API as Reply endpoint
    participant Reply as ReplyService
    participant Ret as Retrieval
    participant Pipe as Pipeline and tool loop
    participant Model as Chat provider
    participant DB as PostgreSQL

    Agent->>UI: Suggest reply
    UI->>API: POST /api/tickets/{id}/reply
    API->>API: rate limit, daily spending limit
    API->>Reply: start a reply run
    Reply->>Reply: injection signals decide which tools are offered
    Reply->>Ret: search with the ticket's query
    Ret->>DB: pgvector cosine search
    Reply->>Reply: number chunks [1]…[N], fit them to the token budget
    Reply->>Pipe: stream the prompt with the tools
    Pipe->>Model: model call
    Model-->>Pipe: tool call: lookup_order_status
    Pipe->>Pipe: look up the order (seed/orders.json), return the result as data
    Pipe->>Model: model call with the tool result
    Model-->>Pipe: tool call: propose_follow_up_task
    Pipe->>DB: save or update the proposal
    Pipe->>Model: model call with the proposal's ID
    Model-->>Pipe: streamed text
    Pipe-->>UI: SSE token and tool_call events
    Reply->>Reply: check the [n] markers against the sources
    Reply-->>UI: citations, usage, done
    Agent->>UI: Confirm a proposed follow-up
    UI->>API: POST /api/follow-ups/{id}/confirm
    API->>DB: create the task from the proposal (idempotent)
```

Every model call in that flow also writes one `ModelCalls` row (tokens, cost, latency, outcome) through a queue that a background service drains, so logging never slows the stream ([PLAN.md 6.6](../PLAN.md#66-usage-and-cost)).

## One pipeline for every model call

Every call, from any feature and to any provider, goes through one `IChatClient` chain built with `ChatClientBuilder` ([PLAN.md 6.2](../PLAN.md#62-middleware-order)). Outermost first:

```
RequestCapMiddleware          starts the request's token tally
FunctionInvokingChatClient    the tool loop (at most 3 rounds)
OpenTelemetryChatClient       one chat span per inner call; lets the tool loop emit execute_tool spans
TraceTagsMiddleware           adds the feature, prompt version, IDs and error code to that span
RequestCapCounterMiddleware   adds each inner call's tokens; refuses the next call once the request is over its cap
BudgetGuardMiddleware         estimates each call's input, refuses one over the limit, sets MaxOutputTokens
UsageLoggingMiddleware        one ModelCalls row per inner call: tokens, cost, latency, outcome
RetryTimeoutMiddleware        retries before the first streamed item; first-item, gap and total timeouts
ErrorMappingMiddleware        provider exceptions → typed exceptions; refusals → ModelRefusedException
provider IChatClient          Anthropic / OpenAI / Ollama / Fake
```

The order carries the design. Error mapping is innermost, so retries decide on typed exceptions, not on four SDKs' error types. Usage logging sits above retries, so a retried call is one row with its whole latency. The token cap is split around the tool loop because no single middleware can see both where a request starts and each call inside it. The telemetry client sits just under the tool loop, so each inner model call is one `chat` span, the same unit as a `ModelCalls` row, with retries inside it. A test walks the built chain and fails if the order changes.

## Why retries live in middleware

An HTTP resilience handler only sees requests and responses. A streamed reply can fail *inside* a 200 response, after some text has reached the user, and the handler can't tell those apart. So retries are an `IChatClient` middleware with one rule: a stream may be retried only until its first item (text or a tool call) has gone to the caller. Updates before that are held back, so a retry never shows anything from the failed attempt; after it, an error ends the stream. Provider SDK retries are turned off so nothing retries twice, and every timer runs on an injected `TimeProvider`, so the tests run them on a fake clock ([PLAN.md 6.5](../PLAN.md#65-retries-and-timeouts)).

## Streaming and citations

`POST /api/tickets/{id}/reply` streams server-sent events: `token`, `tool_call`, `citations`, `usage`, and exactly one `done` or `error` ([PLAN.md 7](../PLAN.md#7-streaming)). The client reads it with `fetch` and a `ReadableStream`, not `EventSource`, which reconnects on its own and would run the model again. The retrieved article chunks are numbered `[1]`…`[N]` in the prompt; after the stream the server parses the markers from the full text, maps valid ones to articles and reports the rest as `removed`, so a made-up `[9]` stays plain text in the UI instead of becoming a link ([PLAN.md 8](../PLAN.md#8-retrieval-and-citations)).

Classification is structured output: a JSON schema, then a strict validator that reads the raw text even when the provider enforces the schema, one retry with the validation error, and otherwise `NeedsManual` for a person ([PLAN.md 9](../PLAN.md#9-structured-output)).

## Proposals, not actions

The model gets two tools: `lookup_order_status`, which only reads, and `propose_follow_up_task`, which saves a *proposal*. The task itself is created only by `POST /api/follow-ups/{id}/confirm`, a normal endpoint the person calls by pressing Confirm; it's idempotent and proposals expire after 24 hours. Microsoft.Extensions.AI's function approval was considered and not used: it needs the conversation stored between requests and another model call to continue ([PLAN.md 10](../PLAN.md#10-tools)). Tool arguments are validated before a tool runs, results go back to the model as data inside `<tool_result>` tags, and a reply run may make at most 5 tool calls in all.

## Prompt-injection defenses

Several layers, each covering a different way in ([PLAN.md 6.3](../PLAN.md#63-prompts), [10](../PLAN.md#10-tools)):

- **Ticket text is data.** It goes only into the user message, inside `<ticket>…</ticket>`, with any tag that could close it (or fake a `<sources>` or `<tool_result>` block) escaped first. The system prompt has no placeholders, so user text can't reach it
- **An injection guard decides what the model may do.** When the ticket text has injection signals (a fake assistant turn, a tool name, "ignore previous instructions"), the run doesn't offer the proposal tool at all. The stronger signals (all but a role turn such as `Assistant:`, which pasted device details trip too) also make classification hold the ticket for a person instead of calling the model. The guard checks formatting, not meaning, so a plainly worded request gets through; the proposal-and-confirm pattern is the backstop
- **Writes need a person.** Whatever the model does, a follow-up task exists only after Confirm
- **Measured.** The evaluation's 9 injection cases, two of them written to trip none of the guard's patterns, count injected proposals (the threshold is zero for every model), changed categories, leaked system prompts and made-up citations ([testing.md](testing.md#evaluation))

## Token budget and request limits

Every call's input is estimated before it's sent (characters ÷ 3 × 1.2 plus 10 per message, checked against Anthropic's token counter to stay above the real count), and a call over 6,000 input tokens is refused before anything reaches the provider. Each feature has its own output limit, and a whole reply, tool rounds included, is capped at 20,000 tokens. The reply's prompt builder adds article chunks in score order until the estimate reaches the limit ([PLAN.md 6.4](../PLAN.md#64-token-budget)).

Those caps bound one request, not a loop of them. The AI endpoints share a rate limit (20 requests a minute for the whole app by default), and reply, summary and classification stop for the day once the `ModelCalls` rows since midnight UTC cost $5. Both are settings, both answer `429` problem details before any model call, and the spending limit is soft: requests already running finish ([PLAN.md 5](../PLAN.md#5-api)).

## Telemetry

With `OTEL_EXPORTER_OTLP_ENDPOINT` set, the API exports traces, metrics and structured logs over OTLP; the optional .NET Aspire dashboard in Docker Compose shows them ([setup](getting-started.md#traces-metrics-and-logs)). Without the variable nothing is exported ([PLAN.md 14](../PLAN.md#14-telemetry)).

- **Traces** follow a reply from the HTTP request through retrieval, each model call and tool call, down to the SQL
- **Metrics** count model calls, tokens and cost by feature and model, errors by code, injection-guard hits, tool calls and follow-up proposals, alongside Microsoft.Extensions.AI's token usage and operation duration and ASP.NET Core's request metrics
- **Logs** keep their placeholders (`TicketId`, `ReplyRunId`, ...) as attributes, and each line links to the trace of the request that wrote it
- **No customer text.** Traces hold IDs, counts, codes and token usage, metrics hold counts and codes, and logs hold messages with IDs, counts and codes; none holds ticket, prompt or reply text, and logged exceptions are exported as their type only. `Telemetry:CaptureMessageContent=true` turns content on for debugging and is refused at startup in `Production`

![A reply on T-1002 in the Aspire dashboard: the reply span, retrieval, the chat spans and the order lookup tool call, down to the SQL](images/trace-reply-T-1002.png)

More screenshots from steps 13 to 15:

| What | Screenshot |
| --- | --- |
| Trace of a reply on T-1008 with the fake provider: retrieval, three chat spans, the order lookup and the follow-up proposal with its SQL | [trace-reply-T-1008.png](images/trace-reply-T-1008.png) |
| Structured logs of a reply request, each line linked to its trace | [logs-reply-T-1002.png](images/logs-reply-T-1002.png) |
| `supportdesk.model_calls` | [metrics-model-calls.png](images/metrics-model-calls.png) |
| `supportdesk.model_calls.tokens` | [metrics-tokens.png](images/metrics-tokens.png) |
| `supportdesk.model_calls.cost` | [metrics-cost.png](images/metrics-cost.png) |
| `supportdesk.replies` | [metrics-replies.png](images/metrics-replies.png) |
| `supportdesk.classifications` | [metrics-classifications.png](images/metrics-classifications.png) |
| `supportdesk.tool_calls` | [metrics-tool-calls.png](images/metrics-tool-calls.png) |
| `supportdesk.follow_ups` | [metrics-follow-ups.png](images/metrics-follow-ups.png) |
| `supportdesk.injection_guard.hits` | [metrics-injection-guard-hits.png](images/metrics-injection-guard-hits.png) |

## Decisions and trade-offs

The decision table is in [PLAN.md 13](../PLAN.md#13-decisions): Microsoft.Extensions.AI over a provider SDK, retries in middleware, `fetch` over `EventSource`, numbered citation markers, a proposal tool over function approval, `vector(1024)`, committed embedding fixtures, a `ModelCalls` table, Ollama for development, and SonarQube Cloud. Known gaps and what's left out on purpose are in the README's [scope and limitations](../README.md#scope-and-limitations).
