# Fix: reorganize the README and docs for portfolio readers

- **Branch:** `fix/portfolio-docs`
- **Depends on:** step 12 (the README) and every later fix that changed it, up to #79 (the screenshot)
- **Design:** none changes. PLAN.md stays the source of truth; this fix only adds a row to PLAN.md 12
- **Why a fix, not a step:** it changes no behaviour. It reorganizes the documentation step 12 wrote, which grew with every later step, and corrects claims that went stale

## Goal

Someone opening the repository for the first time (a recruiter, an engineering manager, a senior developer or a possible client) should understand within two minutes what the project does, what makes it technically interesting, and how it was built, and still reach every detail the README holds today through a link.

The step 12 README answered "what is everything" in one 207-line page: quick start for three setups, five design notes, three tables of numbers and a summary of the bug log. Its key points are hard to find, and several numbers went stale after it was written:

- The screenshot caption says it was taken with the fake provider; since #79 the image is a real Claude Opus 5.5 run
- The bug summary says 66 in all, but its groups add up to 62 (37 + 16 + 6 + 3); the log has 66 entries: 37 + 16 + 8 + 5
- The test counts are from 2026-11-17, before #70–#78 added tests
- The SonarQube Cloud numbers are from 2026-11-05 (`540e8e2`)
- The implemented-by table ends with "`fix/` branches from #17 on" and doesn't say that #72 was written by Opus 5.5 and reviewed by Sonnet 5.5
- Ten committed telemetry screenshots in `docs/images/` aren't linked from any document

## Scope

**README** (the portfolio landing page), in this order:
1. **Overview:** what the app does and for whom, why it's technically interesting, and that it's an independent portfolio project with a fictional store, not a deployed product. The CI, quality gate and coverage badges and the ticket-page screenshot, with a caption that says how it was taken
2. **Key capabilities:** classification, summary, cited replies, streaming, order lookup, human-confirmed follow-ups, configurable providers. What each one does for a support agent, with no invented business outcomes
3. **Engineering highlights:** for each of the pipeline, stream-aware retries and timeouts, token and spending limits, prompt-injection defenses, proposals instead of actions, citation checks, deterministic tests with a fake provider, and telemetry: the problem, the solution, the benefit, and a link
4. **Architecture:** a Mermaid diagram drawn from the code (projects, services, middleware, adapters, background services, telemetry), and the stack
5. **Quick start:** the complete Docker Compose path with the fake provider (no key, no Ollama), with its settings, the expected startup log lines, the scripted tickets and what the fake provider can't show. The dev container, other providers and telemetry move to `docs/getting-started.md`
6. **Quality and validation:** each test suite with a count re-run on this branch (date and commit), CI jobs, the quality gate, security scanning, and the evaluation as a separate, opt-in real-model measurement. Older measurements say when they were taken
7. **AI-native development workflow:** a Mermaid diagram of spec → implementer → checks → reviewer → pull request → human merge, who decided what, the model split and where it broke, and the bug log
8. **Documentation:** a table linking every document
9. **Scope and limitations:** the non-goals and the "Possible improvements" list, kept with that heading (spec 16 refers to it)
10. **License**

**Supporting documents** (new), each linked from the README:
- `docs/architecture.md`: components, the request flow of one reply, the README's design notes moved here whole (pipeline, retries, streaming and citations, proposals, injection defenses, token budget and request limits), and telemetry with the screenshots. Links to PLAN.md for detail instead of copying it
- `docs/getting-started.md`: the dev container, switching providers, Ollama notes, larger local models, telemetry; commands link to the CLAUDE.md table
- `docs/testing.md`: the test suites in detail, CI, code quality and SonarQube Cloud, the evaluation results table with every caveat, linking to `docs/eval/`
- `docs/ai-engineering.md`: the workflow, the implemented-by and reviewed-by table for every step and fix, the bug log summary by who found each bug, and lessons the log and the evaluation notes record

**Corrections** (all from evidence in the repository, PR descriptions or SonarQube Cloud):
- The screenshot caption: Claude Opus 5.5 with `reply.v6` on 2026-12-11 (#79); the quick start's fake provider shows the same page with scripted text
- The bug counts, recounted from `docs/ai-log.md`
- Test counts re-run on this branch; SonarQube Cloud numbers read from its API, with the date and analysed commit; the 2026-11-05 numbers stay as a dated snapshot
- The model table gets a row for #65–#78 (Sonnet 5.5 `implementer`, Opus 5.5 reviewer, as the user confirmed for this spec), with #72 as the exception its PR records

## Out of scope

- Any change to code, tests, prompts, configuration, CI or infrastructure
- Editing the specs, the evaluation reports or `docs/ai-log.md` (other than adding this spec)
- New measurements that cost money: no evaluation runs

## Acceptance criteria

- [ ] The README explains what the project is, what it shows and how it was built in a two-minute read, with the main technical differentiators before the quick start
- [ ] The quick start is complete: following it from a fresh clone starts the app with the fake provider, with no key or Ollama
- [ ] The architecture and workflow diagrams show only components and steps that exist, and render on GitHub
- [ ] Every technical claim is supported by the code, PLAN.md, a spec, a report, the log or a PR
- [ ] Every number says when it was measured; current numbers come from a run on this branch or SonarQube Cloud's latest analysis, and older ones are labelled as history
- [ ] Everything removed from the README is in a linked document: design notes, provider setup, telemetry, the full test table, code quality, the model table, the evaluation table and the bug summary
- [ ] Every relative link, anchor and image in the changed documents resolves (checked with a script), and every command in them matches the CLAUDE.md table or the code
- [ ] The project's limitations stay explicit: non-goals, possible improvements, the evaluation's approximate metrics, and the unscanned dependencies
- [ ] No file outside `README.md`, `docs/` and PLAN.md 12 changes
- [ ] The `reviewer` subagent checked accuracy, completeness and presentation, and every finding is fixed or answered in the pull request

## Follow-up: findings after the merge

Branch `fix/portfolio-docs-findings`, after #80. A read of the merged docs found claims that were too strong and things that were missing. Still documentation only, but it also touches the brief and this folder, which the scope above left out:

- [ ] The same-model review exceptions name the README and PLAN.md part of step 12 everywhere they're listed, and the README says which model implemented which steps
- [ ] The README doesn't claim more than the repository shows: tests for bugs (59 of 66), what the reviewer can read, who implements, and the evaluation's denominators and leak check
- [ ] The README tells three bugs from the log, each with its lesson
- [ ] Each current defect is stated once, under Known limitations; authentication and production hosting are stated once, under Out of scope (this replaces the authentication bullet that spec 16 put in Possible improvements)
- [ ] The README and `docs/getting-started.md` say how to stop the app and reset the database
- [ ] Test counts link to a CI run on `main`
- [ ] `docs/ai-engineering.md` says "the engineer", `SupportDesk-AI.md` says who wrote it and when, and `docs/specs/README.md` says where each spec's criteria were ticked off and which stayed open
- [ ] The engineering highlights are grouped by theme
- [ ] Known limitations says that a reply's claims aren't checked against the articles (branch `fix/unsupported-claims-limitation`)

## Review focus

Accuracy of every claim and number against the repository, and whether anything the step 12 README held is now unreachable.
