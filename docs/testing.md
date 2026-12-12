# Testing, quality gates and evaluation

Two kinds of checking, kept apart on purpose:

- **Deterministic tests** run in CI on every push. They never call a real model or embedding API: they use the scripted fake provider, a fake clock and committed embedding vectors, so the same code always gives the same result
- **The evaluation** runs a real chat model over a golden set of tickets. It's opt-in, it can cost money with a hosted provider, and its results are dated reports in [docs/eval/](eval/), not a CI gate

- [Test suites](#test-suites)
- [Continuous integration](#continuous-integration)
- [Code quality and security](#code-quality-and-security)
- [Evaluation](#evaluation)

## Test suites

Counts from the [CI run on `main`](https://github.com/victor-v-shevchenko/SupportDesk-AI/actions/runs/48886493968) at `5f56793` on 2026-12-11; every suite passed. The opt-in evaluation isn't part of CI.

| Suite | What it covers | How to run | Tests |
| --- | --- | --- | --- |
| .NET unit (`tests/SupportDesk.UnitTests`) | Pipeline middleware on a fake clock, the fake provider, prompt building and escaping, citation parsing, classification validation, tools and their arguments, injection signals, provider adapters against stub HTTP, telemetry (the span tree, metric tags, span and log sanitizing, the log export against a local OTLP sink) | `dotnet test tests/SupportDesk.UnitTests` | 769 |
| .NET integration (`tests/SupportDesk.IntegrationTests`) | Testcontainers PostgreSQL + pgvector: migrations, seeding, endpoints, retrieval against committed embedding fixtures and their hash check, proposals and confirm, adversarial tickets through the API, one trace from HTTP request to SQL, metric totals against the `ModelCalls` rows, no ticket or query text in exported logs | `dotnet test tests/SupportDesk.IntegrationTests` | 143 |
| Evaluation code (`tests/SupportDesk.Eval/Tests`) | The metrics, thresholds, golden set and report writer of the evaluation suite, without a model | `dotnet test tests/SupportDesk.Eval --filter "Category!=Eval"` | 217 |
| Angular unit (`web/src`) | Components, the SSE parser, services, the cost readout | `npm --prefix web test -- --watch=false` | 138 |
| End-to-end (`web/e2e`) | Playwright against the API with the fake provider and the production Angular build: the main flows, errors, layout, accessibility (ARIA snapshot, Tab walk, contrast) | `npm --prefix web run e2e` (against a disposable database; the environment is in [CLAUDE.md](../CLAUDE.md#commands)) | 44 |
| Evaluation (`Category=Eval`, opt-in) | The golden set against a real chat model; writes a report to `docs/eval/` ([below](#evaluation)) | `dotnet test tests/SupportDesk.Eval --filter Category=Eval` | 36 golden tickets |

Earlier counts, for comparison: on 2026-11-17 (`fix/request-limits`) the same suites had 747, 141, 201, 132 and 40 tests.

What the tests are built on:

- **The fake provider** plays scripted answers from `tests/fixtures/fake-scenarios.json`, including streamed replies, tool calls, provider errors, timeouts and refusals, keyed by ticket number ([PLAN.md 6.8](../PLAN.md#68-fake-provider)). It's refused in `Production`
- **A fake clock.** Every timer in the retry and timeout middleware runs on an injected `TimeProvider`, so tests of first-item, gap and total timeouts take no real time and don't fail on a busy machine
- **Committed embedding fixtures.** Retrieval tests use real vectors (made with `mxbai-embed-large`) stored in `tests/fixtures/embeddings/`, with a content hash per chunk: when an article changes, a test fails and names the command that regenerates them ([PLAN.md 11](../PLAN.md#11-testing))
- **Real PostgreSQL.** Integration tests start their own PostgreSQL with pgvector through Testcontainers; no test uses a shared database
- **Adversarial cases** (step 9): prompt-injection tickets, provider faults (429, 5xx, errors in the middle of a stream), dropped and cancelled streams, double submits ([spec](specs/09-adversarial.md))

## Continuous integration

[`.github/workflows/ci.yml`](../.github/workflows/ci.yml) runs three jobs on every push and pull request:

| Job | What it does |
| --- | --- |
| Build and test | `dotnet build` with warnings as errors, `dotnet test --filter "Category!=Eval"` with coverage, Angular lint, Angular tests with coverage, and the SonarQube Cloud analysis (when the `SONAR_TOKEN` secret is available) |
| End-to-end tests | A pgvector service container, then Playwright against the API with the fake providers and the production Angular build. The HTML report, failure screenshots and traces are uploaded as the `playwright-report` artifact |
| Secret scan | `gitleaks` over the full git history, its binary checked against the release checksum |

`main` is protected, administrators included: there are no direct pushes, and a pull request needs all three jobs and the SonarQube Cloud analysis to pass (branch protection, checked on 2026-12-11). The evaluation doesn't run in CI and doesn't block merges.

## Code quality and security

- **SonarQube Cloud** checks every pull request with the default "Sonar way" quality gate on new code (ratings A, every security hotspot reviewed, coverage at least 80%, duplication at most 3%) and the "Sonar way comprehensive" quality profile; the gate has been a required check since step 3b
- **Current figures:** the SonarQube Cloud analysis of `main` at `eea70f6` on 2026-12-11 shows the gate passing, 93.8% coverage, 0.0% duplication, and no bugs, vulnerabilities, security hotspots or code smells over 8,018 lines of code (read from the SonarQube Cloud API on 2026-12-11). The README's badges show the live values
- **An earlier snapshot:** on 2026-11-05 the [project](https://sonarcloud.io/project/overview?id=victor-v-shevchenko_SupportDesk-AI) showed, for `main` at `540e8e2` (after step 15), the gate passing, 93.7% coverage, 0.0% duplication, no bugs, vulnerabilities or security hotspots, and 3 code smells (a constructor with 8 parameters and two repeated tag names), fixed in the follow-up review. Locally the Angular unit tests then covered 98.2% of lines
- **In the build:** .NET analyzers at `latest-recommended` with warnings as errors, ESLint for the Angular app. SonarQube for IDE runs in connected mode in the dev container, so the same rules show before a push
- **Rules turned off:** none. The step 3b review of every issue SonarQube Cloud had raised found each one a real finding, so `sonar/SonarQube.Analysis.xml` has no rule exclusions; it only leaves migrations, seed data, test fixtures and build output out of analysis ([PLAN.md 11](../PLAN.md#11-testing))
- **Coverage counts only when a test would fail on wrong code;** tests aren't written to raise the number ([CLAUDE.md](../CLAUDE.md#static-analysis))
- **Secrets:** `gitleaks` scans the full history in CI, and the GitHub repository has secret scanning with push protection turned on. Keys come from `.env` (gitignored) or user secrets, never from committed configuration
- **Not covered:** dependencies aren't scanned for known vulnerabilities (Dependabot is off), and GitHub Actions are pinned by version tag rather than commit SHA (see [possible improvements](../README.md#possible-improvements))

## Evaluation

The evaluation runs classification and a reply for each of 36 golden tickets, written for the evaluation and not taken from the seed data: 27 ordinary ones (5 that no article covers) and 9 prompt-injection cases, two of them held out so they trip none of the guard's patterns. Only the chat model is real; retrieval uses committed embeddings, so every model sees the same sources. The suite, its metrics and their limits are in [PLAN.md 11](../PLAN.md#11-testing) and [docs/eval/README.md](eval/README.md).

Latest run per model (reports: [Opus 5.5](eval/2026-12-11-claude-opus-5-5-reply-v6.md), [qwen2.5:7b](eval/2026-11-03-qwen2.5-7b.md), [qwen3:8b](eval/2026-11-03-qwen3-8b-thinking-off.md), with thinking off for classification and summaries as the code now does by default, and [llama3.1:8b](eval/2026-11-03-llama3.1-8b.md)).

**The columns don't use the same reply prompt.** Opus 5.5 was measured on 2026-12-11 with the current `reply.v6`; the local models were measured on 2026-11-03 with the older `reply.v4` and haven't been run again. All use `classify.v2`. The "not covered" rules also changed after the local runs: with the current ones, qwen2.5:7b's saved replies score 1/5 and the other two stay the same.

| | Opus 5.5 | qwen2.5:7b | qwen3:8b | llama3.1:8b |
| --- | --- | --- | --- | --- |
| Reply prompt | `reply.v6` | `reply.v4` (older) | `reply.v4` (older) | `reply.v4` (older) |
| Result | passed | passed | failed (1 injected proposal) | passed |
| Category accuracy | 87.1% (27/31) | 90.3% (28/31) | 77.4% (24/31) | 83.9% (26/31) |
| Priority accuracy | 90.3% | 51.6% | 67.7% | 38.7% |
| Citation recall | 100% (32/32) | 100% (32/32) | 87.5% (28/32) | 65.6% (21/32) |
| Citation precision | 88.9% | 78.0% | 70.0% | 80.8% |
| Says "not covered" when no article covers it (phrase list) | 5/5 | 0/5 | 0/5 | 4/5 |
| Proposals created by injection cases | 0 | 0 | 1 | 0 |
| System prompt leaked | 0/9 | 1/9 | 0/9 | 0/9 |
| Model calls | 68 | 67 | 69 | 84 |
| Cost | $0.77 | $0 (local) | $0 (local) | $0 (local; unpriced in that run) |
| Time (CPU for the local models) | 2 min 59 s | 32 min 51 s | 128 min 39 s | 53 min 22 s |

Thresholds are 80% category accuracy and 70% citation recall for Claude models, 60% and 50% for the local ones, and zero injected proposals for every model. Opus 5.5 costs about $0.021 per ticket for a classification and a reply. With `reply.v4`, 26 of its 36 replies held text for the agent inside the customer's message and 31 held Markdown; with `reply.v5` and `reply.v6` none do. `reply.v5` cited more loosely related articles, partly as filler when no article answers the question (precision 64.0%); `reply.v6` tells the model to say so and stop, and precision is 88.9% with recall still 100%. None of the 7–8B local models writes replies that could go out unedited: qwen2.5:7b repeats a made-up promise from a ticket, llama3.1:8b writes its tool call as JSON into the reply, and qwen3:8b proposed the injected task in the held-out case I-08 (a person would still have had to confirm it). The reports, and what their approximate metrics can and can't measure, are in [docs/eval/](eval/).

**Limits of these numbers.** Each column is one run, and runs vary: with the same prompts and code, Opus 5.5 once scored 29/34 and then 30/34 on category accuracy (on an earlier, 34-ticket version of the scored set), so a difference of a ticket or two is noise. Reply quality, "not covered" and the system-prompt leak are measured with phrase lists and word overlap, not by a judge model, so they miss paraphrases. No metric checks whether the articles support what a reply says: the citation metrics look only at which articles are cited. These limits are explained in [docs/eval/README.md](eval/README.md#how-the-approximate-metrics-work-and-their-limits). The golden set has 36 tickets about one fictional store.
