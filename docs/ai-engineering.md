# AI-assisted engineering: how the project was built

SupportDesk AI was built step by step with Claude Code, under rules written down before the code: a brief, a design, one spec per step, and a set of working rules. This page describes that process, who (and which model) did what in each step, the bugs found after the code was written, and what those bugs show.

- [Roles](#roles)
- [The workflow](#the-workflow)
- [Who implemented and reviewed each step](#who-implemented-and-reviewed-each-step)
- [Bugs found and fixed](#bugs-found-and-fixed)
- [What the log shows](#what-the-log-shows)

## Roles

| Who | Does what |
| --- | --- |
| **The engineer** | Owns the brief and the architecture decisions, works out each spec with the main session, does what an agent can't reach (accounts, secrets, tokens, repository settings: each spec's "Done by the user" section), corrects the work, and merges every pull request. Nothing reaches `main` without the engineer's merge |
| **Main session** (Claude Code, Opus 5.5) | Writes the specs with the engineer, delegates implementation, runs the checks and the browser checks, answers review findings, and opens the pull requests |
| **`implementer` subagent** ([.claude/agents/implementer.md](../.claude/agents/implementer.md), Sonnet 5.5) | Implements one spec on its branch, with tests, until the checks pass, and commits. Can't push, open or merge a pull request |
| **`reviewer` subagent** ([.claude/agents/reviewer.md](../.claude/agents/reviewer.md), Opus 5.5) | Reviews a branch against its spec and the rules with fresh context. Read-only: its Bash is limited to `git diff`, `git log` and `git show`, and it runs no tests, since CI is the source of truth. Meant to run on a different model from the one that wrote the code; [the table below](#who-implemented-and-reviewed-each-step) lists the exceptions |

## The workflow

```mermaid
flowchart TD
    BRIEF["Brief and design<br/>SupportDesk-AI.md, PLAN.md"] --> SPEC["Spec for one step<br/>scope and acceptance criteria"]
    SPEC --> IMPL["Implement on step/NN or fix/ branch<br/>main session or subagent,<br/>tests written with the code"]
    IMPL --> CHECKS{"Local checks<br/>build (warnings as errors), tests,<br/>lint, e2e, IDE diagnostics"}
    CHECKS -- "fail" --> IMPL
    CHECKS -- "pass" --> UI["Browser check of UI work<br/>Playwright MCP, screenshot"]
    UI --> REVIEW["reviewer subagent<br/>read-only, different model<br/>(exceptions below)"]
    REVIEW -- "real bug" --> BUG["Failing test where possible,<br/>then the fix, then an entry<br/>in docs/ai-log.md"]
    BUG --> IMPL
    REVIEW -- "every finding fixed<br/>or answered" --> PR["Pull request<br/>links the spec, ticks each criterion"]
    PR --> CI{"CI: build and tests, e2e,<br/>secret scan, SonarQube gate"}
    CI -- "fail" --> IMPL
    CI -- "pass" --> MERGE["The engineer reviews and squash-merges"]
```

The rules behind each box are in [CLAUDE.md](../CLAUDE.md), the design in [PLAN.md](../PLAN.md), and the specs in [docs/specs/](specs/). In short:

- **No step without a spec.** Each spec in [docs/specs/](specs/) names its branch, links the PLAN.md sections it builds on, and lists acceptance criteria. When a spec turned out wrong, it was corrected in the same pull request
- **Tests with the code, not after.** A bug fix starts with a failing test
- **Checks before a pull request:** a build with no warnings (analyzers at `latest-recommended`, warnings as errors), the CI test set, Angular tests, lint and end-to-end tests when the UI changed, and the SonarQube for IDE findings
- **UI work is checked in a browser.** The main session opens the running app through the Playwright MCP server and takes a screenshot of new UI
- **Every review finding is fixed or answered** in the pull request. A real bug gets a failing test where one can be written, then the fix, then an entry in [docs/ai-log.md](ai-log.md)
- **The engineer merges.** Step 1 was pushed straight to `main`, because the CI check that branch protection requires didn't exist yet. From step 2 on, Claude Code opened every pull request and the engineer merged each one
- **Paid model runs need approval.** The evaluation against a hosted model runs only after the engineer approves the cost, estimated from a 3-ticket dry run

## Who implemented and reviewed each step

The reviewer is meant to run on a different model from the one that wrote the code. From step 8, implementation moved to cheaper Sonnet subagents (and, in fix pull requests from #17 on, to the dedicated `implementer` agent) while the reviewer moved to Opus, so the two still differed. **The README and PLAN.md part of step 12 and steps 13 and 14 broke that rule:** the main session (Opus 5.5) wrote them, so the same model reviewed them, as it did the Opus fixes in step 15.

| Step | Implemented by | Reviewed by |
| --- | --- | --- |
| 1. [Skeleton and workflow](specs/01-skeleton.md) | Opus 5.5 (main session) | Sonnet 5.5 |
| 2. [Tickets and knowledge base](specs/02-tickets-kb.md) | Opus 5.5 (main session) | Sonnet 5.5 |
| 3a. [Pipeline and fake provider](specs/03a-pipeline.md) | Opus 5.5 (main session) | Sonnet 5.5 |
| 3b. [Safeguards](specs/03b-safeguards.md) | Opus 5.5 (main session) | Sonnet 5.5 |
| 4. [Embeddings](specs/04-embeddings.md) | Opus 5.5 (main session) | Sonnet 5.5 |
| 5. [Suggested reply with RAG](specs/05-rag-reply.md) | Opus 5.5 (subagent, in parallel with 6 and 7) | Sonnet 5.5 |
| 6. [Summary](specs/06-summary.md) | Opus 5.5 (subagent) | Sonnet 5.5 |
| 7. [Classification](specs/07-classification.md) | Opus 5.5 (subagent) | Sonnet 5.5 |
| 8. [Tool calling](specs/08-tool-calling.md) | Sonnet 5.5 (subagent) | Opus 5.5 |
| 9. [Adversarial tests](specs/09-adversarial.md) | Sonnet 5.5 (subagent) | Opus 5.5 |
| 10. [Evaluation](specs/10-evaluation.md) | Sonnet 5.5 (subagent) | Opus 5.5 |
| 11. [UI polish and end-to-end tests](specs/11-ui-e2e.md) | Sonnet 5.5 (subagent) | Opus 5.5 |
| 12. [Final review and README](specs/12-readme.md) | Sonnet 5.5 (`implementer`, the fix branches) and Opus 5.5 (README, PLAN.md) | Opus 5.5 (same model for the README and PLAN.md) |
| 13. [OpenTelemetry tracing](specs/13-tracing.md) | Opus 5.5 (main session) | Opus 5.5 (same model) |
| 14. [OpenTelemetry metrics](specs/14-metrics.md) | Opus 5.5 (main session) | Opus 5.5 (same model) |
| 15. [OpenTelemetry structured logs](specs/15-logs.md) | Sonnet 5.5 (`implementer`), with later fixes by Opus 5.5 (main session) | Opus 5.5 |
| 16. [Request limits, follow-up telemetry and license](specs/16-request-limits.md) (fix) | Sonnet 5.5 (`implementer`) | Opus 5.5 |
| `fix/` branches, pull requests #17 to #78 | Sonnet 5.5 (`implementer`) | Opus 5.5 |
| Exception: #72 (ticket number label) | Opus 5.5 (main session) | Sonnet 5.5 (the `reviewer` instructions run on Sonnet, as its pull request records) |
| Exceptions: #77 and #79 (docs only: a PLAN.md note, the screenshot) | Opus 5.5 (main session) | No reviewer run, as their pull requests say |
| 17. [Portfolio documentation](specs/17-portfolio-docs.md) (fix), #80 and its follow-ups `fix/portfolio-docs-findings` and `fix/unsupported-claims-limitation` | Opus 5.5 (main session) | Sonnet 5.5 (the `reviewer` instructions run on Sonnet) |

The main session (Opus 5.5) wrote the specs with the engineer, ran the checks and browser checks, answered the review findings and opened the pull requests throughout.

## Bugs found and fixed

[docs/ai-log.md](ai-log.md) records every real bug found after the code was written: **66** as of 2026-12-11, each with what was done about it and, where one could be written, the test that now covers it. Grouped by who found them:

- **By the review subagent (37):** mostly bugs that span components. Two API instances starting together crashed on the migration; a stray cancellation could stop the API through the proposal expiry check; a slow caller could time out a stream after its first item; one model answer could make any number of tool calls; a failed `orders.json` load broke every lookup until restart; the cost readout miscounted replies with several model calls. The step 12 whole-project review (four reviewers over the repository in slices) and the reviews of its fixes found twelve more, most of them only visible across steps: embedding calls with no timeout, so a stalled embedding server hung a reply; a refused stream that lost its real token count; ticket-page state that followed you to the next ticket; the evaluation dropping a failed ticket's cost; the usage writer's shutdown log under-counting the rows it lost; and a Docker Compose path that couldn't set a model or keep citations with the fake model, and whose web image couldn't write its cache. The telemetry steps (13–15) added seven, nearly all about text escaping into exported data: PostgreSQL's error message in Npgsql's span event, EF Core's exception text and a search query in exported logs, tool arguments that the AI library logs at Trace, and a second OpenTelemetry logging registration that would have bypassed the filter; plus a metrics listener that could throw into a model call, and a classification counted with no saved row. A second whole-project review after step 15 found three more: reply log lines that lost their span after the first streamed event, a shutdown error marked as a failure on the expiry check's span, and integration tests that broke when the dashboard's endpoint was set
- **By tests (16):** the token estimate was below Anthropic's real count (found by the opt-in token-count check, which led to ÷ 3 instead of ÷ 4); ticket text could fake the sources block (adversarial tests); a fake assistant turn in a ticket got a proposal, and an injected ticket got the category it asked for (both found by the evaluation, which led to the injection guard); a thinking model used up the classification budget before answering; several timing tests that failed only on a busy machine, which led to a fake clock that moves only while the code waits on a timer; and a span tag call (`activity?.SetTag(..., await SaveChangesAsync())`) that skipped the database save whenever tracing was off
- **By browser checks (8):** the search page's result-count select showed 3 while searches sent 5, the ticket page's action buttons had different sizes, a summary gave the ticket number as the order number, three prompt problems in Opus 5.5's output (notes for the agent inside the customer's reply, Markdown on a plain-text page, and a customer's gender guessed from a name), and two found while taking the portfolio screenshots of T-1002: order updates dated after the tickets about them, and a proposed follow-up shown twice
- **By the engineer (5, logged as `user`):** a log export check that passed whatever was exported, a ticket list that ran past the window, ticket text that stayed narrow on wide screens, and two evaluation questions: why the "not covered" metric fell from 5/5 to 2/5 with `reply.v5` (it missed three wordings), and why citation precision fell (replies to uncovered questions filled up with unrelated facts, fixed in `reply.v6`). Most of the engineer's other corrections went into the specs, PLAN.md and CLAUDE.md

## What the log shows

These are the patterns visible in [docs/ai-log.md](ai-log.md) and the [evaluation notes](eval/README.md), not general claims:

- **Per-step reviews miss bugs that span steps.** The whole-project reviews in step 12 and after step 15, with the reviews of their fixes, found fifteen bugs in code that per-step reviews had already passed, such as embedding calls with no timeout, so a stalled embedding server hung a reply
- **A deterministic test suite can't find what a real model does.** The fake provider keeps CI fast and repeatable, but the injection guard exists because the evaluation saw `qwen2.5:7b` propose a task for a fake assistant turn, and the `reply.v5` and `reply.v6` prompt rules exist because browser checks with Opus 5.5 found agent notes, Markdown and padding in real replies
- **Telemetry is a data-leak surface.** Nearly every bug in steps 13–15 was customer or query text reaching exported spans or logs through a library's defaults, which is why exceptions are exported as their type only
- **Timing tests need a controlled clock.** Tests that passed on an idle machine failed under load until every timer ran on an injected `TimeProvider` and a fake clock that advances only while the code waits
- **The model split wasn't kept everywhere.** The README and PLAN.md part of step 12, steps 13 and 14, and the Opus fixes in step 15 were reviewed by the model that wrote them, and #77 and #79 had no reviewer run. Where the main session wrote a fix itself (#72, this documentation fix), the reviewer's instructions ran on Sonnet instead. The table above records each case
