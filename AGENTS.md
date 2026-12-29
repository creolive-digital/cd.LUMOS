# LUMOS — instructions for coding agents
- Read PROJECT_SPEC, ARCHITECTURE, SECURITY, PROGRESS and the active phase before changing code.
- Work on one small acceptance criterion at a time. Report assumptions, changed files, commands, actual test outcomes and unresolved issues.
- Never claim tests passed if they were not run. Never fabricate test results or mark deferred tests as passed.
- For every new or changed public class, method, endpoint, message, configuration or tool, update CODE_REFERENCE with signature, path, purpose, inputs, outputs, side effects, errors, security and test references. Use XML docs for public APIs; explain non-obvious private logic where useful.
- Explain new concepts in CONCEPTS; record architectural changes in DECISIONS; append work to DEV_LOG; update PROGRESS only from evidence. Update RUNBOOK when setup changes.
- Use cancellation tokens for asynchronous I/O; validate external inputs; redact secrets from logs. No secrets in git. Use least privilege and typed allowlisted commands.
- No unrestricted shell, arbitrary remote command, production credentials, destructive action, deployment or git push without explicit owner approval. Do not modify unrelated repositories.
- Before declaring done: build, run relevant tests, inspect diff, update documentation. Ask owner to review phase exit criteria.

## Autonomous Full-Phase Development Policy (effective 2026-12-28)

The owner has authorized complete major-phase development rather than individual subtask execution. The agent completes an entire major phase, then stops and reports.

**Execution rules:**
1. Continue implementation across all subtasks within the current major phase without stopping for per-subtask acceptance reviews or checkpoints.
2. Do not run the full regression suite after every small implementation change — perform lightweight compilation checks when necessary.
3. Write and maintain automated tests alongside implementation, even when their execution is deferred.
4. Run focused tests when necessary for critical security, authentication, audio processing, data integrity or architectural changes.
5. Run the complete unit, integration, JavaScript and regression test suites at the end of each major phase (Task03.09 for Phase 03; Task04.09 for Phase 04; Task05.09 for Phase 05; Task06.09 for Phase 06; Task07.09 for Phase 07).
6. Perform real Gemini API and end-to-end testing at appropriate milestone boundaries with explicit owner authorization.
7. Record untested functionality as "implemented but unverified" — never as passing.
8. Preserve all existing tests and security controls; deferred testing does not authorize unsafe production execution or deployment.
9. Keep unresolved security and environment blockers visible in the documentation (BUG_TRACKER, PROGRESS, PHASE doc).
10. If the execution context ends before the phase is complete, save a detailed checkpoint in PROGRESS.md and DEV_LOG.md so the next session can resume without repeating completed work.

**Stop conditions:** Only interrupt when a genuinely essential owner decision, missing dependency, licensing issue, or security prerequisite prevents further progress. Stop at the end of each major phase with one consolidated report covering implementation, tests, documentation, unresolved blockers and proposed next-phase architecture. Do not start the next phase automatically.

**Reporting:** Produce one consolidated phase-end report covering: (a) all implemented features with evidence; (b) full test results; (c) documentation status; (d) unresolved blockers; (e) proposed next-phase architecture.

## Phase 07 complete (Task07.09 — 2026-12-29)

**Test results**: 760 .NET pass (737 existing + 23 new), 15 JS pass. Release publish succeeded. 0 build errors. 11 new docs created. No commit/push; owner acceptance and live deployment pending.

