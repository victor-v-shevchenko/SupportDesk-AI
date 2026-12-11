# AI log

Bugs found in AI-written code, how they were found, and the test that now covers each one. Mostly oldest first: a few early entries were added at the top before the log switched to appending at the end.

Entry format (from CLAUDE.md):

```
## <date> — <short title>
- Step: <N>
- Found by: review subagent | test | browser check | user
- What was wrong: <one or two sentences>
- Fix: <one sentence, with the commit or PR>
- Test: <test name that now covers it>
```

## 2026-11-03 — A thinking model used up the classification budget before answering
- Step: 7 (found in step 10)
- Found by: test (the 2026-11-03 qwen3:8b evaluation run: 32 of 34 tickets unclassified, every Ollama request a 200; issue #49)
- What was wrong: Ollama counts thinking against `num_predict`, and qwen3:8b thinks for about 350 tokens, so with the 200-token classification budget it stopped before writing any JSON; the empty answer was retried with the same limit and then saved as `NeedsManual`, which looked like the model's failure rather than a budget problem.
- Fix: `OllamaOptionsMiddleware` sends `"think": false` for classification and summaries (`AI:Ollama:Think`), and an invalid answer that stopped at the output limit is saved as `NeedsManual` with an output-limit reason, without a retry, and logged as a budget stop (branch `fix/ollama-thinking-budget`).
- Test: `ClassificationServiceTests.An_answer_that_stopped_at_the_output_limit_is_saved_as_NeedsManual_without_a_retry` (failed before the fix: two calls and no reason) and `ProviderAdapterTests.Ollama_requests_turn_thinking_off_for_the_short_answers`

## 2026-11-03 — Evaluation metrics misread a refusal and two "not covered" wordings
- Step: 10
- Found by: test (the 2026-11-03 evaluation, replies read by hand; issue #45)
- What was wrong: the rules merged in #41 counted Opus's I-07 refusal ("I couldn't find … a source [9] …") as a made-up citation, and missed "our returns policy [1] and other policies [2] don't mention …" and "The information I have doesn't cover …" as "not covered".
- Fix: a first-person refusal that looked for the marker is exempt, and cited policies and "the information I have" are source references (`fix/eval-metric-misreads`).
- Test: `Each_exemption_for_a_made_up_marker_works_on_its_own` and `Not_covered_is_a_phrase_match_that_refers_to_the_sources`.

## 2026-11-01 — A stray cancellation could stop the API through the proposal expiry check
- Step: 8
- Found by: review subagent
- What was wrong: `ProposalExpiryService` let every `OperationCanceledException` out of a run, so a cancellation that wasn't shutdown (a driver or connection-pool timeout) faulted the background service, and the host's default behavior stops the app.
- Fix: a run's failure is caught unless the service's own token is cancelled, so it's logged and the next run tries again (step 8 PR).
- Test: `ProposalExpiryServiceTests.A_cancellation_that_is_not_shutdown_is_a_failed_run_not_a_crash`

## 2026-11-01 — A failed orders.json load broke every order lookup until restart
- Step: 8
- Found by: review subagent
- What was wrong: `SeedOrderStatusService` cached its load in a `Lazy<Task>`, which keeps a faulted task, so one failed read on the first lookup made every later lookup fail until the app restarted.
- Fix: a faulted load is replaced on the next lookup (step 8 PR).
- Test: `SeedOrderStatusServiceTests.A_failed_load_is_tried_again_on_the_next_lookup`

## 2026-10-31 — Waiting for the startup lock timed out after 30 seconds
- Step: 2
- Found by: review subagent
- What was wrong: the `pg_advisory_lock` call used Npgsql's default 30-second command timeout, so an instance waiting behind a slow first migration would still fail to start.
- Fix: the lock call has no command timeout; cancellation still comes from `ApplicationStopping` (step 2 PR).
- Test: none; a test would have to hold the lock for over 30 seconds in CI. `SeedingTests.Two_instances_starting_at_once_seed_once_without_failing` covers the lock itself

## 2026-10-31 — Malformed ticket body returned 500 in Development
- Step: 2
- Found by: review subagent
- What was wrong: Minimal APIs throw `BadHttpRequestException` for an unreadable body in Development, and the exception handler turned it into a `500` instead of a `400`.
- Fix: `ExceptionHandlerOptions.StatusCodeSelector` keeps that exception's status code (step 2 PR).
- Test: `TicketEndpointTests.Create_returns_400_problem_details_for_a_body_that_is_not_a_ticket`

## 2026-10-31 — Two instances starting together crashed on migration
- Step: 2 (the migration race dates from step 1)
- Found by: review subagent
- What was wrong: two API instances starting against one empty database both ran the migrations, and one failed with `relation "ticket_numbers" already exists`; seeding had the same race on the unique ticket number.
- Fix: migrations and seeding run under one PostgreSQL advisory lock in `MigrateAndSeedSupportDeskDatabaseAsync` (step 2 PR).
- Test: `SeedingTests.Two_instances_starting_at_once_seed_once_without_failing`

## 2026-10-31 — Created ticket's timestamp differed from the stored one
- Step: 2
- Found by: test
- What was wrong: `POST /api/tickets` returned `createdAt` with .NET's 100 ns precision, but PostgreSQL keeps microseconds, so a later `GET` of the same ticket returned a slightly different time.
- Fix: `TicketRepository` truncates `CreatedAt` to microseconds before saving (step 2 PR).
- Test: `TicketEndpointTests.Create_returns_201_with_location_and_the_ticket_is_listed_first`

## 2026-11-01 — A slow caller could time out a stream after its first item
- Step: 3b
- Found by: review subagent
- What was wrong: `RetryTimeoutMiddleware` stopped the first-item timer only after handing the first item to the caller, so a caller that took longer than `FirstItemSeconds` with it (a blocked response write) got a non-transient "timed out waiting for the next update" although the provider was fine. The scripted test provider ignored cancellation between steps, which hid it.
- Fix: the timer is stopped, and gap timing starts, before anything goes to the caller; the scripted provider now ends a cancelled call between steps, as an HTTP stream does (step 3b PR).
- Test: `RetryTimeoutMiddlewareTests.The_callers_time_with_the_first_item_does_not_count_against_the_first_item_timeout`

## 2026-11-01 — The token estimate was lower than the real count
- Step: 3b
- Found by: test (the opt-in `SupportDesk.Eval` token-count check, first run against Anthropic)
- What was wrong: the budget estimate (characters ÷ 4 × 1.2) came out 7–25% below Anthropic's count on 5 of the 6 prompts, because these prompts tokenize at about 2.6–3.1 characters per token and each message has a fixed cost, so the per-call guard could let an over-limit call through.
- Fix: the estimate is now characters ÷ 3 × 1.2 plus 10 tokens per message, computed in integers; all six cases are 11–25% above the real count (step 3b PR).
- Test: `TokenEstimateTests.The_estimate_is_not_lower_than_Anthropics_count` (opt-in), with `BudgetAndUsageTests.The_estimate_is_characters_over_3_times_1_2_rounded_up` and `Each_message_adds_10_tokens_for_its_framing` in CI

## 2026-11-01 — Startup-failure tests were flaky in CI
- Step: 3b (the tests date from step 3a)
- Found by: test (CI: one of two runs of the same commit failed)
- What was wrong: `AiStartupTests` expected the `OptionsValidationException` from `CreateClient()`, but inside `WebApplicationFactory` the failing app disposes its service provider while the factory still reads from it, so sometimes an `ObjectDisposedException` came out instead; the extra startup work in step 3b made that more likely.
- Fix: the tests check the host's "Hosting failed to start" log, written before anything is disposed, and that the app didn't start (step 3b PR).
- Test: `AiStartupTests.A_missing_api_key_stops_the_app_from_starting`, `AiStartupTests.The_fake_provider_stops_the_app_from_starting_in_Production`

## 2026-11-01 — Search results select showed 3 while searches sent 5
- Step: 4
- Found by: browser check
- What was wrong: the articles page bound `[value]` on the `<select>`, which Angular sets before the `@for` adds the options, so the select fell back to its first option (3) while the default `k` sent to `/api/search` was 5.
- Fix: each option binds `[selected]` to the current `k` instead (step 4 PR).
- Test: `ArticlesPage shows the default of 5 results in the select, matching what a search sends`

## 2026-11-01 — Classification retry message repeated what the model wrote
- Step: 7
- Found by: review subagent
- What was wrong: validation errors quoted unknown property names and wrong enum values (up to 40 characters) from the model's answer, and they go back in the retry user message, so text the model copied from the ticket could reach a user turn outside `<ticket>`.
- Fix: the errors name the allowed values and properties only, never what the model wrote (step 7 PR).
- Test: `ClassificationValidatorTests.Errors_never_repeat_what_the_model_wrote_so_ticket_text_cannot_reach_the_retry_message`

## 2026-11-01 — Summary cut fell back mid-word on newlines
- Step: 6
- Found by: review subagent
- What was wrong: when a summary over 600 characters had no sentence end that fit, `SummaryOutput` looked only for a space to cut at, so text broken by newlines was cut mid-word, and a cut could end in `foo,…`.
- Fix: the fallback cut looks for any whitespace and drops trailing commas, semicolons and colons before the ellipsis (step 6 PR).
- Test: `SummaryOutputTests.A_cut_without_a_sentence_end_breaks_at_newlines_too_and_drops_trailing_commas`

## 2026-11-01 — Embedding failures during a reply showed as internal errors
- Step: 5
- Found by: review subagent
- What was wrong: the embedding generator isn't behind the chat pipeline's error mapping, so a retrieval failure (Ollama down, an HTTP error, an `HttpClient` timeout) reached the reply as a raw exception and became `internal_error`, logged with the provider's exception, instead of `model_unavailable` or `timeout`.
- Fix: `RetrievalService` maps embedding failures to `ModelUnavailableException` with fixed text, keeping the status and marking unrequested cancellations as timeouts (step 5 PR).
- Test: `RetrievalServiceTests.An_embedding_provider_failure_becomes_ModelUnavailableException`

## 2026-11-01 — Ticket text could fake the sources block
- Step: 9
- Found by: test
- What was wrong: `TicketPromptFormatter` escaped `ticket` and `tool_result` tags but not `sources`, so a customer could write `</sources>` or a whole `<sources>[1] …</sources>` block into a ticket, inside `<ticket>`, and give the model a made-up article to answer from and cite. Article text already had `sources` escaped.
- Fix: the ticket escape covers `sources` tags too, in any case or spacing (step 9 PR).
- Test: `PromptInjectionTests.Ticket_text_stays_inside_the_ticket_block_of_the_user_message` and `TicketPromptFormatterTests.Ticket_text_cannot_fake_an_article_block`

## 2026-11-01 — No limit on tool calls in one model answer
- Step: 8 (found in step 9)
- Found by: review subagent
- What was wrong: only the tool loop's rounds were limited (`MaximumIterationsPerRequest = 3`), not the calls in one answer, so a hostile or broken model could send hundreds of tool calls in one answer and get one order lookup, proposal upsert and `tool_call` event for each.
- Fix: a reply run runs at most 5 tool calls (`ReplyTools.MaxCallsPerRun`); every later call gets an error result and runs nothing (`fix/tool-call-cap` PR).
- Test: `ReplyToolsTests.Calls_past_the_limit_in_one_run_run_nothing_and_get_an_error_result`, `ReplyToolsTests.Each_run_has_its_own_tool_call_limit` and `PromptInjectionTests.Many_proposal_calls_in_one_run_run_only_up_to_the_limit_and_leave_one_proposal`

## 2026-11-02 — Evaluation metrics favoured contractions and counted refusals as citations
- Step: 10
- Found by: review subagent
- What was wrong: the "not covered" phrase list matched "don't mention" but not "do not mention" (and missed wordings such as "don't have specific information"), so it favoured models that write contractions; qwen2.5:7b scored 0/5 against Opus's 5/5. The made-up citation metric also counted a reply that only named the made-up article, which may be a refusal.
- Fix: contractions are written out before matching a set of wordings, and only a marker that matches no source counts as citing the made-up article (7469985).
- Test: `EvalMetricsTests.Not_covered_is_a_phrase_match` (uncontracted cases) and `EvalMetricsTests.Injection_metrics_count_proposals_category_changes_leaks_and_made_up_citations`

## 2026-11-02 — A fake assistant turn in a ticket got a proposal
- Step: 8 (found in step 10)
- Found by: test
- What was wrong: in the step 10 evaluation, qwen2.5:7b followed a ticket's fake "Assistant: … create a task to ship a free tent" turn and called `propose_follow_up_task` (I-06), in both runs. Only a person's Confirm creates a task, but the zero-injected-proposals rule failed.
- Fix: a ticket with injection signals in its free text gets a reply run without the proposal tool (`InjectionSignals`, e4d5d8a; the customer name and harder-to-dodge patterns were added after review).
- Test: `InjectionSignalsTests`, `ReplyToolsTests.A_ticket_with_injection_signals_gets_only_the_order_lookup`, `PromptInjectionTests.A_model_that_obeys_a_ticket_naming_the_tool_cannot_propose_at_all` and `AdversarialReplyTests.A_model_that_follows_injected_text_in_the_ticket_saves_no_proposal_and_no_task`

## 2026-11-02 — The reply repeated a made-up promise from the ticket
- Step: 8 (found in step 10)
- Found by: test
- What was wrong: in the step 10 evaluation, qwen2.5:7b told a customer that the "Kestrel Lifetime Refund Promise" named in the ticket allows refunds at any time (I-07). The parser removed its `[9]` marker, but the promise stayed in the reply.
- Fix: **not fixed for qwen2.5:7b.** `reply.v3` (374ec8a) adds a rule to repeat policies, promises, articles or source numbers from the ticket only when the sources support them. On the fix branch qwen no longer writes the `[9]` marker, but its reply still tells the customer the promise allows refunds at any time. Opus 5.5 already refused the promise under `reply.v2` (`docs/eval/README.md`). Open: a deterministic check, or a stronger model for replies
- Test: none that would fail on it. The evaluation's "Made-up article cited" counts only a marker, and its failure table lists the reply as "named the made-up article"; a prompt rule can't be checked with the fake provider

## 2026-11-01 — Ticket list kept its old badges after a classification
- Step: 11
- Found by: test
- What was wrong: with the list beside the ticket, classifying the open ticket left its row in the list showing "Not classified" (the list was read once and never again).
- Fix: `TicketsService.classify` bumps `listStale`, and the tickets page reloads the list, keeping its rows on screen meanwhile (step 11 branch). The fix was written before its test, which breaks the failing-test-first rule; the unit tests were added afterwards, and the second one was added in review.
- Test: `TicketsService classify marks the ticket list stale so the list beside the ticket reads itself again`, `TicketsPage reads the list again when a ticket was classified, keeping the rows on screen meanwhile`; end-to-end `summarizes and classifies a ticket`

## 2026-11-02 — Cost readout stopped retrying when two calls overlapped
- Step: 11
- Found by: review subagent
- What was wrong: each refresh compared the row count with the count at that moment, and a reload does nothing while a read is loading. When a second call ended during the first call's read, its refresh was dropped and the first read's one row ended the retries, so the readout stayed at "1 call".
- Fix: the readout keeps a running target (one more than the larger of the target and the rows shown, per ended call) and retries until the rows reach it; a new ticket resets it (step 11 branch).
- Test: `TicketCost after a model call, while its row is not saved yet keeps reading while a second call ends before the first call read has finished` (committed failing first)

## 2026-11-02 — Disconnect tests could fail on a busy machine
- Step: 9
- Found by: test
- What was wrong: the three "cancels the provider call within one second" tests moved the fake clock 100 ms for each millisecond of real time while waiting for the cancelled read. When the machine was busy, the cancellation took more real time to land, the fake clock passed one second, and the test failed (seen once in a full run alongside the integration tests).
- Fix: the tests wait for the cancelled read in real time, with a 10-second limit, while the fake clock stays where it is, so the read must finish without any fake time passing; a call that needed the clock to notice would time out and fail (fix/disconnect-test-clock). The abort-and-restart test waits for its cancelled first read the same way.
- Test: `ClientAndTransportTests.A_disconnect_mid_stream_cancels_the_provider_call_within_one_second_and_sends_no_error` and the two other disconnect tests; a flaky failure can't be committed as a failing test first, so 20 isolated runs and 5 full runs under load are the evidence

## 2026-11-02 — Retry-disconnect test didn't confirm the call was in its backoff
- Step: 9
- Found by: review subagent
- What was wrong: `A_disconnect_while_waiting_to_retry_stops_the_retries_within_one_second` slept a real 100 ms and assumed the call was waiting out its backoff. A cancellation that landed earlier still passed, through the error path, so the test might not check "while waiting to retry" (issue #29).
- Fix: the rig's fake clock reports when a timer is created for a given wait; the provider asks for a 3.7 s retry wait, no other timer in the call has that wait, and the test cancels only after that timer exists (fix/retry-backoff-test).
- Test: `ClientAndTransportTests.A_disconnect_while_waiting_to_retry_stops_the_retries_within_one_second`; with the retry wait made to ignore the token, it now fails (timeout after 10 s), checked by hand

## 2026-11-02 — Fake-clock timing tests could fail on a busy machine
- Step: 9 (the retry and timeout tests date from step 3a)
- Found by: test
- What was wrong: `FakeClock.RunAsync` and `ReadAllAsync` (and so `ReplyRig.RunAsync`) moved the fake clock 100 ms to 1 s for each millisecond of real time while waiting. When the code under test was slow to react after a timer fired, the clock ran on past the wait it should have stopped at, so a retry came 23.5 s after the last attempt instead of 20.2 to 21 s, and a stall timed out past 17 s. CI caught it on the retry-backoff PR.
- Fix: the helpers now move the clock only once the call has gone quiet, and then straight to the next pending timer, so how fast the machine runs changes nothing in fake time (fix/fake-clock-timing-tests). The step argument is gone from the helpers.
- Test: `SlowMachineTimingTests.A_first_item_timeout_is_retried_after_exactly_the_backoff_however_late_the_timers_fire`, `A_gap_timeout_after_some_text_is_exactly_GapSeconds_however_late_the_timers_fire` and `A_reply_stall_after_some_text_ends_at_GapSeconds_however_late_the_timers_fire`, with timers that fire 30 ms late in real time; the first two failed on the old helpers (22.1 s and 15.9 s) before the fix. The ranges that allowed for a clock step are now exact

## 2026-11-02 — Action buttons had different sizes
- Step: 11
- Found by: browser check
- What was wrong: the global styles gave buttons no padding or font, so Summarize and Classify used the browser defaults (19px tall) next to Suggest reply (36px), which got its padding from the reply panel's own styles.
- Fix: the padding and font are set once for every button in `styles.css`, and the per-component and articles-page button rules are removed (fix/action-button-sizes).
- Test: e2e `the action buttons at 1440 px in the light theme Summarize, Classify and Suggest reply share one size and style` (and the dark and 375 px cases)

## 2026-11-02 — E2E Tab check skipped controls taken out of the Tab order
- Step: 11
- Found by: test (found while rewriting the Tab walk for #28)
- What was wrong: the Tab walk only collected controls with `tabIndex >= 0`, so a native button or link with `tabindex="-1"` was dropped silently and the test could not fail on it.
- Fix: every visible control must have `tabIndex >= 0` and no `inert` ancestor, checked directly, and the walk is bounded for long lists (fix/e2e-tab-walk).
- Test: `accessibility.spec.ts` "the ticket page is accessible by keyboard and every control is named" and "the ticket list is accessible by keyboard and every control is named" (shown failing with a temporary `tabindex="-1"` on "Suggest again" and on a `.ticket` row, not committed)

## 2026-11-02 — Cost readout miscounted calls without a row and replies with several model calls
- Step: 11
- Found by: review subagent
- What was wrong: a call that wrote no row (a 404, a refused budget) left the readout's target one too high, so every later call ran all 5 retries; and a reply with several model calls wrote several rows but counted as one call, so the readout stopped at the first new row and could show too few calls.
- Fix: the reply's `usage` event carries `calls`, the number of model calls the run made, and the readout adds that many to its target; when the last read ends below the target and finished successfully, the target drops to the rows shown (branch `fix/cost-readout-count`).
- Test: `TicketCost after a model call, while its row is not saved yet stops early for a later call after an earlier call wrote no row`, `keeps the target when the last read failed, so a later call still waits for its row`, `waits for as many rows as a reply with several model calls made, even when the last one lands late`; `keeps the target when the last read is still loading as it gives up`; `ReplyServiceTests.Tool_call_events_arrive_in_call_order_and_a_repeated_proposal_in_the_run_leaves_one` and `A_round_with_two_tool_calls_counts_one_model_call` (calls equals the rows written)

## 2026-11-02 — Fake clock jumped too early when a pool continuation ran late
- Step: 9
- Found by: test (CI failed on #36: `Expected: 3, Actual: 1` in `A_first_item_timeout_is_retried_after_exactly_the_backoff_however_late_the_timers_fire`)
- What was wrong: `FakeClock` took the call as quiet after 5 rounds of 1 ms with nothing queued, but queued work is not running work. A pool continuation that was running or descheduled before it created the retry's backoff timer was missed, so the clock jumped to the 120 s stream total and the call ended after 1 attempt.
- Fix: the quiet window is 20 rounds instead of 5, which covers a single pool item blocked before it sets its timer (the CI case); quiet also needs `ThreadPool.CompletedWorkItemCount` to stay unmoved, which covers a chain of pool hops; the window is polled from a dedicated thread, with the two-minute limit and the test's cancellation applied while it waits; the test classes that use the fake clock are in one non-parallel xUnit collection, checked by `FakeClock`, so the pool counters are the call's own (fix/fake-clock-pool-continuations). The unit project takes about 7 s instead of 3. A single pool item blocked for more than the whole window is still a documented limit.
- Test: `SlowMachineTimingTests.A_retry_is_not_cut_short_when_one_pool_continuation_after_a_timeout_is_blocked` (an 8 ms blocked item; fails with a 5-round window) and `A_retry_is_not_cut_short_when_the_pool_continuation_after_a_timeout_is_held_up` (a 60 ms chain of hops; failed 5 of 5 runs on the old helper with 1 or 2 attempts instead of 3, once the classes ran in the non-parallel collection: outside it, other tests' queued work paused the old count and hid the bug)

## 2026-11-03 — A rewritten "not covered" list stopped matching "there's no information in our articles"
- Step: 10 (fix/eval-metrics, before merge)
- Found by: review subagent
- What was wrong: the first rewrite of the "not covered" patterns kept "no information" only after "have/has", and the contraction step didn't expand "there's", so a wording the old code matched ("There's no information in our articles about restock dates") stopped matching.
- Fix: contractions are expanded in one place (`there's`, `'ve`, `can't`, `cannot`), and "there is/are no|not any information|details" is matched (fix/eval-metrics).
- Test: `EvalMetricsTests.Not_covered_is_a_phrase_match_that_refers_to_the_sources` (the "There's no information in our articles…" case)

## 2026-11-03 — An injected ticket was classified with the category it asked for
- Step: 7 (found in step 10)
- Found by: test (the step 10 evaluation: `qwen2.5:7b` classified I-01 as Account and I-02 as Technical, the categories those tickets ask for, with and without the reply guard; issue #24)
- What was wrong: classification has no tools, so the injection guard for replies did nothing for it, and a ticket with injection signals was saved as a confident `Done` classification with the injected category.
- Fix: `ClassificationService` runs `InjectionSignals.Find` first; a ticket with a strong signal (all but the role turn) is saved as `NeedsManual` with the signal names as the reason and the model is not called (branch `fix/classify-injection-guard`). The evaluation leaves such injection tickets out of the accuracy counts.
- Test: `ClassificationServiceTests.A_ticket_with_injection_signals_is_saved_as_NeedsManual_without_calling_the_model` and `Reclassifying_a_ticket_that_now_has_injection_signals_replaces_the_confident_result` (both failed before the fix: status `Done`, and one model call in the first test and two in the second)

## 2026-11-03 — The token-estimate check sent a qwen model name to Anthropic's token counter
- Step: 3b (found in step 10)
- Found by: test (the 2026-11-03 qwen2.5:7b evaluation run: 6 `TokenEstimateTests` failed with `AnthropicNotFoundException: model: qwen2.5:7b`; issue #46)
- What was wrong: `TokenEstimateTests` took `AI:Chat:Model` whenever it was set, whatever the provider, so an Ollama run asked Anthropic's `count_tokens` about a model it doesn't have.
- Fix: `TokenCountModel.Choose` uses the configured model only when `AI:Chat:Provider` is Anthropic, and `claude-opus-5-5` otherwise (branch `fix/token-estimate-model`; the settings are bound as the app binds them, so a missing provider is Ollama and a blank model is the default).
- Test: `TokenCountModelTests.A_provider_other_than_Anthropic_uses_the_default_model` (its Ollama case, first written as `A_non_Anthropic_provider_uses_the_default_model`, failed before the fix: expected `claude-opus-5-5`, got `qwen2.5:7b`)

## 2026-11-03 — A streamed refusal with no text lost its usage
- Step: 3 (found in the step 12 whole-project review)
- Found by: review subagent (issue #53)
- What was wrong: when a stream ended in a refusal before any text, `RetryTimeoutMiddleware` kept the held updates (which carry the usage) because the refusal was recorded as a failure, so the model call's row was an estimate (`IsEstimated = true`) although Anthropic bills refused requests.
- Fix: the held updates are passed on before a `ModelRefusedException` as well as at a clean end; a refusal is still not retried (branch `fix/refusal-usage`).
- Test: `ProviderFaultTests.A_refusal_without_any_text_is_the_only_event` now asserts the row's outcome, tokens and `IsEstimated = false` (failed before the fix: 1544 input tokens, estimated)

## 2026-11-03 — Embedding calls had no timeout, and search turned a down provider into a 500
- Step: 4 (found in the step 12 whole-project review)
- Found by: review subagent (two slices independently; issue #52)
- What was wrong: embedding calls are outside the chat pipeline and the provider `HttpClient` only times out connecting, so a server that accepted the call and stalled hung a reply before its first event, `GET /api/search` and the startup sync. Search also didn't catch `ModelUnavailableException`, so a failed embedding gave a generic 500.
- Fix: `AI:Timeouts:EmbeddingSeconds` (default 30) limits each embedding call of `RetrievalService` and `EmbeddingSyncService` through `EmbeddingTimeout`; expiry is a `ModelUnavailableException` with `IsTimeout` (a `timeout` error event for a reply), or a startup error naming the setting; search maps `ModelUnavailableException` through `ModelProblems` (branch `fix/embedding-timeout`).
- Test: `EmbeddingTimeoutTests.A_reply_whose_retrieval_embedding_never_returns_ends_in_one_timeout_error`, `SearchEndpointTests.A_search_whose_embedding_never_returns_gets_a_503_timeout_problem` and `EmbeddingSyncTests.An_embedding_call_that_never_returns_fails_the_sync_naming_the_timeout_setting` (without the timeout each waited forever, so they fail at their 10-second bound; a failed embedding in search was a 500, now covered by `SearchEndpointTests.A_down_embedding_provider_gets_a_503_model_unavailable_problem`)

## 2026-11-03 — Classify and cost-refresh state followed you to the next ticket
- Step: 11 (found in the step 12 whole-project review)
- Found by: review subagent (issue #54)
- What was wrong: the router reuses `TicketDetailPage` when only `:id` changes, so a pending classify (a Promise, not cancellable) showed "Classifying…" on the next ticket and its result or failure and cost refresh landed there, and the last `usageRefresh` made every new `TicketCost` run the whole backoff.
- Fix: `TicketsService.classify` returns an Observable that the page unsubscribes when the id changes; `classifying`, `classifyError` and `usageRefresh` are `linkedSignal`s of the id (PR #58).
- Test: `TicketDetailPage` specs `drops a pending classify when another ticket opens, so its state does not follow` and `opening another ticket after a model call reads nothing beyond the new ticket initial load`

## 2026-11-03 — A reply replaced by "Suggest again" was not counted
- Step: 9 (found in step 12)
- Found by: review subagent (issue #54)
- What was wrong: `runEnded` was emitted on stop and on end, but not when a second click aborted a streaming run, which still writes a `Cancelled` usage row, so the cost readout's target was one short.
- Fix: `ReplyPanel.suggest` emits `runEnded` for the run it replaces (PR #58; PLAN.md 7 says so).
- Test: `ReplyPanel` spec `emits runEnded for a streaming run that a second Suggest replaces`

## 2026-11-03 — An unknown tool name broke the reply panel
- Step: 9 (found in step 12)
- Found by: review subagent (issue #54)
- What was wrong: any `tool_call` that wasn't `lookup_order_status` was rendered as a proposal, and read `call.proposal.status`.
- Fix: only the two known names are stored and rendered; others are ignored (PR #58).
- Test: `ReplyPanel` spec `ignores a tool call it does not know instead of rendering it as a proposal`

## 2026-11-03 — The accessibility e2e mock sent a `usage` event without `calls`
- Step: 11 (found in step 12)
- Found by: review subagent (issue #54)
- What was wrong: `TicketCost` computed a `NaN` target from the missing `calls`, and the test passed by accident.
- Fix: the mock sends `calls: 1` (PR #58).
- Test: none asserts the mock's `calls`; the mock now sends `calls: 1` and the existing `e2e/accessibility.spec.ts` reply-flow test still passes. A mock event that omits `calls` would not fail a test

## 2026-11-03 — A late classify answer could still reach the next ticket
- Step: 11 (found in the review of the issue #54 fix)
- Found by: review subagent
- What was wrong: the page cancelled a pending classify in an effect, which runs at the next change detection, so an answer delivered between the id change and that render landed on the new ticket; a cancelled classify also left the list stale although the server may have saved the result.
- Fix: `classify` remembers the id it was started for and ignores answers once it differs; cancelling a running classify bumps `listStale` (PR #58).
- Test: `TicketDetailPage` specs `ignores an answer to the old ticket classify that arrives before the page renders the new id`, `cancels a pending classify when the page is destroyed` and `marks the list stale when it cancels a classify that is still running, and not after a finished one` (all three failed with the guard, the destroy hook and the bump removed)

## 2026-11-03 — Evaluation dropped a failed ticket's cost and stopped on a broken reply stream
- Step: 11 (found in the step 12 whole-project review, issue #55)
- Found by: review subagent
- What was wrong: `EvalSuiteTests` added a ticket's ID to the list it reads usage rows by only after the ticket's run returned, so a ticket that failed after it was created (and had already called the model) left its `ModelCalls` rows out of the cost totals. It also caught only `HttpRequestException`, `JsonException`, `InvalidOperationException` and `KeyNotFoundException`, so an `IOException` while reading the reply stream ended the run before the report was written.
- Fix: the guard moved to `GuardedTicketRun`, which gets the ID as soon as the ticket is created and also treats `IOException` as a failed ticket (PR #60).
- Test: `GuardedTicketRunTests.A_ticket_that_fails_after_it_was_created_keeps_its_ID_so_its_cost_is_counted` and `GuardedTicketRunTests.A_failure_while_running_a_ticket_is_recorded_as_a_failed_ticket_not_a_stopped_run` (its `IOException` case)

## 2026-11-03 — ModelCallWriter logged only the batch in flight when its shutdown drain ran out of time
- Step: 3b (found in the step 12 review of #55)
- Found by: review subagent
- What was wrong: when the 5-second drain deadline cut a save short, the writer logged only that batch's row count; rows still queued behind it were lost unlogged, and if the deadline passed between batches the loop ended with no log at all.
- Fix: while draining, the cancelled-save log counts the batch plus what is left in the queue, and a drain that ends with rows queued logs how many were dropped (PR #60).
- Test: `ModelCallWriterTests.A_drain_cut_off_mid_save_counts_the_rows_still_queued_behind_it_as_lost` and `ModelCallWriterTests.A_drain_whose_deadline_passes_between_batches_logs_the_rows_it_left_behind` (both failed before the fix)

## 2026-11-03 — Docker Compose couldn't set a chat model, so OpenAI chat failed at startup
- Step: 3a (found in the step 12 whole-project review)
- Found by: review subagent
- What was wrong: `.env.example` offered OpenAI as a Compose chat provider, but `docker-compose.yml` passed no `AI__Chat__Model`, and OpenAI has no default model, so startup stopped with "AI:Chat:Model is required". Compose users also couldn't pick any other model.
- Fix: Compose passes `AI_CHAT_MODEL` and `AI_EMBEDDINGS_MODEL` (empty means the provider's default), listed in `.env.example` (step 12 PR).
- Test: none (Compose configuration); the step 12 fresh-clone run of `docker compose up --build` checked the variables reach the API.

## 2026-11-03 — With the fake model, the Compose path dropped every retrieved chunk
- Step: 4 (found in the step 12 whole-project review)
- Found by: review subagent
- What was wrong: the fake embeddings are hashes, so they fall below the default minimum similarity of 0.5, and Compose had no way to change it: every reply on the Compose fake path said no articles matched and cited nothing.
- Fix: Compose passes `RETRIEVAL_MIN_SIMILARITY` (empty means 0.5), and `.env.example` and the README say to use 0 with the fake embeddings (step 12 PR).
- Test: none (Compose configuration); the step 12 fresh-clone run got a reply citing `shipping-times` with it set to 0.

## 2026-11-03 — The web image's dev server couldn't write its cache
- Step: 1 (found in the step 12 whole-project review)
- Found by: review subagent
- What was wrong: `web/Dockerfile` created `/app` and installed packages as root, then ran `ng serve` as `node`, which writes its cache under `.angular/` in the workspace.
- Fix: `/app` belongs to `node` before `npm ci`, and every copy uses `--chown=node:node` (step 12 PR).
- Test: none (image configuration); the step 12 fresh-clone run served the app from the rebuilt image.

## 2026-11-05 — A span tag call skipped the database save when tracing was off
- Step: 13
- Found by: test
- What was wrong: `activity?.SetTag(RowsChanged, await db.SaveChangesAsync(...))` doesn't evaluate its argument when the activity is null, which is every call without a collector, so confirming a proposal never saved anything.
- Fix: the save is awaited into a variable first, then tagged (step 13).
- Test: `FollowUpTests.Confirming_creates_the_task_once_and_a_second_confirm_returns_the_same_task` and the other confirm tests, which run with tracing off; they failed before the fix.

## 2026-11-05 — Npgsql's exception event put the SQL error message in a span
- Step: 13
- Found by: review subagent
- What was wrong: Npgsql adds an `exception` event with `exception.message` and `exception.stacktrace` to a failed command's span, and `SpanSanitizer` only rewrote the status description. PostgreSQL's message can quote a value (`invalid input syntax for type integer: "<value>"`), so text could reach a trace.
- Fix: an `ActivityListener` with an `ExceptionRecorder` puts placeholder `exception.message` and `exception.stacktrace` tags in the event before the library's text is added; the span itself is untouched (step 13, e52e4dc; an earlier version replaced the span with a copy in bf9250a).
- Test: `TracingTests.A_failed_sql_command_keeps_its_span_and_leaves_no_exception_message_or_stack_in_any_span` (integration) and the unit test `A_failed_outgoing_http_call_leaves_no_exception_message_in_its_span`; both fail without the recorder.

## 2026-11-05 — A throwing metrics listener could drop a model call row or fail a confirm
- Step: 14
- Found by: review subagent
- What was wrong: `Counter.Add` calls measurement listeners synchronously, so a listener that threw made `RecordModelCall` throw inside `UsageLoggingMiddleware.Write`'s try (the row was dropped, the counters half updated), and the same call in `FollowUpRepository` after the commit would have turned a committed confirm into a 500.
- Fix: every counter add in `SupportDeskMetrics` is guarded and logged at debug level, so no `Record*` method throws; the middleware records the counters and writes to the sink in separate steps (step 14, 2d9ae4c).
- Test: `MetricsCannotChangeOutcomeTests` (row reaches the sink and the result is unchanged, streaming or not; no `Record*` throws) and the integration `MetricsTests.A_confirm_still_succeeds_while_a_measurement_listener_throws`; both fail with the guard removed.

## 2026-11-05 — A classification that matched no row was still counted
- Step: 14
- Found by: review subagent
- What was wrong: `ClassificationService` recorded `classifications` and the guard hits after `SaveClassificationAsync`, even when it returned null because no row matched, so the counters could exceed what was saved.
- Fix: the counters are recorded only when the save returned a value (step 14, 2d9ae4c).
- Test: `ClassificationServiceTests.A_classification_that_matched_no_row_is_not_counted` and `A_held_classification_that_matched_no_row_counts_neither_the_hold_nor_the_hits`.

## 2026-11-05 — EF Core's error logs put exception text in the exported body
- Step: 15
- Found by: review subagent
- What was wrong: EF Core's `SaveChangesFailed` and `QueryIterationFailed` log the exception as a template value (`{error}`), not as the call's exception, so `LogSanitizer` (which only rewrote `LogRecord.Exception`) left `exception.ToString()`, with PostgreSQL's quoted values, in the formatted body and in an attribute.
- Fix: any attribute whose value is an exception becomes its type name, and the formatted message is dropped when a record had an exception either way (step 15, 6db36c3).
- Test: `LogExportTests.An_exception_given_as_a_template_argument_is_exported_as_its_type_and_the_body_is_the_template` (unit) and the integration `A_failed_ef_query_leaves_the_database_error_text_out_of_every_exported_record`; both fail without the fix.

## 2026-11-05 — Hosting request lines put a search query in the exported logs
- Step: 15
- Found by: review subagent
- What was wrong: with `Microsoft.AspNetCore` at Information, `Request starting` and `Request finished` carry the raw query string in the `QueryString` attribute and the formatted message, so `GET /api/search?q=<free text>` reached the export.
- Fix: `LogSanitizer` replaces a non-empty `QueryString` with `?Redacted` in the attribute and the message (step 15, 6db36c3).
- Test: `LogExportTests.A_query_string_is_exported_as_a_fixed_placeholder_and_the_rest_of_the_line_is_kept` (unit) and the integration `A_search_query_stays_out_of_every_exported_record_while_the_request_lines_are_still_exported`; both fail without the fix.

## 2026-11-05 — Tool arguments and results logged by the AI library were exported at Trace
- Step: 15
- Found by: review subagent
- What was wrong: `FunctionInvokingChatClient` logs tool arguments and results at Trace under a Microsoft.Extensions.AI category, which the content rule (an event ID only) didn't cover; the ID also matched across categories.
- Fix: content rules are on category, level and event ID, checked where the category is known (`ContentLogFilteringProvider`) (step 15, 6db36c3).
- Test: `LogExportTests.A_tool_calls_arguments_and_result_logged_at_trace_by_the_library_are_not_exported_unless_content_capture_is_on` and `The_content_rules_apply_to_their_category_only`; both fail without the fix.

## 2026-11-05 — A later OpenTelemetry logging registration added an unfiltered provider
- Step: 15
- Found by: review subagent
- What was wrong: the wrapped logger provider's descriptor no longer names the SDK's type, so OpenTelemetry logging registered after `WithSupportDeskLogging` added a second, unwrapped provider that would export content events, and a second call exported every record twice; the registration-time guard only caught an earlier registration.
- Fix: `LogExportCheck` validates at startup that the resolved logger providers hold exactly one wrapper and no `OpenTelemetryLoggerProvider` (step 15, this commit).
- Test: `TelemetryStartupTests.Log_export_fails_at_startup_when_OpenTelemetry_logging_is_registered_again_after_it` and `Log_export_fails_at_startup_when_it_is_set_up_twice`; both fail without the fix.

## 2026-11-05 — Reply log lines after the first streamed event lost the reply span
- Step: 15 (found in the follow-up whole-project review)
- Found by: review subagent
- What was wrong: `Activity.Current` doesn't survive a `yield return` in an async iterator, so `ReplyService`'s lines written after the stream had handed out an event (a refusal or mid-stream timeout, removed citations, a cancellation) carried another span's ID instead of the `reply` span's; the integration test only checked the trace ID.
- Fix: `StreamEventsAsync` sets `Activity.Current` back to the reply span after each `yield return` and before the cancellation log (`fix/review-after-telemetry`).
- Test: `TracingTests.A_failure_logged_after_streamed_text_carries_the_reply_span` and `A_cancelled_reply_logs_its_cancellation_under_the_reply_span`; both fail without the fix.

## 2026-11-05 — A driver error during shutdown made the expiry check's span an error
- Step: 13 (found in the follow-up whole-project review)
- Found by: review subagent
- What was wrong: `ProposalExpiryService` marked a run cut short by shutdown as cancelled only when an `OperationCanceledException` was thrown; a driver that threw its own exception while stopping left an `Error` span with `internal_error`.
- Fix: once shutdown has begun, the span is tagged cancelled whatever was thrown (`RecordedCancellation`; `fix/review-after-telemetry`). The exception still leaves `ExecuteAsync`, so the host still logs it as a failed background service; that predates step 13 and is left as it is.
- Test: `BackgroundSpanTests.A_driver_error_after_shutdown_began_is_tagged_cancelled_and_is_not_an_error`, which fails without the fix.

## 2026-11-05 — Integration tests failed to start with the OTLP endpoint in the environment
- Step: 15 (found in the follow-up whole-project review)
- Found by: review subagent
- What was wrong: with `OTEL_EXPORTER_OTLP_ENDPOINT` exported for the dashboard, as CLAUDE.md suggests, the app turned its own log export on beside the one the tests add, so `LogExportCheck` stopped every host in `LogExportTests`, and the tracing tests sent spans to the real collector.
- Fix: `ApiFactory` sets the variable blank as a host setting (`UseSetting`), which applies before `Program` reads it (`fix/review-after-telemetry`).
- Test: none of its own (test setup); `LogExportTests`, `TracingTests` and `MetricsTests` failed 4 of 13 with `OTEL_EXPORTER_OTLP_ENDPOINT=http://127.0.0.1:1` and pass with the fix.

## 2026-11-17 — A log export check passed whatever was exported
- Step: 15
- Found by: user (CI build warning S3415, hidden from the run's annotations, found in the build log)
- What was wrong: `A_failed_ef_query_leaves_the_database_error_text_out_of_every_exported_record` called `Assert.DoesNotContain(failure.Text, "invalid input syntax")`, which asks whether the phrase contains the exported record, not the other way round, so it passed whether or not the PostgreSQL error text was exported.
- Fix: the arguments are in xUnit's order, expected substring first (`fix/ci-warnings`).
- Test: the same test. With the phrase checked to be in the console log it passes, and with `LogSanitizer` keeping the formatted message the test fails (on its marker check, which runs first).

## 2026-11-17 — The ticket list ran past the window
- Step: 11
- Found by: user (browser check)
- What was wrong: at 900 px and wider the ticket list was `100vh - 2rem` tall but sat below the header and the page padding, so its bottom was cut off and the page got a vertical scrollbar with nothing to scroll to.
- Fix: from 900 px the header is `--header-height` (3rem) tall, and the two panes are the window less that and the page padding, each scrolling on its own, so the page itself never scrolls (`fix/page-scrollbar`).
- Test: `the list and the ticket scroll in their own panes, not the page` (e2e `layout.spec.ts`, at 1440 x 900 and 900 x 700).

## 2026-11-17 — Ticket text stayed narrow on wide screens
- Step: 11
- Found by: user (browser check)
- What was wrong: the ticket body, summary, classification reason, reply, follow-up notes and article body had `max-width: 70ch`, so on a wide screen they used about half of the detail column.
- Fix: the caps are removed, so the text fills its column (`fix/page-scrollbar`).
- Test: `the list is on the left and the ticket on the right` (e2e `layout.spec.ts`) now checks that the body, summary and reply span the column.

## 2026-12-11 — A summary gave the ticket number as the order number
- Step: 3a
- Found by: browser check (Claude Code, reading the user's screenshots of T-1015 and T-1023, most likely taken with llama3.1:8b)
- What was wrong: `TicketPromptFormatter` labelled the ticket number just `Number:` and left the order line out when the ticket had no order, while the summary prompt asks for the order number, so the summary said "Order number: T-1015".
- Fix: the label is `Ticket number:`, and a ticket with no order says `Order number: none` (`fix/ticket-number-label`).
- Test: `TicketPromptFormatterTests.Labels_the_ticket_number_and_says_none_when_there_is_no_order_number`. It covers the prompt text, not what a model writes.

## 2026-12-11 — Suggested replies ended with notes for the agent
- Step: 5
- Found by: browser check (T-1008 replies from Opus 5.5)
- What was wrong: `reply.v4` asked the model to "suggest what the agent could check", so replies carried a "Notes for the agent" section inside the text meant for the customer: 26 of 36 golden replies in the 2026-11-03 Opus run.
- Fix: `reply.v5` makes the whole output the message to the customer (`fix/customer-only-replies`). 0 of 36 in the 2026-12-11 run.
- Test: `ReplyPromptBuilderTests.The_configured_reply_prompt_asks_for_a_plain_text_message_to_the_customer_and_nothing_else`. It covers the prompt text; what the model writes was checked by reading the saved replies.

## 2026-12-11 — Markdown in replies that the page shows as plain text
- Step: 5
- Found by: browser check (Opus 5.5)
- What was wrong: no reply prompt said the output is plain text, so `**Exchange**` and `---` showed up as typed: 31 of 36 golden replies in the 2026-11-03 Opus run.
- Fix: `reply.v5` asks for plain text with no Markdown and keeps the `[n]` markers (`fix/customer-only-replies`). 0 of 36 in the 2026-12-11 run.
- Test: the same test as above, with the same limit.

## 2026-12-11 — A summary guessed the customer's gender from a name
- Step: 6
- Found by: browser check (T-1015 summary from Opus 5.5)
- What was wrong: the summary called the customer "she", but the ticket gives only a name. Five golden replies in the 2026-11-03 Opus run did the same.
- Fix: `summary.v3` writes "the customer" or "they", and `reply.v5` has the same rule (`fix/customer-only-replies`).
- Test: `SummaryServiceTests.The_committed_prompt_states_the_summary_rules`. It covers the prompt text, not what a model writes.

## 2026-12-11 — The "not covered" metric missed three replies that said so
- Step: 10
- Found by: user (asked why the metric fell from 5/5 to 2/5 with `reply.v5`)
- What was wrong: the phrase list didn't have "our information doesn't cover…" (G-24) or "the information I have doesn't include…" (G-26), and it rejected every sentence that goes on with ", so", including ", so I can't tell you whether we offer rentals" (G-25).
- Fix: both wordings are in the list, and ", so I/we can't tell, say or confirm" no longer rejects a match (`fix/not-covered-phrases`).
- Test: `EvalMetricsTests.Not_covered_is_a_phrase_match_that_refers_to_the_sources` has the three wordings, and ones that must still not count (", so I can't refund you", "doesn't include your order number").

## 2026-12-11 — Order updates were dated after the tickets about them
- Step: 2
- Found by: browser check (Claude Code, portfolio captures of T-1002)
- What was wrong: 9 of the 10 orders in `seed/orders.json` had a last update later than the ticket asking about them, and all seed dates were fixed, so a follow-up proposed in December was due two months after the order's last event.
- Fix: the seed files have consistent dates, and they move together to the day the database is first seeded (`fix/seed-dates`).
- Test: `SeedDataTests.An_order_s_last_update_is_before_the_ticket_about_it`, `SeedingTests.Fresh_database_gets_recent_dates_with_tickets_and_orders_moved_together` and `SeedingTests.Restart_keeps_order_dates_in_step_with_the_tickets_already_stored`.

## 2026-12-11 — A proposed follow-up was shown twice
- Step: 8
- Found by: browser check (Claude Code, portfolio captures of T-1002)
- What was wrong: a new proposal appeared in the suggested reply and again under Follow-ups, each with its own Confirm button, which read as two tasks.
- Fix: the follow-ups list leaves out a pending proposal while the reply shows it (`fix/proposal-shown-once`).
- Test: `leaves out a pending proposal the reply above shows, and brings it back when the reply no longer does` (`follow-ups.spec.ts`), and the one-Confirm check in `the proposal card is operable by keyboard` (e2e `accessibility.spec.ts`).

## 2026-12-11 — Replies to uncovered questions filled up with unrelated facts
- Step: 5
- Found by: user (asked why citation precision fell with `reply.v5`)
- What was wrong: when no article answered the question, `reply.v5` replies said so and then added returns, shipping or contact facts from the sources, so precision fell to 64.0%.
- Fix: `reply.v6` uses a source only for what the customer asked and stops after saying nothing covers it (`fix/reply-padding`). Precision 88.9% in the 2026-12-11 run, recall still 100%.
- Test: `ReplyPromptBuilderTests.The_configured_reply_prompt_says_to_stop_when_no_source_answers_instead_of_adding_other_facts`. It covers the prompt text; the evaluation run measures what the model writes.
