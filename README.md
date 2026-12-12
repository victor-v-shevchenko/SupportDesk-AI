# SupportDesk AI

[![CI](https://github.com/victor-v-shevchenko/SupportDesk-AI/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/victor-v-shevchenko/SupportDesk-AI/actions/workflows/ci.yml?query=branch%3Amain)
[![Quality gate status](https://sonarcloud.io/api/project_badges/measure?project=victor-v-shevchenko_SupportDesk-AI&metric=alert_status)](https://sonarcloud.io/summary/overall?id=victor-v-shevchenko_SupportDesk-AI)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=victor-v-shevchenko_SupportDesk-AI&metric=coverage)](https://sonarcloud.io/component_measures?id=victor-v-shevchenko_SupportDesk-AI&metric=coverage)

**An LLM-assisted support desk, built to show how language-model features behave when they have to be reliable, bounded in cost, safe against hostile input and testable.** ASP.NET Core (.NET 10), Angular with signals, PostgreSQL with pgvector, and Microsoft.Extensions.AI over Anthropic, OpenAI, Ollama and a scripted fake provider.

![The ticket page for T-1002 with Claude Opus 5.5: an order lookup card, a follow-up proposal waiting for Confirm, and a suggested reply with numbered citations](docs/images/ticket-reply.png)

<sub>Taken on 2026-12-11 with Claude Opus 5.5 and the `reply.v6` prompt, so the text, tool calls and costs are a real model's. The [quick start](#quick-start) runs the fake provider instead: its replies, tool calls and token counts are scripted, and its embeddings are hashes, so which article a reply cites is arbitrary.</sub>

## Overview

Support agents spend much of their time reading a ticket, finding the policy that applies, checking an order and writing an answer. SupportDesk AI helps with each part: it summarizes and classifies a ticket, drafts a reply grounded in the store's help articles with numbered citations, looks up the order while it writes, and proposes a follow-up task that the agent confirms. The agent stays in charge: the reply is a draft, and nothing the model suggests is saved as a task until a person confirms it.

Calling a model is the easy part. This project is about what surrounds the call: one middleware pipeline that every model call goes through, retries that understand streams, token and spending limits, prompt-injection defenses, citations checked against what was retrieved, deterministic tests with a fake provider, an evaluation suite that measures real models, and OpenTelemetry traces, metrics and logs with no customer text in them.

It is an independent portfolio project, built step by step with Claude Code under written specs and human review ([how](#ai-native-development-workflow)). The store, Kestrel Outfitters, and all its tickets, articles and orders are fictional. It isn't deployed or used by real customers, and it leaves out authentication and production hosting by design ([scope](#scope-and-limitations)).

## Key capabilities

| Capability | What it does for the agent |
| --- | --- |
| **Classification** | Category and priority as validated JSON, so tickets can be sorted before anyone reads them; a ticket the model can't classify reliably is marked for a person instead of guessed |
| **Summary** | Two or three sentences on demand, for a quick read of a long ticket |
| **Suggested reply with citations** | A draft grounded in the help articles (retrieval over pgvector), with numbered citations the agent can open to check the source; a citation that doesn't match a retrieved article isn't shown as a link |
| **Streaming** | The reply appears as the model writes it, over server-sent events, and can be stopped |
| **Order lookup** | The model can call a read-only tool to fetch the order's status and carrier, so the reply can say where the order is |
| **Human-confirmed follow-ups** | The model can propose a follow-up task; it becomes a task only when the agent presses Confirm |
| **Configurable providers** | Chat on Anthropic, OpenAI, Ollama or the fake provider; embeddings on Ollama, OpenAI, Voyage or the fake provider, each chosen separately |
| **Cost visibility** | Every model call is recorded with its tokens, cost and latency, and the ticket page shows what its AI calls cost |

## Engineering highlights

### Reliability and cost

| Problem | Approach | Benefit | Details |
| --- | --- | --- | --- |
| Four provider SDKs, each with its own errors, options and retry behaviour | One `IChatClient` middleware chain for every model call; provider SDKs are referenced only in the composition root, and a test fails if the middleware order changes | Safeguards are written once and apply to every feature and provider | [Pipeline](docs/architecture.md#one-pipeline-for-every-model-call) |
| A streamed reply can fail inside a `200` response, after the user has seen text | Retries in middleware, allowed only until the first streamed item; first-item, gap and total timeouts on an injectable clock | A retry never shows text from a failed attempt, and timeout tests run on a fake clock | [Retries](docs/architecture.md#why-retries-live-in-middleware) |
| A long ticket, a tool loop or a script can run up the bill | A per-call input estimate checked before sending, per-feature output limits, a per-request token cap across tool rounds, an app-wide rate limit and a daily spending limit | Cost is bounded per call and per request, with a soft app-wide daily limit, and a refused call never reaches the provider | [Budget](docs/architecture.md#token-budget-and-request-limits) |

### Safety

| Problem | Approach | Benefit | Details |
| --- | --- | --- | --- |
| Ticket text can try to instruct the model | Ticket text only inside escaped `<ticket>` tags, never in the system prompt; an injection guard removes the proposal tool and holds classification for a person when it finds signals | Injected text has less to steer, and the evaluation measures what gets through | [Injection](docs/architecture.md#prompt-injection-defenses) |
| A model that can write data can be tricked into writing | The model only *proposes* a task; a normal endpoint creates it when a person confirms; proposals expire after 24 hours | No task is created without a person, whatever the model does | [Proposals](docs/architecture.md#proposals-not-actions) |
| Models invent sources | Retrieved chunks are numbered `[1]`…`[N]`; after the stream, markers are checked against them and unknown ones are reported as removed | Every link the agent sees points to an article the model was given | [Citations](docs/architecture.md#streaming-and-citations) |

### Verification and observability

| Problem | Approach | Benefit | Details |
| --- | --- | --- | --- |
| Tests that call a real model are slow, costly and flaky | A scripted fake provider, committed embedding vectors and a fake clock; CI never calls a model API | Deterministic CI; real models are measured separately by the evaluation | [Testing](docs/testing.md) |
| A failed or expensive reply is hard to explain afterwards | OpenTelemetry traces from HTTP request to SQL, metrics for calls, tokens, cost and guard hits, and structured logs linked to traces, with ticket and prompt text kept out | One trace explains a reply, with ticket and prompt text kept out of it | [Telemetry](docs/architecture.md#telemetry) |

## Architecture

```mermaid
flowchart LR
    UI["Angular app<br/>signals, SSE over fetch"] -- "HTTP/JSON, SSE" --> API["ASP.NET Core Minimal API<br/>endpoint groups, rate and<br/>spending limits"]
    API --> SVC["Core services<br/>reply, summary,<br/>classification"]
    SVC --> RET["Retrieval"]
    SVC --> PIPE["Shared LLM pipeline<br/>request cap, tool loop, tracing,<br/>budget, usage, retries,<br/>error mapping"]
    PIPE -- "tool calls" --> TOOLS["Tools<br/>order lookup,<br/>follow-up proposal"]
    TOOLS -- "order lookup" --> ORDERS["seed/orders.json<br/>(fictional orders)"]
    PIPE --> CHAT["Chat adapters<br/>Anthropic, OpenAI,<br/>Ollama, Fake"]
    RET --> EMB["Embedding adapters<br/>Ollama, OpenAI,<br/>Voyage, Fake"]
    RET --> DB[("PostgreSQL<br/>+ pgvector")]
    TOOLS -- "proposals" --> DB
    SVC --> DB
    PIPE -. "ModelCalls rows<br/>(background writer)" .-> DB
    API -. "OTLP traces,<br/>metrics, logs" .-> OTEL["Aspire dashboard<br/>(optional)"]
```

The API is thin: endpoints validate input, call a Core service and map the result to HTTP. Core holds the services, retrieval, the tools and the pipeline, and depends only on abstractions (`IChatClient`, `IEmbeddingGenerator`, repositories). Data holds EF Core, migrations, the pgvector mapping and seeding. More in [docs/architecture.md](docs/architecture.md), including the request flow of one reply; the full design is [PLAN.md](PLAN.md).

| Layer | Technology |
| --- | --- |
| API | ASP.NET Core Minimal API on .NET 10, options validated at startup, problem details |
| LLM | Microsoft.Extensions.AI 10.11 (`IChatClient`, `IEmbeddingGenerator`); Anthropic, OpenAI, Ollama (OllamaSharp) and Voyage adapters |
| Data | PostgreSQL 17 with pgvector (HNSW, cosine), EF Core 10 |
| UI | Angular 22: standalone components, signals, `OnPush`; the reply stream read with `fetch` and `ReadableStream` |
| Observability | OpenTelemetry (OTLP), .NET Aspire dashboard |
| Tests | xUnit, Testcontainers, Vitest, Playwright |
| Quality | .NET analyzers (warnings as errors), ESLint, SonarQube Cloud, gitleaks, GitHub Actions |
| Run | Docker Compose; a VS Code dev container for development |

## Quick start

This path needs only Docker: no API key, no paid model and no Ollama. It runs the app with the scripted fake provider.

```bash
git clone https://github.com/victor-v-shevchenko/SupportDesk-AI.git
cd SupportDesk-AI
cp .env.example .env    # then set POSTGRES_PASSWORD to any value
```

In `.env`, change these three lines:

```bash
AI_CHAT_PROVIDER=Fake
AI_EMBEDDINGS_PROVIDER=Fake
RETRIEVAL_MIN_SIMILARITY=0   # the fake embeddings are hashes; at the default 0.5 every chunk is dropped
```

Then:

```bash
docker compose up --build
```

Open http://localhost:4200 (API health: http://localhost:5080/api/health). It uses ports 4200, 5080 and 5432.

- **The first start** builds two images and takes a few minutes. On an empty database the API's log starts with a `libgssapi_krb5.so.2` warning (the PostgreSQL driver looking for Kerberos, which isn't used) and one `fail` line for `__EFMigrationsHistory` (EF Core checking for a migrations table that doesn't exist yet); both are expected, and the migrations and seeding follow
- **Scripted tickets:** the fake provider plays the answers in `tests/fixtures/fake-scenarios.json`, so the same tickets always behave the same way: T-1002 looks up an order, T-1008 proposes a follow-up task, T-1021 shows a provider error, T-1023 a timeout (after about a minute: three attempts that each wait past the first-item limit), T-1025 a refusal
- **What the fake provider can't show:** its text, tool calls and token counts are scripted, and its embeddings are hashes, so which article a reply cites is arbitrary. To see a real model, switch providers

Data is kept in the `pgdata` volume, which the dev container shares:

```bash
docker compose down       # stops the app, keeps the data
docker compose down -v    # DESTRUCTIVE: also deletes the database volume and everything in it
```

PostgreSQL applies `POSTGRES_PASSWORD` only when it creates the volume, so after changing it run `docker compose down -v` (which deletes the data).

The dev container, real providers (Ollama, Anthropic, OpenAI, Voyage), larger local models and the telemetry dashboard are in [docs/getting-started.md](docs/getting-started.md).

## Quality and validation

Deterministic tests run in CI on every push and never call a model or embedding API. The evaluation, which does call a real model, is opt-in and reported separately.

| Suite | Covers | Tests |
| --- | --- | --- |
| .NET unit | Pipeline middleware on a fake clock, prompts and escaping, citations, validation, tools, injection signals, provider adapters against stub HTTP, telemetry | 769 |
| .NET integration | Testcontainers PostgreSQL + pgvector: migrations, seeding, endpoints, retrieval on committed embeddings, proposals and confirm, adversarial tickets, traces, metrics, exported logs | 143 |
| Evaluation code | The evaluation's metrics, thresholds and report writer, without a model | 217 |
| Angular unit | Components, the SSE parser, services, the cost readout | 138 |
| End-to-end | Playwright against the API with the fake provider: main flows, errors, layout, accessibility | 44 |

<sub>Counts from the [CI run on `main`](https://github.com/victor-v-shevchenko/SupportDesk-AI/actions/runs/48886493968) at `5f56793` on 2026-12-11; every suite passed. How to run each suite: [docs/testing.md](docs/testing.md#test-suites).</sub>

- **CI** ([workflow](.github/workflows/ci.yml)): a build with warnings as errors, the .NET and Angular tests with coverage, lint, the end-to-end tests against a pgvector service container, and a `gitleaks` scan of the full history. All of it, plus the SonarQube Cloud analysis, is required before a pull request can merge into `main`
- **SonarQube Cloud:** the "Sonar way" quality gate on new code with the "Sonar way comprehensive" profile and no rules turned off. The analysis of `main` at `eea70f6` (2026-12-11) passed with 93.8% coverage, 0.0% duplication and no open issues; the badges above show the live values
- **Security:** analyzers and Sonar security rules, `gitleaks` in CI, and GitHub secret scanning with push protection; keys live only in `.env` or user secrets. Dependencies aren't scanned for known vulnerabilities
- **Evaluation:** 36 golden tickets (27 ordinary, 9 prompt-injection) run through classification and a reply with a real chat model, against fixed embeddings. Latest Opus 5.5 run (2026-12-11, `reply.v6`): passed, with 87.1% category accuracy (27 of the 31 scored tickets; the other 5 are injection cases the guard held for a person, so the model never classified them), 100% citation recall, 88.9% citation precision, no injected proposals and no leaked system prompt by an 8-words-in-a-row check, for $0.77. Local 7–8B models were last measured on 2026-11-03 with an older prompt; one of them proposed an injected task. Full results and their limits: [docs/testing.md](docs/testing.md#evaluation)

## AI-native development workflow

The project was built with Claude Code, one written spec at a time. The engineer owns the brief, the architecture decisions and every merge; the agents implement and review inside rules written down before the code.

```mermaid
flowchart TD
    H["Engineer<br/>brief, design,<br/>decisions"] --> S["Spec per step<br/>acceptance criteria"]
    S --> I["Implementer<br/>main session or subagent,<br/>code and tests on a branch"]
    I --> C{"Checks<br/>build, tests,<br/>lint, e2e"}
    C -- "fail" --> I
    C -- "pass" --> R["Reviewer agent<br/>read-only, different model<br/>(exceptions below)"]
    R -- "real bug: fix, test where<br/>possible, AI log entry" --> I
    R --> P["Pull request<br/>criteria ticked"]
    P --> G{"CI and<br/>quality gate"}
    G -- "pass" --> M["Engineer<br/>reviews and merges"]
```

- **Written requirements first:** [SupportDesk-AI.md](SupportDesk-AI.md) is the brief, [PLAN.md](PLAN.md) the design, [docs/specs/](docs/specs/) one spec per step with acceptance criteria, and [CLAUDE.md](CLAUDE.md) the working rules (branches, checks, security, review)
- **Separate agents:** the main session (Claude Code on Opus 5.5) writes specs with the engineer, delegates, runs browser checks and opens pull requests. Opus 5.5 implemented steps 1 to 7 (5 to 7 through subagents), 13 and 14; Sonnet 5.5 subagents implemented steps 8 to 12, 15 and 16 and most fixes, except the README and PLAN.md part of step 12. Since fix pull request #17 there is a dedicated [`implementer`](.claude/agents/implementer.md), which writes code and tests but can't push or merge. The [`reviewer`](.claude/agents/reviewer.md) is read-only (no edits; its only commands are `git diff`, `git log` and `git show`) and starts with fresh context from the spec, the rules and the diff
- **A different model reviews:** Sonnet 5.5 reviewed Opus's steps 1 to 7, and Opus 5.5 reviewed Sonnet's work from step 8. The exceptions are recorded: the README and PLAN.md part of step 12, steps 13 and 14, and the Opus fixes in step 15 were reviewed by the model that wrote them, and two documentation-only pull requests had no review. The full table is in [docs/ai-engineering.md](docs/ai-engineering.md#who-implemented-and-reviewed-each-step)
- **Every real bug gets a log entry, and a test where one can be written.** [docs/ai-log.md](docs/ai-log.md) holds 66 as of 2026-12-11: 37 found by the review subagent, 16 by tests, 8 by browser checks and 5 by the engineer. 59 name the test that covers them; the other 7 say why there is none (mostly Compose, image and test setup), and one of those is a local model's failure that stayed open
- **The engineer merges.** From step 2 on, Claude Code opened every pull request and the engineer merged each one; paid evaluation runs need the engineer's approval first

Three examples from the log:

- **A stalled embedding server hung a reply.** Chat calls had timeouts in the pipeline, but embedding calls run outside it, and their HTTP client only timed out connecting. The per-step reviews had passed the code; the whole-project review in step 12 found it. Fixed with a timeout on each embedding call. *Lesson:* reviews of one step miss bugs that span steps, so review the whole project too.
- **A ticket talked a model into proposing a task.** A ticket with a fake "Assistant:" turn got `qwen2.5:7b` to propose shipping a free tent. Nothing was created, since a person has to confirm, but the evaluation's rule of no injected proposals failed. Fixed with the injection guard, which takes the proposal tool away from such tickets. *Lesson:* a scripted fake provider keeps CI repeatable but can't show what a real model will do.
- **Database error text could reach exported telemetry.** PostgreSQL's error messages can quote a value from the query. Npgsql put them in trace spans, and EF Core's error logs put them in exported log lines. The review subagent found both; exceptions are now exported as their type only. *Lesson:* telemetry is a data-leak surface, and library defaults have to be checked, not only your own log lines.

More, including the full bug summary and what it shows: [docs/ai-engineering.md](docs/ai-engineering.md).

## Documentation

| Document | What's in it |
| --- | --- |
| [docs/architecture.md](docs/architecture.md) | Components, the flow of one reply, and the design decisions: pipeline, retries, streaming and citations, proposals, injection defenses, budgets, telemetry |
| [docs/getting-started.md](docs/getting-started.md) | Dev container, switching providers, larger local models, the telemetry dashboard |
| [docs/testing.md](docs/testing.md) | Test suites, CI, code quality and security, evaluation results and their limits |
| [docs/ai-engineering.md](docs/ai-engineering.md) | Roles, the workflow, who implemented and reviewed each step, the bug log summary |
| [PLAN.md](PLAN.md) | The full design and the source of truth: data model, API, pipeline, prompts, budgets, retries, streaming, retrieval, tools, testing, telemetry |
| [SupportDesk-AI.md](SupportDesk-AI.md) | The original project brief |
| [docs/specs/](docs/specs/README.md) | One spec per step, with acceptance criteria, and the pull request that ticks them off |
| [CLAUDE.md](CLAUDE.md) | Working rules for the agents, and the [command reference](CLAUDE.md#commands) |
| [docs/eval/](docs/eval/) | Evaluation reports and [notes on what they show](docs/eval/README.md) |
| [docs/ai-log.md](docs/ai-log.md) | Every bug found after the code was written, with its fix and test |

## Scope and limitations

**Implemented:** everything in [Key capabilities](#key-capabilities) and [Engineering highlights](#engineering-highlights), with the tests and evaluation described above.

**Out of scope by design:**
- **Authentication, roles and multi-tenancy,** so the rate and spending limits apply to the whole app, not per user
- **Production hosting:** migrations and seeding run only in Development, and the web image is the Angular dev server
- **Real email or chat intake:** tickets are seeded or created through the API
- **Fine-tuning or hosting models**

**Known limitations:**
- **The evaluation is approximate:** reply quality, "not covered" and the system-prompt leak are measured with phrase lists and word overlap; each result is one run on 36 tickets
- **Citations are checked, claims aren't:** each citation marker is matched to a retrieved article, but a reply can still state something no article supports, cited or not, and no evaluation metric measures it. One case is still open: `qwen2.5:7b` repeated a made-up refund promise from a ticket ([log](docs/ai-log.md#2026-11-02--the-reply-repeated-a-made-up-promise-from-the-ticket))
- **The injection guard matches how injected text is formatted, not what it means,** so a plainly worded request gets through; the proposal-and-confirm pattern is what stops it from writing data
- **Prompt rules aren't enforced in code:** a model can still add notes or Markdown to a reply, and the agent reviewing the draft is the safeguard
- **Local 7–8B models** didn't write replies that could go out unedited in the evaluation
- **A reply after a tool call arrives all at once on Claude Opus 5.5:** measured from the API's own stream; replies without a tool call stream ([PLAN.md 6.7](PLAN.md#67-anthropic-specific-notes))
- **A near-maximum ticket can fail after a tool call:** the prompt builder sizes only the reply's first model call, so a later one can go over the input limit and be refused ([PLAN.md 6.4](PLAN.md#64-token-budget))
- **Accessibility gaps:** focus is lost when the focused button disappears (Stop, Confirm), the end of a streamed reply isn't announced, and citation links aren't named by their article
- **Telemetry gaps:** a tool that throws isn't counted in `supportdesk.tool_calls`, and the Development startup (migration, seeding, the embedding sync) leaves no spans, because it runs before the tracer provider exists
- **Keys are visible in `docker inspect`:** Docker Compose passes the API keys and the database password to the containers as environment variables, which is acceptable only for local use
- **Dependencies aren't scanned** for known vulnerabilities

### Possible improvements

- **LLM-as-judge grading:** a judge model with a rubric would measure tone, correctness, claims no article supports and paraphrased leaks
- **Prompt caching** for the system prompt and tool definitions with Anthropic, which would cut the reply's input cost
- **A manual classification override,** so a person can classify a ticket the injection guard held
- **A token reserve for tool rounds** in the reply's prompt builder
- **A `failed` result in `supportdesk.tool_calls`,** so database errors in tools show on the dashboard
- **Compose secrets** for the keys and the database password, instead of environment variables
- **Shared test helpers:** the SSE parser, fixture embedding generator and scenario builders are copied between test projects
- **Pin GitHub Actions by commit SHA,** as the gitleaks binary already is by checksum

## License

[MIT](LICENSE)
