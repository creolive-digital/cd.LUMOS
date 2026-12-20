# Phase 01 — local connectivity and safe execution
Target: establish the simplest end-to-end vertical slice before voice or VPS deployment.

## Active owner task — Solution Foundation (2026-12-20)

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

## Original connectivity plan — deferred after scaffold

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
- [ ] Authenticated local ping returns pong with matching task ID
- [ ] Negative tests and offline behavior verified
- [x] Code reference, concepts, decisions, dev log and progress updated for the foundation
- [ ] Owner reviews diff and approves next phase

## First Codex prompt
Original prompt, retained for planning history (superseded for this task by the foundation boundary above): Read AGENTS.md and docs/PHASE_01.md plus referenced docs. Inspect the environment and existing repository first. Implement only the local Phase 01 vertical slice, using small reviewable changes. No external deployments, AI keys or unrestricted shell tools. Document every new public function and concept as specified in AGENTS.md. Run build and tests, report actual outputs and update phase tracker. Stop at the exit gate for owner review.
