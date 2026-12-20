# Phase 01 — local connectivity and safe execution
Target: establish the simplest end-to-end vertical slice before voice or VPS deployment.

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
- [ ] SDK and repository verified
- [ ] Projects scaffolded and build succeeds
- [ ] Authenticated local ping returns pong with matching task ID
- [ ] Negative tests and offline behavior verified
- [ ] Code reference, concepts, decisions, dev log and progress updated
- [ ] Owner reviews diff and approves next phase

## First Codex prompt
Read AGENTS.md and docs/PHASE_01.md plus referenced docs. Inspect the environment and existing repository first. Implement only the local Phase 01 vertical slice, using small reviewable changes. No external deployments, AI keys or unrestricted shell tools. Document every new public function and concept as specified in AGENTS.md. Run build and tests, report actual outputs and update phase tracker. Stop at the exit gate for owner review.
