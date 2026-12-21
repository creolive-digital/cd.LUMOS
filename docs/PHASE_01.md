# Phase 01 — local connectivity and safe execution
Target: establish the simplest end-to-end vertical slice before voice or VPS deployment.

## Formal closure — owner approved, 2026-12-20

The Phase 02 implementation addendum explicitly approves closing Phase 01 and proceeding with Task 02.01. The owner-side verification below (matching ID b9c5bdf2-0eb3-4da4-95d1-441ab6cd7845, Succeeded/pong, IPv4 loopback only) and earlier 45 passing tests/build evidence are preserved. Phase 01 is closed with the existing local HTTP, environment-credential and volatile-state limitations accepted as development limitations, not production readiness. Later pending-approval/hold wording below is retained as historical handoff evidence and is superseded by this approval. No deployment or automatic Git publication is authorized.

## Owner verification evidence — 2026-12-20

Environment: owner's Windows PC. The owner reported successfully executing:

```powershell
./scripts/Verify-LocalConnectivity.ps1
```

Actual output supplied by the owner (preserved verbatim):

```text
REAL PROCESS E2E: taskId=b9c5bdf2-0eb3-4da4-95d1-441ab6cd7845 resultTaskId=b9c5bdf2-0eb3-4da4-95d1-441ab6cd7845 status=Succeeded output=pong

Verified Cloud listener: IPv4 loopback only.
```

This independently records owner-side real Cloud/Agent process communication, successful pong, exact task/result ID correlation and an IPv4-loopback-only Cloud listener. It is owner-supplied execution evidence, separate from the earlier implementation-agent test runs below; no additional owner-side test counts, timings, port or Postman results are inferred.

Historical build/test evidence and known security limitations remain unchanged: isolated local HTTP/environment credentials are development-only; task persistence, recovery and deduplication are not restart-safe. This verification does not establish production security, remote readiness or formal phase closure. **Formal Phase 01 closure remains subject to explicit owner approval.**

The owner also instructed proceeding with the previously authorized Phase 02 / Task 01. That task's detailed brief/acceptance criteria are not present in this checkout or fetched origin/main. The brief was requested; the owner replied `ok wait`. Phase 02 implementation is held pending that brief, independently of the separate Phase 01 closure decision.

## Active owner task — Task 02: Authenticated local SignalR (2026-12-20)

Owner now authorizes the previously deferred Steps 2–4. Foundation architecture/startup review is acknowledged; independently rerun baseline build succeeded with 0 warnings/errors and all four existing architecture cases passed before implementation. Starting checkout: clean `main`, `95fd65b`. Implement only typed system.ping, separately authenticated owner/device roles, loopback HTTP/SignalR, bounded in-memory state, cancellation/reconnection and real transport tests. No Phase 02, deployment, arbitrary execution, automatic commit or push is authorized.

Task 02 supersedes the foundation-only restriction retained below as history. Store credentials only in process environment, never command-line arguments or tracked settings. Remote TLS/production identity, restart-safe storage and durable deduplication remain out of scope. Verified evidence is recorded below; owner exit review remains pending.

### Task 02 verified acceptance checklist

- [x] Independent baseline build 0 warnings/errors; four original tests passed; clean source inspected before changes.
- [x] Solution builds with 0 warnings and 0 errors after implementation.
- [x] Existing and new tests pass: 45 passed, 0 failed/skipped.
- [x] Owner → Cloud → authenticated Agent real WebSocket ping returns matching task ID and pong.
- [x] Separate executable processes also return matching pong; actual listener inspected as IPv4 loopback.
- [x] Missing/invalid auth, wrong roles, unsupported/malformed/expired requests, duplicates, offline devices, wrong-device reports and invalid transitions rejected.
- [x] Disconnect/reconnect, cached-result deduplication and graceful cancellation verified.
- [x] Credential configuration fails closed; synthetic test credentials only; no credentials in application logs in tested flows.
- [x] Documentation, contract, diagrams and reviewable command evidence updated; branding preserved.
- [x] Owner approves Phase 01 closure in the Phase 02 implementation addendum (2026-12-20).

Task 02 completion is subject to owner review. Later phases remain unstarted. See DEV_LOG for intermediate failures and final results; the original connectivity exit gate below now has implementation evidence.

Subsequent owner instruction `push to github` explicitly authorizes committing/publishing these verified Task 02 changes to origin/main. It supersedes the original publication restriction for this action only; it does not authorize Phase 02 or deployment or automatically close the phase exit review.

