# Architecture decision log
| ID | Decision | Status | Rationale / trade-off |
|---|---|---|---|
| ADR-001 | LUMOS name; second orbital light-beam logo | User approved | Distinct from star logo |
| ADR-002 | Mobile PWA rather than telephone gateway | User approved | No telephony dependency; mobile background limitations |
| ADR-003 | C#/.NET cloud and Windows agent | Foundation implemented; runtime roles still proposed | .NET 10/C# 14 scaffold verified; desktop session constraints remain |
| ADR-004 | Gemini conversational model + Codex CLI | Proposed | Existing resources; verify API/model/account capabilities |
| ADR-005 | Outbound SignalR; local first | Proposed | Minimize exposed PC surface; requires reliable reconnect logic |
| ADR-006 | Typed allowlisted tools; no arbitrary remote shell | Proposed | Limits blast radius; more integration work |
| ADR-007 | Scope current task to solution foundation | Implemented; owner review pending | Preserve original connectivity gate while obeying current explicit exclusions |
| ADR-008 | Four-project SLNX, shared contract boundary, exact SDK pin | Implemented | Small local build graph with verified .NET 10.0.404/C# 14 |
| ADR-009 | Empty host/library and inert console startup | Implemented | Avoid speculative protocol and template endpoints; local host defaults only |
| ADR-010 | Architecture test as initial meaningful test | Implemented | Protect reference boundaries without introducing an artificial production feature |

New ADR: context, alternatives, decision, consequences, status, date and affected files.

## ADR-007 — Foundation scope before connectivity

- **Date/status:** 2026-12-20; implemented, owner review pending.
- **Context:** PHASE_01 originally included authenticated SignalR ping; the current owner task explicitly excludes SignalR, model integration, desktop automation and deployment.
- **Alternatives:** implement the original full slice (conflicts with current instruction), or narrow this task and retain unfulfilled original criteria.
- **Decision:** complete the requested scaffold and evidence, then stop. Retain protocol/transport/negative-test/owner approval gates as pending; do not declare the original phase complete or start Phase 02.
- **Consequences:** a working build is available, but no usable personal AI connection or security claim follows. No task store is needed yet. No owner confirmation was required to follow the explicit task scope.
- **Affected files:** README, PROJECT_SPEC, PHASE_01, PROGRESS, ARCHITECTURE and DEV_LOG.

## ADR-008 — Project boundaries and deterministic SDK selection

- **Date/status:** 2026-12-20; implemented.
- **Context:** repository had only documentation and branding; SDK 10.0.404 was locally observed.
- **Alternatives:** one monolithic executable, traditional SLN, SDK roll-forward or central build properties.
- **Decision:** `Lumos.slnx`; production projects Cloud, Agent and Contracts under `src/`; xUnit Tests under `tests/`. Cloud/Agent reference Contracts, Tests references all three, Contracts references nothing. Explicit `net10.0`, nullable/implicit usings, C# 14 in every project; XML documentation for production. `global.json` requires stable SDK 10.0.404 with roll-forward disabled.
- **Consequences:** clear dependency direction and reproducible SDK choice; exact installation is required and patch changes need maintenance. Small repeated property groups remain visible in four files. Runtime integrations remain absent. NuGet versions are pinned directly; no transitive lock file added at this stage.
- **Affected files:** Lumos.slnx, global.json, four `.csproj` files, .gitignore, CODE_REFERENCE, CONCEPTS and RUNBOOK.

## ADR-009 — Minimal executable behavior and local defaults

- **Date/status:** 2026-12-20; implemented.
- **Context:** generated WeatherForecast, Class1, Hello World and empty tests do not represent LUMOS requirements.
- **Alternatives:** retain samples, invent a protocol/identity feature, add health/OpenAPI endpoints, or keep only the host and console lifecycle.
- **Decision:** remove sample types, weather HTTP request file and duplicate Development settings. Cloud remains an ASP.NET Core Web API project with no mapped application endpoints; it defaults to HTTP localhost:5140 and local host headers. Agent prints one fixed LUMOS message then exits. Contracts contains no hand-written types. Do not add OpenAPI, coverage collector or runtime packages yet.
- **Consequences:** no misleading sample API or fabricated contract; host startup still binds a socket when run and is not production-ready. Local overrides can change binding; host filtering is not authentication. HTTP is limited to local development by convention/default, not a deployable security posture. Cloud startup and HTTP behavior remain untested in this task.
- **Affected files:** Cloud Program/settings/launch profile, Agent Program, Contracts project, Tests project, CODE_REFERENCE and RUNBOOK.

## ADR-010 — Initial architecture regression guard

- **Date/status:** 2026-12-20; implemented and tested (4 cases pass).
- **Context:** scaffold has no production domain behavior to unit-test yet. An always-passing placeholder would not verify a requirement.
- **Alternatives:** assert a constant/banner string, introduce an otherwise unnecessary domain feature, or validate the required reference graph.
- **Decision:** xUnit theory reads the four `.csproj` files and checks the exact permitted references using canonical paths. Discover checkout root from the test assembly's ancestors. Use template-provided test SDK/xUnit/adapter versions; remove unused coverage collector; keep adapter private.
- **Consequences:** guard detects missing/unexpected/reverse project edges without needing runtime contract types. Source checkout is required; raw XML checks do not evaluate imported or conditional MSBuild references, nor validate runtime behavior. No code coverage percentage is claimed.
- **Affected files:** ProjectStructureTests.cs, Tests `.csproj`, CODE_REFERENCE, CONCEPTS, PHASE_01 and DEV_LOG.
