# API usage and cost tracking — Task 02.01

## Task02.02 update

Cloud registers one provider manager for its lifetime; all conversations and GET /api/providers/usage use that instance. GET /api/providers/health exposes observed health/circuit/cooldown without usage duplication. Both require Owner and only read snapshots, never keys or model probes; their wait limit is5 seconds. No per-request reset or project rotation bypasses a restriction.

The owner independently verified three providers at09:50 on2026-12-21:18 input/5 output/23 total tokens, zero thought/cache. Those separate process diagnostics are historical evidence, not backfilled Cloud counters or an invoice. New Cloud counters start at zero and disappear on restart. Conversation outcome usage is final-attempt metadata; aggregate attempted work includes retries/failures/unknowns exactly as below. Numeric thought usage is permitted, private thought text/signatures are not exposed or persisted. No new price estimates/hard budget claims; no billing API calls.


`ProviderManager` maintains one serialized in-memory UsageTracker per configured provider. Credential values, prompts, generated output and raw error bodies are never stored in the tracker. Snapshot access is cancellable and waits for the current operation; state is local, not durable/distributed and not a Google billing ledger.

## Recorded fields

| ProviderUsage field | Meaning |
|---|---|
| Attempts | Transport invocations including failed/cancelled/deadline attempts; credential lookup failures/local refusal do not count |
| Successes | Usable text outcomes |
| Failures | Attempts−Successes, including output-limited/blocked/uncertain outcomes |
| ResponsesWithUsage | Attempts with prompt, candidate and total counts all reported |
| KnownInputTokens | Sum of reported promptTokenCount values only; includes cached prompt tokens |
| KnownOutputTokens | Sum of reported candidatesTokenCount values only |
| KnownThoughtTokens | Sum of reported thoughtsTokenCount values |
| KnownCachedTokens | Sum of reported cachedContentTokenCount values, a subset of prompt input |
| KnownTotalTokens | Sum of reported totalTokenCount values only |
| EstimatedCostUsd | Nullable cumulative configured estimate; null if any attempt lacks essential usage or needed prices |

TokenUsage on an individual result has nullable InputTokens, OutputTokens and TotalTokens. Missing essential values remain null/unknown, not fabricated zero. Optional cached/thought fields omitted by the provider are treated as zero. Counts must be numeric/nonnegative/≤1 billion; cached cannot exceed input; a fully reported total cannot be smaller than input+candidate+thought counts. Invalid metadata makes the response invalid. A failed HTTP response can still contribute reported valid usage. Cancelled/uncertain transport attempts count as failures with unknown usage/cost; they may have been billed upstream.

Google's [generateContent usage metadata](https://aistudio.google.com/api-reference/generate-content) distinguishes prompt, candidate, cached and thought counts. Aggregates named Known* are partial sums when ResponsesWithUsage<Attempts, not assertions that unreported usage was free.

## Configurable estimate

Per-provider rates in config (all default null): InputUsdPerMillion, CachedInputUsdPerMillion, OutputUsdPerMillion. Currency is USD; values are owner-maintained hypothetical/current tariff inputs, not fetched prices or guaranteed invoices.

```text
estimated USD = (
    (inputTokens - cachedInputTokens) * inputRate
  + cachedInputTokens * cachedInputRate
  + (candidateTokens + thoughtTokens) * outputRate
) / 1,000,000
```

Input/output rates and essential counts are required. Cached-input rate is required only if a cached count is nonzero. One unknown attempt makes the aggregate estimate null for that manager lifetime rather than showing a misleading partial total. Example used only in synthetic tests: input100, cached20, candidate10, thought5, rates2/0.5/4 produces0.00023 USD; two attempts0.00046 USD. These are test prices, not Gemini pricing claims. Taxes, tier/context thresholds, tool fees, currency conversion and provider billing reconciliation are not modeled.

No local estimated-cost hard spending cap is claimed. Configured per-provider local attempts/minute plus bounded request/output/retry settings limit application behavior, but do not replace Google quotas/billing controls. A manager-wide hold follows known quota/billing/permission/policy responses, and local rate limits never cause cross-project routing. Neither limit may be bypassed by switching references/projects, resetting instances or changing priority. Operator review is required to resolve upstream restrictions.

## Retry/cancellation accounting

Each explicit availability retry increments Attempts; failed requests can incur charges, and no idempotency guarantee exists for generation. Maximum normal attempts are bounded by MaxAttemptsPerProvider and eligible authorized providers; defaults disable alternate targets and request failover. Deadline covers queue/backoff/HTTP. A cancelled caller receives Cancelled; elapsed deadline receives DeadlineExceeded. Underlying remote processing may already have occurred. Unknown chargeable work stays unknown in accounting.

The owner smoke verifier forces MaxAttemptsPerProvider=1 and no failover. It returns ProviderProbeResult only: provider ID, safe status, whole-probe elapsed milliseconds and final available TokenUsage; no generated content/cost guess/credential/raw exception is printed. Each provider is an independent explicitly acknowledged diagnostic, not a retry route for another provider's quota-blocked request. Live smoke verification remains pending owner execution.

Automated evidence: PriorityAndCostAccountingArePerProvider, UnknownUsageOrPricesRemainUnknown, RetryAfterAndJitterAreHonored, CancellationAndDeadlinesAreBounded and MockedSmokeProbesEachProviderAtMostOnce exercise these rules without real credentials/API requests. Reconcile real charges through the owner's provider billing controls in a later approved task; do not infer bills from mock results.