Contract before implementation: owner-only `GET /api/agents`, `POST /api/tasks`, `GET /api/tasks/{taskId}`; device-only `/agentHub`. POST accepts a versioned UTC TaskRequest for system.ping. Results are reported through the authenticated hub identity, never a body-supplied reporting identity. Request errors return safe enum codes; 400 invalid/unsupported, 401 missing/invalid auth, 403 wrong role/device, 404 unknown task, 409 duplicate/invalid state, 410 expired, 503 offline/capacity/dispatch unavailable. The accepted lifecycle is Dispatched → Running → Succeeded/Failed, or nonterminal → Expired. Identical terminal reports are idempotent; conflicting terminal reports are rejected.

## Historical Task 01 — Solution Foundation (2026-12-20)

The current owner instruction takes precedence over the broader plan retained below: implement **only the solution foundation**, then stop for review. Do not implement SignalR, Gemini, desktop automation or deployment. No commit or push is authorized. The original transport steps and phase exit criteria remain pending; completing this scaffold does not complete the original Phase 01 vertical slice.

### Foundation acceptance evidence

- [x] Inspect AGENTS.md, README, every file in docs, Git state and environment before code changes.
- [x] Create `Lumos.slnx` containing Cloud, Agent, Contracts and Tests under `src/` and `tests/`.
- [x] Reference Contracts from Cloud and Agent; reference all production projects from Tests; no outgoing references from Contracts.
- [x] Enable nullable reference analysis, C# 14 and XML documentation for production projects.
- [x] Pin SDK 10.0.404 using `global.json`; add `.gitignore`; remove WeatherForecast, Hello World, Class1 and empty template test.
- [x] Add a meaningful reference-boundary theory with four cases.
- [x] Restore, build and test locally: restore succeeded; Debug build 0 warnings/errors; tests 4 passed, 0 failed, 0 skipped.
- [x] Update documentation and preserve logo; SHA-256 evidence is in DEV_LOG.
- [ ] Owner reviews the diff and foundation evidence; decides when deferred transport work may begin.

Conflicts resolved: the original Steps 2–4 require SignalR and execution tests, prohibited by the current task, so those are explicitly deferred. The original in-memory store proposal is not needed by the scaffold. The originally proposed .NET 10 is now verified and pinned. Observed Codex CLI is 0.179.0 rather than the supplied 0.174.0; no CLI integration depends on that discrepancy. Repository hosting privacy and authentication were not independently verified.

The foundation has no public application API or protocol; Cloud starts an empty loopback host, Agent prints a message and exits, Contracts has no hand-written types. Runtime security and connectivity have not been validated. Full command evidence is in DEV_LOG; setup is in RUNBOOK.

## Original connectivity plan — subsequently authorized by Task 02

## Step 0 — environment
On Windows PowerShell:
```powershell
dotnet --info
git --version
codex --version
```
Record outputs (redact personal paths if shared). Install a supported SDK if missing. Confirm CLI authentication separately; do not paste secrets into Codex or logs.

## Step 1 — scaffold
Use a private git repository. Proposed projects: `Lumos.Cloud` (ASP.NET Core), `Lumos.Agent` (console/worker running in user session), `Lumos.Contracts` (class library), `Lumos.Tests` (xUnit). Use .NET 10 if installed; solution format may be `.slnx` with newer SDKs. Record exact commands in DEV_LOG. Keep PWA, Gemini and Codex execution out of this slice.

## Step 2 — protocol
Create typed TaskRequest, TaskResult and TaskStatus. Only tool `system.ping` (returns pong) and optionally `system.status` (non-sensitive basic agent availability). No arbitrary command strings. Validate task ID, tool name, expiry and authenticated device identity.

## Step 3 — local API + agent
Implement loopback-only cloud API, SignalR hub, authenticated agent connection using development credentials stored outside source, request dispatch and result reporting. Use separate user and device identities. Start cloud and agent in two terminals; submit ping through authenticated local test client.

## Step 4 — test
Build solution and run tests. Verify authorized ping, rejection of unauthenticated clients, unknown tool, expired task, duplicate task ID and offline agent. Test disconnect/reconnect. Verify logs contain no secrets. Record commands and actual results.

## Exit gate
- [x] SDK and local repository verified (remote privacy not verified)
- [x] Projects scaffolded and build succeeds
- [x] Authenticated local ping returns pong with matching task ID (Task 02 real sockets and separate processes)
- [x] Negative tests and offline behavior verified (Task 02 suite)
- [x] Code reference, concepts, decisions, dev log and progress updated for the foundation
- [x] Owner approves Phase 01 closure and Phase 02 / Task 01 entry (2026-12-20 addendum)

## First Codex prompt
Original prompt, retained for planning history (current Task 02 authorization and exclusions above take precedence): Read AGENTS.md and docs/PHASE_01.md plus referenced docs. Inspect the environment and existing repository first. Implement only the local Phase 01 vertical slice, using small reviewable changes. No external deployments, AI keys or unrestricted shell tools. Document every new public function and concept as specified in AGENTS.md. Run build and tests, report actual outputs and update phase tracker. Stop at the exit gate for owner review.