**Phase 07** delivers final integration and production infrastructure corrections: forwarded-headers ordering fix (physical loopback check runs BEFORE UseForwardedHeaders so the loopback guard sees the wire address, not the client IP); Permissions-Policy corrected to `microphone=(self)` to allow browser voice; browser credentials now required when `productionConfig ≠ null` (Nginx-TLS path); `ScheduledTask.ClaimedAtUtc` column with 10-minute claim timeout and `ClaimTaskAsync` for atomic duplicate-execution protection; `ProductionConfiguration` example field names corrected (removed JSON comment fields that caused `JsonUnmappedMemberHandling.Disallow` to throw); cloud.env.example corrected (`LUMOS_DEVICE_TOKENS` as JSON object, `LUMOS_DB_CONFIG` as file path); sslip.io IP-based HTTPS (`207-180-224-129.sslip.io:5150`); `bootstrap.sh` one-time VPS provisioning separated from `deploy-helper.sh` recurring deployment; `.github/workflows/lumos-release-deploy.yml` version-tag CI/CD pipeline; Nginx template updated for custom public port with LUMOS_PUBLIC_PORT placeholder. Codex production execution remains unconditionally disabled.

## Phase 06 complete (Task06.09 — 2026-12-29)

**Test results**: 737 .NET pass (680 existing + 57 new), 15 JS pass. Release publish succeeded. 0 build errors. 16 new docs created. No commit/push; owner acceptance and live VPS deployment pending.

**Phase 06** introduces Ubuntu production infrastructure: `DeploymentMode` enum, `ProductionConfiguration` (fail-closed, `ValidateForProduction`), `HealthEndpoints` (/health/live /health/ready /health/status /health/db), `WorkflowExecutionEngine` (real step execution via CapabilityCoordinator, blocks L3 screen.* in automated workflows), `AgentReconnectPolicy` (bounded backoff capped at 60s), `DesignTimeDbContextFactory` (EF migrations tooling), session-bound `ActionApproval` tokens (`RequesterSessionIdHash` + cross-session theft prevention via constant-time comparison), `AgentSettings.IsRemoteHttps` (HTTPS allowed for remote VPS), `UseForwardedHeaders` with `KnownIPNetworks` (trusts 127.0.0.1 proxy only), security response headers on all responses. Deploy scripts: `deploy/ubuntu/` (vps-preflight, preflight, prepare-host, deploy, rollback, health-check, backup), nginx template, systemd template, SQL provisioning scripts (4 files). PowerShell automation: `Publish-Lumos.ps1`, `Verify-Deployment.ps1`. Codex production execution remains unconditionally disabled.

## Phase 05 complete (Task05.09 — 2026-12-29)

**Test results**: 680 .NET pass, 15 JS pass. Release publish succeeded. 0 build errors. 15 new docs created. No commit/push; owner acceptance pending.

**Phase 05** introduces `Lumos.Windows` (Windows capability engine: system info, apps, files, screen capture), persistent automation entities (ScheduledTask, Reminder, WorkflowDefinition/Execution, CapabilityExecution, ActionApproval), and all associated Cloud endpoints and browser nav. New dependency graph rules:

| Project | Allowed references |
|---|---|
| `Lumos.Windows` | Contracts, Persistence |
| `Lumos.Agent` | Contracts, **Windows** |
| `Lumos.Tests` | Cloud, Agent, Brain, Contracts, Persistence, **Windows** |

Architecture tests verify these edges. Mobile still has zero project references. Config files: `config/applications.json`, `config/workspaces.json`. Capability IDs: `system.info`, `system.battery`, `agent.health` (L1); `apps.*`, `files.*` (L2); `screen.capture` (L3); L4 permanently disabled. Owner approval (single-use token) required for L3.

## Phase 04 — Lumos.Persistence added (effective 2026-12-28)

Phase 04 introduces `Lumos.Persistence` (EF Core 10, SQLite local dev, SQL Server 2025 production). New dependency graph rules:

| Project | Allowed references |
|---|---|
| `Lumos.Persistence` | Contracts only |
| `Lumos.Cloud` | Brain, Contracts, Persistence |
| `Lumos.Brain` | Contracts, Persistence |
| `Lumos.Tests` | Cloud, Agent, Brain, Contracts, Persistence |

Architecture tests verify these edges. Mobile still has zero project references. New env vars: `LUMOS_DB_CONFIG`, `LUMOS_MEMORY_CONFIG`, `LUMOS_EMBEDDING_CONFIG`. See RUNBOOK.md for setup commands.
