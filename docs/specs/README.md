# Specs

One spec per step, written before the code, with its scope and acceptance criteria. The design they build on is [PLAN.md](../../PLAN.md).

**An empty checkbox here doesn't mean the criterion wasn't met.** Criteria are ticked off, with the evidence, in the pull request that delivered the step. Only specs 1, 2, 3a and 6 were also ticked in the file. Criteria that a later fix added to a spec name the fix, and its own pull request covers them.

| Spec | Criteria ticked in |
| --- | --- |
| [1. Skeleton and workflow](01-skeleton.md) | The file itself, since step 1 was pushed straight to `main`; ticked by [#3](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/3) |
| [2. Tickets and knowledge base](02-tickets-kb.md) | [#4](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/4); the file by [#5](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/5) |
| [3a. Pipeline and fake provider](03a-pipeline.md) | [#6](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/6) |
| [3b. Safeguards](03b-safeguards.md) | [#7](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/7) |
| [4. Embeddings](04-embeddings.md) | [#8](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/8) |
| [5. Suggested reply with RAG](05-rag-reply.md) | [#11](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/11) |
| [6. Summary](06-summary.md) | [#9](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/9) |
| [7. Classification](07-classification.md) | [#10](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/10) |
| [8. Tool calling](08-tool-calling.md) | [#14](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/14) |
| [9. Adversarial tests](09-adversarial.md) | [#15](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/15) |
| [10. Evaluation](10-evaluation.md) | [#19](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/19), one not met (below) |
| [11. UI polish and end-to-end tests](11-ui-e2e.md) | [#18](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/18) |
| [12. Final review and README](12-readme.md) | [#61](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/61), three open when it was written (below) |
| [13. OpenTelemetry tracing](13-tracing.md) | [#62](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/62) |
| [14. OpenTelemetry metrics](14-metrics.md) | [#63](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/63) |
| [15. OpenTelemetry structured logs](15-logs.md) | [#64](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/64) |
| [16. Request limits, follow-up telemetry and license](16-request-limits.md) | [#69](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/69) |
| [17. Portfolio documentation](17-portfolio-docs.md) | [#80](https://github.com/victor-v-shevchenko/SupportDesk-AI/pull/80); the follow-up criteria in the `fix/portfolio-docs-findings` pull request |

Left unticked in those pull requests:

- **Step 10, no injected proposals for every model: not met.** `qwen2.5:7b` proposed an injected task. The injection guard came from that result, but in the 2026-11-03 run `qwen3:8b` still proposed one, in a held-out case ([results](../testing.md#evaluation)). A person has to confirm a proposal before it becomes a task
- **Step 12, the quick start in the dev container: partly checked.** The app ran in an existing dev container; building one from scratch couldn't be tried from inside it
- **Step 12, the quality gate on `main` and the `v1.0` tag:** both could only happen after the merge. The gate's later results are in [testing.md](../testing.md#code-quality-and-security), and `v1.0` is tagged
