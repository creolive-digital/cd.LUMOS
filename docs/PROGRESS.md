# Development tracker

## Release Candidate Finalization — 2026-12-29

| Check | Result |
|---|---|
| `dotnet build` | **0 errors** (23 pre-existing warnings) |
| `dotnet test` (816 tests) | **816 passed, 0 failed** |
| JsonElement deserialization bug | Fixed: `BridgeResponse.Result` changed from `object?` to `JsonElement?`; callers use `.GetString()` — `CaptureScreenAsync` and `LaunchApplicationAsync` now correctly extract string payloads |
| Pipe client impersonation level | `PipeSessionBridgeClient`: all pipe connections now use `TokenImpersonationLevel.Identification` (was `None`) so the server can verify caller identity via `RunAsClient` |
| Pipe server identity check | `SessionBridgeServer.HandleConnectionAsync` calls `IsAuthorizedClient` immediately after accept; rejects all callers whose SID is not NetworkService (`S-1-5-20`), SYSTEM (`S-1-5-18`), or Administrators; silently closes pipe without disclosing error details |
| Approval requirements inside IPC | Confirmed: `WindowsCapabilityPolicy.CheckAsync` validates L3 approval tokens before `ScreenCaptureCapability` and `LaunchApplicationCapability` route to the bridge. The bridge only receives pre-approved requests |
| Session bridge reconnection | `PipeSessionBridgeClient.StartReconnectLoop` launched from `Program.cs` using `IHostApplicationLifetime.ApplicationStopping` token; probes every 30 s; `IsAvailable` updated after each probe — bridge auto-recovers when Desktop restarts after logout/login |
| Service reconnect lifecycle | `Program.cs` uses `appLifetime.ApplicationStopping` to cancel the reconnect loop on clean service shutdown |
| Installer fix — icon path | `lumos-setup.iss` corrected: `Source: "lumos.ico"` (relative to installer\ dir) was `Source: "installer\lumos.ico"` which resolved incorrectly |
| Installer fix — USERDOMAIN constant | `{userdomain}\{username}` replaced with `{%USERDOMAIN}\{%USERNAME}` (Inno Setup env-var expansion syntax) |
| Installer build | `LUMOS-Setup-1.0.1.exe` built successfully with Inno Setup 6.7.3 at `artifacts/installer/` |
| No runtime sample data | `Lumos.Persistence` has no seeding; `Lumos.Cloud` has no hardcoded test data |
| User isolation confirmed | All conversation and memory queries pass `GetUserId(user)` (from `user-id` claim) to repositories; `ConversationRepository` and `MemoryRepository` enforce `.UserId == userId` on every read/write |
| Code signing unavailable | EV certificate not present — installer is unsigned; `UpdateChecker` download link opens unsigned zip; CI workflow uploads the unsigned installer to GitHub Releases. Document separately — see notes below |
| Install (manual step required) | Installer cannot be launched with UAC elevation from the development shell. Owner must run `artifacts\installer\LUMOS-Setup-1.0.1.exe` manually with admin rights |
| E2E verification | Pending installer execution. E2E checklist: service registers + auto-starts, Desktop launches, EnrollmentWindow enforces HTTPS, pairing succeeds, Gemini chat responds, memory persists, screen capture routes via bridge, app launch routes via bridge |

**Code signing note:** An EV (Extended Validation) code-signing certificate is required to sign the installer and binary. Without it, Windows Defender SmartScreen will show an "Unknown publisher" warning on first run. Signed automatic updates are also unavailable — the `UpdateChecker` downloads a release from GitHub Releases which is an unsigned .zip. These features are blocked on external certificate procurement and are explicitly not part of this release.

**RC Finalization complete (code changes).** 816 .NET tests pass. Owner must run installer manually then perform E2E verification before authorizing the release tag push.

## Product Stabilization — 2026-12-29

| Check | Result |
|---|---|
| `dotnet build` | **0 errors** |
| `dotnet test` (816 tests) | **816 passed, 0 failed, 0 skipped** |
| Windows capabilities in Agent | `Program.cs` calls `AddWindowsCapabilities`; `AgentWorker` injects `ICapabilityExecutor` and passes it to `AgentRuntime` — capabilities were previously non-functional (capabilityExecutor always null) |
| Agent config links | `applications.json` and `workspaces.json` now linked/published with the Agent binary |
| Service auto-start | Installer changed from `start=demand` to `start=auto` — service restarts after every reboot once config is written |
| Service failure recovery | `sc failure` configures auto-restart: 5 s / 10 s / 30 s intervals, 24 h reset |
| Service user permissions | `sc sdset` SDDL grants Interactive Users start+stop+query without elevation |
| Service config ACLs | Replaced Authenticated Users FC with: `SYSTEM:(OI)(CI)F`, `Administrators:(OI)(CI)F`, `NetworkService:(OI)(CI)RX`, `{userdomain}\{username}:(OI)(CI)F` |
| Session bridge — interface | `ISessionBridge` + `NullSessionBridge` added to `Lumos.Windows/SessionBridge/` |
| Session bridge — Agent client | `PipeSessionBridgeClient.cs` in Lumos.Agent: named pipe client, registered via `services.Replace` in service mode |
| Session bridge — Desktop server | `SessionBridgeServer.cs` in Lumos.Desktop: named pipe server started at Desktop launch, handles `screen.capture` and `apps.launch` requests from the Agent service |
| Session bridge — ScreenCapture | `ScreenCaptureCapability` accepts `ISessionBridge`; routes via bridge in service mode; raises descriptive error when bridge unavailable |
| Session bridge — LaunchApp | `LaunchApplicationCapability` accepts `ISessionBridge`; routes via bridge in service mode |
| WebView2 navigation restriction | `NavigationStarting` handler blocks URLs outside the LUMOS server origin; external links open in default browser |
| WebView2 microphone scoping | `OnPermissionRequested` checks `e.Uri` against server origin; only grants microphone for the LUMOS server — not for any external origin |
| HTTPS enforcement | `EnrollmentWindow.ValidateInputs` rejects `http://` for non-localhost addresses with a clear error |
| UpdateChecker download URL | `UpdateChecker` stores `html_url` from GitHub release; `OnBalloonClicked` opens URL in default browser; `App.xaml.cs` wires balloon click handler |

**Product Stabilization complete.** 816 .NET tests pass. Changes uncommitted — owner authorization required.

## Phase 08 — Product Hardening — 2026-12-29

| Check | Result |
|---|---|
| `dotnet build` | **0 errors** |
| `dotnet test` (816 tests) | **816 passed, 0 failed, 0 skipped** |
| `node --test Verify-MobileShell.mjs` (15 tests) | **15 passed, 0 failed** |
| Per-user data isolation — conversations | `IConversationRepository` + `ConversationRepository` + `BrowserPersistentConversationEndpoints`: all list/get/create/rename/delete/count scoped to `Guid? userId` from `user-id` claim |
| Per-user data isolation — memory | `MemoryFilter.UserId`, `IMemoryRepository.CountAsync(Guid?)`, `MemoryRepository` filters; `BrowserMemoryEndpoints` extracts userId; create sets `MemoryRecord.UserId` |
| Windows Service integration — Agent | `AgentConfigFile.cs`: reads/writes `%ProgramData%\LUMOS\service\{agent-config.json,agent-token.bin}`; DPAPI `LocalMachine` scope; `AgentSettings.Load` tries env vars first, then config file |
| Windows Service integration — Desktop | `AgentProcess.cs`: detects installed `"LUMOS Agent"` service via `ServiceController`; writes service config after enrollment; starts service when present, falls back to child process |
| Windows Service integration — Installer | `lumos-setup.iss` elevated to `PrivilegesRequired=admin`; `[Run]` section: `sc create ... start=demand obj=NT AUTHORITY\NetworkService`; creates `%ProgramData%\LUMOS\service\` with Authenticated Users write ACL; `[UninstallRun]`: `sc stop` + `sc delete` |
| Desktop WebView2 microphone | `MainWindow.xaml.cs`: `PermissionRequested` handler grants `CoreWebView2PermissionKind.Microphone`; session cookies persist across window open/close |
| Desktop automatic update check | `UpdateChecker.cs`: checks GitHub releases API on startup, once per 24 h; shows tray balloon when newer version found; wired in `App.xaml.cs` |
| NuGet — System.ServiceProcess | Added `System.ServiceProcess.ServiceController 10.0.0` to Desktop project for `ServiceController` |

**Phase 08 product hardening complete.** 816 .NET tests pass. All changes uncommitted — owner must review before commit and push.

## Milestone 2+3 — Device Pairing + Desktop App — 2026-12-29

| Check | Result |
|---|---|
| `dotnet build Lumos.slnx` | **0 errors, 11 CS doc warnings** (pre-existing) |
| `dotnet test` (809 tests) | **809 passed, 0 failed, 0 skipped** |
| `node --test Verify-MobileShell.mjs` (15 tests) | **15 passed, 0 failed** |
| `Lumos.Desktop` project | WPF+WinForms tray app — builds clean, added to Lumos.slnx |
| App.xaml.cs | Startup wires TrayManager, AgentProcess; shows EnrollmentWindow if not configured |
| EnrollmentWindow.xaml/.cs | Device pairing UI: server URL + pairing code + device name → calls POST /api/devices/pair → saves DPAPI-encrypted token |
| LumosSettings | Persistent settings in %LocalAppData%\LUMOS\Desktop; DPAPI-encrypted token file |
| AgentProcess | Lumos.Agent.exe background process manager with 5s auto-restart |
| TrayManager | NotifyIcon context menu (Open, Pair, Agent status, Exit); 10s status polling |
| RegisteredDevice entity | SHA-256 hashed token; unique indexes on DeviceId + TokenHash |
| DevicePairingCode entity | 8-char code, 15-min TTL, consumed on first use |
| POST /api/browser/pairing/create | BrowserOwner + antiforgery; returns 8-char code from safe alphabet |
| GET /api/browser/registered-devices | Lists DB-registered devices with online status |
| DELETE /api/browser/registered-devices/{id} | BrowserOwner + antiforgery; revokes device |
| POST /api/devices/pair | Unauthenticated; validates code, creates device + returns one-time token |
| LocalAuthentication | DB fallback: SHA-256 hash lookup in RegisteredDevice after env-var miss |
| LocalCredentials.Create | 0 env-var devices now valid (devices can come entirely from DB) |
| Devices.razor | Shows pairing code + DB-registered devices + legacy env-var devices |
| ScreenshotRequest.razor | 4-step inline approval flow (create approval → approve → submit capability → poll result) |
| BrowserPairingTests.cs | 10 new tests covering all pairing endpoint behaviors |
| ProjectStructureTests | Lumos.Desktop added as isolated island (zero project refs) |
| installer/lumos-setup.iss | Inno Setup 6 script: Desktop + Agent, desktop/startup icons, UAC optional |
| CI/CD | Lumos.Desktop publish (win-x64 self-contained), Inno Setup build, installer artifact, GitHub Release |

**Milestone 2 device pairing and Milestone 3 Desktop App are complete.**

## Task07.09 — Phase 07 Final Acceptance — 2026-12-29

| Check | Result |
|---|---|
| `dotnet restore` | Success — 0 vulnerability warnings |
| `dotnet build` | **0 errors, 1 CS1574 doc warning** (pre-existing) |
| `dotnet test` (760 tests) | **760 passed, 0 failed, 0 skipped** (48 s) |
| `node --test Verify-MobileShell.mjs` (15 tests) | **15 passed, 0 failed** |
| Forwarded-headers ordering fix | Physical loopback check added BEFORE UseForwardedHeaders in CloudApplication.cs |
| Permissions-Policy correction | Changed `microphone=()` → `microphone=(self)` to allow browser voice |
| Browser auth in production | `browserCredentials` now required when `productionConfig ≠ null` (Nginx-TLS path) |
| ScheduledTask.ClaimedAtUtc | Column + index + ClaimTaskAsync (atomic, 10-min timeout) added to prevent double-execution |
| ProductionConfiguration example | Removed `_comment`/`_note` fields that caused `JsonUnmappedMemberHandling.Disallow` to throw |
| cloud.env.example corrections | LUMOS_DEVICE_TOKENS as JSON object; LUMOS_DB_CONFIG as file path; added LUMOS_BROWSER_AUTH_CONFIG |
| persistence.example.json | New file — shows the JSON format for LUMOS_DB_CONFIG with Encrypt=true |
| verify-schema.sql corrections | Table name fixes (ConversationMessages, MemoryRecords); added MemoryEmbeddings, MemoryAuditLogs, ExecutionAuditLogs; Phase 06/07 column checks |
| vps-preflight.sh extended | Docker listing, SQL Server detection, port scan 5100-5200, sslip.io DNS test, LUMOS service checks |
| sslip.io IP-based HTTPS | 207-180-224-129.sslip.io:5150 — Let's Encrypt does not support bare IPs |
| bootstrap.sh | One-time VPS provisioning: service accounts, dirs, firewall, Nginx, systemd, deploy-helper, SSH deploy key, deploy-state.json guard |
| deploy-helper.sh | Recurring deployment: flock, checksum verify, extract, stop→symlink→start, health check, rollback, prune 5 releases |
| .github/workflows/lumos-release-deploy.yml | Version-tag CI/CD: stable semver only, main-branch validation, build/test/publish, SSH transfer, deploy-helper invocation, GitHub Release |
| Setup-BrowserAuth.sh | Linux browser auth setup script: PBKDF2-SHA256 via Python3, 0640 permissions |
| Nginx template | Updated with LUMOS_PUBLIC_PORT placeholder, CSP wss:// on custom port, Variant A/B docs |
| Phase07Tests.cs | 23 new tests covering all Phase 07 fixes |
| docs/ (11 files) | PHASE_07, VPS_PREFLIGHT_REPORT, PRODUCTION_READINESS, GITHUB_ACTIONS_DEPLOYMENT, RELEASE_VERSIONING, SSH_DEPLOYMENT_SECURITY, IP_HTTPS_CONFIGURATION, SQL_SERVER_DOCKER_INTEGRATION, DEPLOYMENT_SAFETY, OWNER_INSTALLATION_GUIDE, CODE_REFERENCE_TASK_07 |
| AGENTS.md, CLAUDE.md | Phase 07 completion recorded |

**Phase 07 is functionally complete.** No automatic commit or push. Owner must run bootstrap.sh on the VPS, configure /etc/lumos/cloud.env and /etc/lumos/production.json, run EF Core migrations, add GitHub Actions secrets (VPS_SSH_PRIVATE_KEY, VPS_SSH_KNOWN_HOSTS) and variables (VPS_HOST, VPS_SSH_PORT, VPS_DEPLOY_USER, LUMOS_PUBLIC_URL), then push a release tag to trigger the first deployment.

## Phase 07 task summary

| Task | Deliverables | Tests | Status |
|---|---|---|---|
| 07.01 Production blocker fixes | Forwarded-headers ordering; Permissions-Policy microphone=(self); browser auth production fix; ScheduledTask.ClaimedAtUtc; ProductionConfiguration example corrections; cloud.env.example corrections | Phase07Tests.cs | Complete |
| 07.02 Application integration verification | 760 .NET + 15 JS test pass confirmed | Phase07Tests.cs | Complete |
| 07.03 VPS discovery | vps-preflight.sh extended: Docker, SQL Server, port scan 5100-5200, sslip.io, LUMOS dirs/service | — (script) | Complete |
| 07.04 Port selection | Public 5150, internal 5140 — no port conflicts | — | Complete |
| 07.05 IP-based HTTPS | sslip.io approach: 207-180-224-129.sslip.io → Let's Encrypt cert; port 5150 | — | Complete |
| 07.06 SQL Server Docker | bootstrap.sh provisions DB; persistence.example.json with Encrypt=true; verify-schema.sql fixes | — | Complete |
| 07.07 Production deployment layout | /opt/lumos/releases/, /opt/lumos/current symlink, /etc/lumos/, /var/lib/lumos/ | — (bootstrap.sh) | Complete |
| 07.08 GitHub Actions CI/CD | lumos-release-deploy.yml: build→test→publish→deploy; version-tag trigger; protected environment | — (workflow) | Complete |
| 07.09 Final acceptance | 760 .NET + 15 JS pass; 11 new docs; phase docs updated | — | **Complete** — 760 .NET pass, 15 JS pass |

## Task06.09 — Phase 06 Final Acceptance — 2026-12-29

| Check | Result |
|---|---|
| `dotnet restore` | Success — 0 vulnerability warnings |
| `dotnet build` | **0 errors, 1 CS1574 doc warning** (pre-existing WorkflowExecutionEngine cref) |
| `dotnet test` (737 tests) | **737 passed, 0 failed, 0 skipped** (43 s) |
| `node --test Verify-MobileShell.mjs` (15 tests) | **15 passed, 0 failed** |
| Release publish (Blazor WASM) | Succeeded |
| DeploymentMode + ProductionConfiguration | Created — fail-closed production config loading |
| HealthEndpoints | Created — /health/live /health/ready /health/status /health/db |
| WorkflowExecutionEngine | Created — real workflow executor; blocks screen.* in automated workflows |
| AgentReconnectPolicy | Created — bounded backoff capped at 60s, never stops retrying |
| DesignTimeDbContextFactory | Created — EF migrations tooling support for SQL Server |
| ActionApproval session binding | Added RequesterSessionIdHash + RequestCorrelationId; cross-session theft prevention |
| AgentSettings HTTPS | Added IsRemoteHttps; allows https:// for remote VPS connectivity |
| UseForwardedHeaders | Added — trusts only 127.0.0.1 proxy; uses KnownIPNetworks |
| Security response headers | Added — X-Content-Type-Options, X-Frame-Options, Referrer-Policy, Permissions-Policy |
| deploy/ubuntu/ scripts | Created — vps-preflight, preflight, prepare-host, deploy, rollback, health-check, backup |
| Nginx template | Created — deploy/ubuntu/nginx/lumos.conf.template |
| Systemd template | Created — deploy/ubuntu/systemd/lumos-cloud.service.template |
| SQL scripts | Created — provision-database, create-login, runtime-permissions, verify-schema |
| Publish + Verify scripts | Created — scripts/Publish-Lumos.ps1, scripts/Verify-Deployment.ps1 |
| New test files | ProductionConfigurationTests.cs, SecurityHardeningTests.cs, HealthEndpointTests.cs, Phase06Tests.cs (57 new tests) |
| AGENTS.md, CLAUDE.md | Phase 06 completion recorded |

**Phase 06 is functionally complete.** No automatic commit or push. Owner must configure VPS, install Nginx and SQL Server 2025, copy deploy/ubuntu/ scripts, fill in /etc/lumos/cloud.env and /etc/lumos/production.json from examples, and perform live deployment.

## Phase 06 task summary

| Task | Deliverables | Tests | Status |
|---|---|---|---|
| 06.01 Security hardening | ActionApproval session binding (RequesterSessionIdHash), constant-time comparison, RequestCorrelationId | SecurityHardeningTests.cs | Complete |
| 06.02 Production configuration | DeploymentMode enum, ProductionConfiguration record, fail-closed loading, ValidateForProduction | ProductionConfigurationTests.cs | Complete |
| 06.03 SQL Server 2025 | DesignTimeDbContextFactory, SQL provisioning scripts (4 files), runtime-permissions (least privilege) | ProductionConfigurationTests.cs | Complete |
| 06.04 Secure remote Agent | AgentSettings.IsRemoteHttps (HTTPS allowed), no SSL bypass; AgentReconnectPolicy bounded at 60s | Phase06Tests.cs | Complete |
| 06.05 Nginx + HTTPS | lumos.conf.template (Variant A HTTPS, Variant B staging-only), security headers, WebSocket proxy | — (template) | Complete |
| 06.06 Ubuntu hosting | prepare-host.sh (lumos user + dirs), systemd service template with security hardening | — (scripts) | Complete |
| 06.07 Logging, monitoring, backups | HealthEndpoints (/health/live /health/ready /health/status /health/db), backup.sh | HealthEndpointTests.cs | Complete |
| 06.08 Deployment automation | deploy.sh, rollback.sh, health-check.sh, Publish-Lumos.ps1, Verify-Deployment.ps1; dry-run support | — (scripts) | Complete |
| 06.09 Final acceptance | 737 .NET tests + 15 JS tests + Release publish | — | **Complete** |

## Task05.09 — Phase 05 Final Acceptance — 2026-12-29

| Check | Result |
|---|---|
| `dotnet restore` | Success — 0 NU1903 vulnerability warnings (Task05.01 fix applied) |
| `dotnet build` | **0 errors, 55 warnings** (all pre-existing CA1416 platform + CS1591 doc warnings) |
| `dotnet test` (680 tests) | **680 passed, 0 failed, 0 skipped** (63 s) |
| `node --test Verify-MobileShell.mjs` (15 tests) | **15 passed, 0 failed** |
| Release publish (Blazor WASM) | Succeeded |
| Lumos.Windows project | Created — Windows capability engine; Agent→Windows dependency |
| ActionApproval, ScheduledTask, Reminder, Workflow, CapabilityExecution entities | Created in Lumos.Persistence |
| BrowserCapabilityEndpoints, BrowserApprovalEndpoints, BrowserWorkflowEndpoints, BrowserSchedulerEndpoints | Created in Lumos.Cloud |
| LumosBottomNavigation.razor | Updated — authenticated Phase 05 secondary nav |
| AGENTS.md, CLAUDE.md | Phase 05 completion recorded |
| 15 new doc files | PHASE_05, DEPENDENCY_SECURITY_REVIEW, WINDOWS_CAPABILITY_ENGINE, CAPABILITY_REGISTRY, APPLICATION_CONTROL, FILE_ASSISTANT, FILE_PATH_VALIDATION, SCREEN_AWARENESS, SCHEDULER_ENGINE, REMINDERS, AUTOMATION_ENGINE, ACTION_APPROVAL, ACTION_SECURITY, ACTION_API_CONTRACTS, CODE_REFERENCE_TASK_05 |

**Phase 05 is functionally complete.** No automatic commit or push. Owner must configure `config/applications.json` and `config/workspaces.json`, install and configure Agent with Windows capability support, and perform browser/live verification.

## Phase 05 task summary

| Task | Deliverables | Tests | Status |
|---|---|---|---|
| 05.01 NuGet security | `PackageReference Include` overrides in `Lumos.Persistence.csproj`; SQLitePCLRaw 2.1.14; Pkcs/Xml 10.0.16; `Directory.Build.props` Update entries as defense-in-depth | `Phase05PersistenceTests.cs` | Implemented — 0 vulnerability warnings after fix |
| 05.02 PC status | `system.info`, `system.battery`, `agent.health` capabilities (L1); `BrowserCapabilityEndpoints` listing + polling | `WindowsCapabilityTests.cs` | Implemented |
| 05.03 Application control | `apps.list/launch/close/status` capabilities (L2); `ApplicationRegistry`; `ApplicationDescriptor` | `WindowsCapabilityTests.cs` | Implemented |
| 05.04 File assistant | `files.workspaces/list/read/metadata/search` capabilities (L2); `WorkspaceRegistry`; `PathValidator` 8-step pipeline | `Phase05PersistenceTests.cs` + `WindowsCapabilityTests.cs` | Implemented |
| 05.05 Screen capture | `screen.capture` capability (L3); JPEG in-memory capture; secure-desktop guard; display enumeration | `WindowsCapabilityTests.cs` | Implemented — no-disk guarantee; secure desktop check |
| 05.06 Automation engine | `WorkflowDefinition` / `WorkflowExecution` / `WorkflowStepExecution` entities; `IWorkflowRepository`; `BrowserWorkflowEndpoints` | `Phase05PersistenceTests.cs` | Implemented |
| 05.07 Scheduler | `ScheduledTask` entity; `ISchedulerRepository`; `BrowserSchedulerEndpoints`; recurrence rules; missed-run policy | `Phase05PersistenceTests.cs` | Implemented |
| 05.08 Reminders | `Reminder` entity; `ISchedulerRepository` reminder CRUD; `BrowserSchedulerEndpoints` reminders | `Phase05PersistenceTests.cs` | Implemented |
| 05.09 Final acceptance | Full suite build + test + publish; 15 new docs; nav menu; security sign-off | — | **Complete** — 680 .NET pass, 15 JS pass, Release publish OK |

## Task04.09 — Phase 04 Final Acceptance — 2026-12-28

| Check | Result |
|---|---|
| `dotnet build` | 0 errors, 28 NuGet vulnerability advisory warnings (EF Core / SQLite transitive — non-blocking) |
| `dotnet test` (601 tests) | **601 passed, 0 failed, 0 skipped** (35 s) |
| `node --test Verify-MobileShell.mjs` (15 tests) | **15 passed, 0 failed** |
| Release publish (Blazor WASM) | Succeeded |
| Lumos.Persistence project | Created — EF Core 10, SQLite + SQL Server providers |
| AGENTS.md, CLAUDE.md | Phase 04 / Lumos.Persistence recorded |
| docs/PHASE_04.md | Created |
| docs/CODE_REFERENCE_TASK_04.md | Created |
| 11 other new doc files | Created (DATABASE_ARCHITECTURE, DATABASE_SCHEMA, MEMORY_ENGINE, EMBEDDING_PROVIDER, MEMORY_RETRIEVAL, PERSONALIZATION, MEMORY_SECURITY, MEMORY_API_CONTRACTS, DATA_RETENTION, BACKUP_RESTORE) |

**Phase 04 is functionally complete.** No automatic commit or push. Owner must configure LUMOS_DB_CONFIG, initialize DB, and perform browser/live verification.

## Phase 04 task summary

| Task | Deliverables | Tests | Status |
|---|---|---|---|
| 04.01 Persistence | Lumos.Persistence project; DbContext; 6 entities; 3 repos; migrations; PersistenceConfiguration | PersistenceTests.cs | Implemented; SQLite auto-init; SQL Server prod path ready |
| 04.02 Owner profile | OwnerProfile entity; IOwnerProfileRepository; GET/PUT /api/browser/profile | ProfileTests.cs | Implemented |
| 04.03 Conversation history | Conversation + ConversationMessage entities; IConversationRepository; /api/browser/history/* | PersistenceTests + BrowserMemoryEndpointsTests | Implemented; private sessions not persisted |
| 04.04 Memory engine | MemoryRecord + MemoryEmbedding + MemoryAuditLog entities; IMemoryRepository | MemoryTests.cs | Implemented; AI suggestions never auto-confirmed |
| 04.05 Embedding + search | IEmbeddingProvider; GeminiEmbeddingProvider (gated); SyntheticEmbeddingProvider (tests); MemorySearchService hybrid | EmbeddingProviderTests.cs | Implemented; Gemini opt-in only |
| 04.06 Memory-aware conversation | MemoryRetrievalService; BuildMemoryContextAsync; ExtractSuggestions; SanitizeContent | MemoryAwareConversationTests.cs | Implemented; injection resistance verified |
| 04.07 Memory UI | Memory.razor; ConversationHistory.razor; Settings.razor profile+privacy section; MemoryApiDtos.cs; BrowserApiClient additions | BrowserMemoryEndpointsTests.cs | Implemented; unverified pending browser/Cloud |
| 04.08 Privacy/security | Deletion transaction (record+embedding); MemoryAuditLog; export endpoint; antiforgery on all mutations; no memory in service worker | BrowserMemoryEndpointsTests.cs | Implemented |
| 04.09 Final testing | Full suite: 601 .NET + 15 JS; Release publish | — | Complete |

## Task03.09 — Phase 03 Final Acceptance — 2026-12-28

| Check | Result |
|---|---|
| `dotnet build` | 0 errors, 0 warnings |
| `dotnet test` (523 tests) | **523 passed, 0 failed, 0 skipped** (29 s) |
| `node --test Verify-MobileShell.mjs` (15 tests) | **15 passed, 0 failed** |
| Release publish (Blazor WASM) | Succeeded |
| AGENTS.md, CLAUDE.md | Autonomous Full-Phase policy recorded |
| CODE_REFERENCE_TASK_0303_TO_0308.md | Created |
| PHASE_03.md Task03.09 evidence | Added |

**Phase 03 is functionally complete.** No automatic commit or push. Owner acceptance and browser/live verification remain open.

## Tasks 03.04–03.08 implementation — 2026-12-28

| Task | Deliverables | Tests | Status |
|---|---|---|---|
| 03.04 complete | avatar-engine.js rewritten (lifecycle fix + lip sync + facial anim); Three.js placeholder/stub; AvatarRenderer.cs race fix; AvatarPortrait.razor model-change + CTS; importmap populated; .gitignore GLB; Install-ThreeJs.ps1 | 24 AvatarEngineTests pass | Implemented; WebGL unverified pending Three.js/GLB assets |
| 03.05 | voice-engine.js amplitude timeline; getAudioTime/getAmplitudeAt exported; viseme message protocol; VoiceVisemeFrame.cs; VoiceState.OnVoiceVisemes | 10 VoiceEngineJsTests pass | Implemented; viseme flow unverified (Gemini API not tested) |
| 03.06 | Blinking (2–7 s, 400 ms cycle), state morphs (browRaise/browFrown/smile), lerp transitions, reducedMotion support — all in avatar-engine.js render loop | Covered by AvatarEngineTests security invariants | Implemented; unverified pending Three.js/GLB assets |
| 03.07 | wake-detector.js (SpeechRecognition, opt-in, Chrome/Edge only); WakeDetectorState.cs scoped service; Settings.razor toggle + privacy notice; Home.razor wake status; script tag in index.html | 11 WakeDetectorTests pass | Implemented; SpeechRecognition unverified (browser only) |
| 03.08 | BrowserDeviceEndpoints.cs (GET /api/browser/devices + /api/browser/tasks); TaskCoordinator.RecentTasks(); BrowserApiClient ListDevicesAsync/ListTasksAsync; BrowserApiDtos.cs; Devices.razor real data; Tasks.razor real data | 11 BrowserDeviceTests (auth enforcement + empty-list responses) | Implemented; Cloud endpoints require running server |

**Build:** 0 errors, 0 warnings (1 pre-existing VoiceControlPanel XML doc warning). **Tests:** 523 pass, 0 fail (up from 491).

## Task03.04 — Realistic 3D Human Avatar Engine — 2026-12-28

| Deliverable | Status |
|---|---|
| `src/Lumos.Mobile/wwwroot/js/avatar-engine.js` | Implemented — MODEL_PATHS frozen whitelist; dynamic Three.js import; WebGL scene with render loop; viseme playback; context-loss fallback; no credentials/mic/storage |
| `src/Lumos.Mobile/Avatar/AvatarRenderer.cs` | Implemented — ReviewedAvatarModel/AvatarRenderMode/AvatarViseme; VoicePhase→state mapping; JS interop adapter; IAsyncDisposable |
| `src/Lumos.Mobile/Components/AvatarPortrait.razor` | Updated — WebGL host ref; dynamic data-renderer; Phase/ReducedMotion/Model parameters; OnAfterRenderAsync lifecycle; DisposeAsync; static PNG preserved as fallback |
| `src/Lumos.Mobile/_Imports.razor` | Updated — `@using Lumos.Mobile.Avatar` added |
| `src/Lumos.Mobile/wwwroot/models/avatars/.gitkeep` | Created — placeholder for future reviewed GLB assets |
| `tests/Lumos.Tests/AvatarEngineTests.cs` | 24 new tests: model ID mapping, phase mapping, JS security invariants, file/directory existence, AvatarPortrait razor assertions |
| `tests/Lumos.Tests/Lumos.Tests.csproj` | Updated — compile-links for `Voice/VoicePhase.cs` and `Avatar/*.cs` |

**Build result:** 0 errors, 1 pre-existing warning (VoiceControlPanel XML doc). All 24 new tests pass. All 44 prior MobileFoundationTests pass.

**Deferred (not yet available):**
- Three.js module file (`wwwroot/js/three.module.js`) — must be manually downloaded by owner
- GLTFLoader module (`wwwroot/js/three-gltf-loader.module.js`) — must be manually downloaded by owner
- Reviewed GLB assets (`wwwroot/models/avatars/*.glb`) — pending owner-authorized rigged model import
- Actual WebGL rendering — implemented but unverified (browser execution requires Three.js and assets)

**Security controls preserved:** MODEL_PATHS frozen whitelist; no model URLs from AI/HTTP/user messages; no credentials/tokens in JS module; getUserMedia absent; no audio storage; static PNG fallback; existing test suite passes unchanged.

## Phase-based policy — 2026-12-28

Owner authorized phase-based development. AGENTS.md and CLAUDE.md updated. Full .NET/JS test suite to run at Task03.09 (Phase 03 final). Deferred testing does not authorize unsafe production execution or deployment. All security controls and existing tests preserved.

Task03.03 voice corrections complete. Task03.04–09 continues without per-subtask acceptance halts.

## Task03.03 Final Voice Compatibility Corrections — 2026-12-28

Ten corrections applied to voice implementation after post-completion compatibility review. No new features; all corrections are fixes or hardening to the existing implementation.

| Correction | Action taken | Verified |
|---|---|---|
| 1. Gemini model `gemini-2.0-flash-live-001` is legacy | Updated `config/gemini-live.json` to `models/gemini-live-1` (current stable GA) | `CurrentProductionModelPassesValidation` test passes |
| 2. Voice library expanded to 30 voices | Added 25 Studio voices to `allowedVoices` in config; all 30 pass letters-only validator | `FullVoiceLibraryPassesValidation` test passes |
| 3. WebSocket Origin enforcement missing | WebSocket upgrades now require explicit Origin header matching the gateway host via `IsValidExplicitOrigin`; absent Origin → 403 | `VoiceWebSocketWithNoOriginReturns403`, `VoiceWebSocketWithWrongOriginReturns403` pass |
| 4. Voice session not terminated on logout/revocation | `WatchSessionAsync` polls `BrowserSessionStore.IsActive` at configurable interval; fires `sessionExpiryCts` on revocation | `VoiceSessionTerminatesOnBrowserSessionRevocation` passes |
| 5. Forced-cancellation cleanup was 5 s | `VoiceProxy.RunAsync.finally` now uses 500 ms WaitAsync for forced cancellation; `Abort()` unblocks pending receive | Test terminates within 2 s of revocation |
| 6. Test bug: URL-encoded cookie != session store key | `VoiceSessionTerminatesOnBrowserSessionRevocation` now uses `Uri.UnescapeDataString` before `sessionStore.Remove` | Test passes |
| 7–10. Session revocation, provider activation, avatar portraits, deferred items | No additional code changes required; recorded as deferred deferrals below | Evidence preserved |

**Deferred items (previously approved, do not bypass):**
- BUG-021 OPEN: trusted localhost certificate requires admin elevation; no bypass made
- BUG-003 OPEN: ASP.NET Core runtime patch maintenance; no SDK/runtime update performed
- Task03.02 owner visual acceptance remains pending
- No commit, push, or Task03.04 start performed

**Avatar portraits**: original approved PNGs unchanged (no avatar work in this correction pass).

| Acceptance criterion | Verified evidence/status |
|---|---|
| Existing baseline | Clean main 1a51e35; isolated restore/build; 406 prior tests pass |
| Gemini Live BFF architecture | Browser WS ↔ Cloud proxy ↔ Gemini Live WSS; API key server-only; never reaches WASM |
| LiveProviderConfiguration | models/gemini-* validation; MaxConcurrentSessions 1-10; MaxSessionDurationSeconds 60-900; AllowedVoices letters-only; JsonUnmappedMemberHandling.Disallow |
| GeminiLiveClient | IGeminiLiveClientFactory / IGeminiLiveSession; PCM base64 I/O; event parse (audio/interrupted/turnComplete); SecretValue.BuildWebSocketUri (key= query string) |
| VoiceSessionCoordinator | Bounded thread-safe registry; TryStart/Release; Dispose; concurrent stress test (50 workers, max=3) |
| BrowserVoiceEndpoints | /api/browser/voice/session; HTTPS/auth/WS/factory/capacity gates; RunVoiceProxyAsync; 15s start timeout; ended+close; Origin enforcement; session revocation watch |
| VoicePhase enum | Idle/Connecting/Ready/Listening/Thinking/Speaking/Error/Unavailable |
| VoiceState.cs | Scoped Blazor service; JSInvokable callbacks; DotNetObjectReference |
| pcm-capture-processor.js | AudioWorklet; chunkSize=4096; Float32 transferable |
| voice-engine.js | start/stop/mute/unmute frozen API; WS lifecycle; resampleToInt16; gapless 24kHz playback; no credentials/storage |
| config/gemini-live.json | model=models/gemini-live-1 (corrected from legacy gemini-2.0-flash-live-001); 30 voices; defaultVoice=Kore |
| LUMOS_LIVE_CONFIG env var | Cloud startup reads Live config from this path; missing = no voice (503) |
| WebSocket Origin enforcement | Absent or mismatched Origin on WS upgrade → 403; `IsValidExplicitOrigin` enforced |
| Session revocation termination | Active voice session terminated within 500 ms of browser session logout/expiry |
| .NET test suite | **467 passed, 0 failed** (406 prior + 34 LiveProtocol + 14 VoiceSession + 11 VoiceGateway + 2 new validation) |
| JavaScript test suite | **15 passed, 0 failed** (9 prior + 6 new voice-engine tests) |
| Verify-LiveVoice.ps1 | Non-billable: config parse, credential presence, .NET/JS tests, endpoint probe. -AllowApiCharges: live Cloud voice probe |
| Security gates | API key server-only; mic requires explicit user action; no audio persistence; HTTPS enforcement; session auth; Origin enforcement; session revocation; Task02.04 Codex gate remains OPEN |
| Dev cert blocker | BUG-021 OPEN: exit 6 = cert not trusted; fix requires admin `dotnet dev-certs https --trust`; not modified |
| Runtime servicing | BUG-003 OPEN: ASP.NET Core 10.0.15 patch maintenance deferred; no SDK/runtime change |
| Documentation | GEMINI_LIVE.md; VOICE_ENGINE.md; AUDIO_STREAMING.md; VOICE_SECURITY.md; VOICE_API_CONTRACTS.md created; RUNBOOK/PROGRESS/PHASE_03/ARCHITECTURE/DEV_LOG/BUG_TRACKER/SECURITY/MOBILE_SECURITY/CODE_REFERENCE updated |
| Still pending | Owner trusted-cert setup; actual Chrome voice session; Verify-LiveVoice.ps1 -AllowApiCharges owner execution; visual/device acceptance |
| Do not | Commit, push, start Task03.04 automatically |

467 .NET tests pass. 15 JS tests pass. Task02.04 Codex runtime isolation gate remains OPEN.

## Task03.03 — Gemini Live voice, 2026-12-28

| Acceptance criterion | Verified evidence/status |
|---|---|
| Existing baseline | Clean main 1a51e35; isolated restore/build; 406 prior tests pass |
| Gemini Live BFF architecture | Browser WS ↔ Cloud proxy ↔ Gemini Live WSS; API key server-only; never reaches WASM |
| LiveProviderConfiguration | models/gemini-* validation; MaxConcurrentSessions 1-10; MaxSessionDurationSeconds 60-900; AllowedVoices letters-only; JsonUnmappedMemberHandling.Disallow |
| GeminiLiveClient | IGeminiLiveClientFactory / IGeminiLiveSession; PCM base64 I/O; event parse (audio/interrupted/turnComplete); SecretValue.BuildWebSocketUri (key= query string) |
| VoiceSessionCoordinator | Bounded thread-safe registry; TryStart/Release; Dispose; concurrent stress test (50 workers, max=3) |
| BrowserVoiceEndpoints | /api/browser/voice/session; HTTPS/auth/WS/factory/capacity gates; RunVoiceProxyAsync; 15s start timeout; ended+close |
| VoicePhase enum | Idle/Connecting/Ready/Listening/Thinking/Speaking/Error/Unavailable |
| VoiceState.cs | Scoped Blazor service; JSInvokable callbacks; DotNetObjectReference |
| pcm-capture-processor.js | AudioWorklet; chunkSize=4096; Float32 transferable |
| voice-engine.js | start/stop/mute/unmute frozen API; WS lifecycle; resampleToInt16; gapless 24kHz playback; no credentials/storage |
| config/gemini-live.json | model=gemini-2.0-flash-live-001; credentialReference; 5 voices; defaultVoice=Kore |
| LUMOS_LIVE_CONFIG env var | Cloud startup reads Live config from this path; missing = no voice (503) |
| .NET test suite | **462 passed, 0 failed** (406 prior + 34 LiveProtocol + 14 VoiceSession + 8 VoiceGateway) |
| JavaScript test suite | **15 passed, 0 failed** (9 prior + 6 new voice-engine tests) |
| Verify-LiveVoice.ps1 | Non-billable: config parse, credential presence, .NET/JS tests, endpoint probe. -AllowApiCharges: live Cloud voice probe |
| Security gates | API key server-only; mic requires explicit user action; no audio persistence; HTTPS enforcement; session auth; Task02.04 Codex gate remains OPEN |
| Dev cert blocker | BUG-021 OPEN: exit 6 = cert not trusted; fix requires admin `dotnet dev-certs https --trust`; not modified |
| Documentation | GEMINI_LIVE.md; VOICE_ENGINE.md; AUDIO_STREAMING.md; VOICE_SECURITY.md; VOICE_API_CONTRACTS.md created; RUNBOOK/PROGRESS/PHASE_03/ARCHITECTURE/DEV_LOG/SECURITY/MOBILE_SECURITY/CODE_REFERENCE updated |
| Still pending | Owner trusted-cert setup; actual Chrome voice session; Verify-LiveVoice.ps1 -AllowApiCharges owner execution; visual/device acceptance |
| Do not | Commit, push, start Task03.04 automatically |

462 .NET tests pass. 15 JS tests pass. Task02.04 Codex runtime isolation gate remains OPEN.

### Actual Day09 verification

Final build:0 warnings/errors (17.23s). .NET:406 passed,0 failed/skipped (396 preserved +10 new rows;50s). JavaScript:9/9 pass. Actual Release WASM publish succeeded; real-TLS published index/hashed boot-file hosting and synthetic fake-Gemini API CRUD verified. Both PowerShell scripts parse;7 invalid-URL probes rejected. Portrait PNG diff empty and integrity regressions pass. See DEV_LOG for commands and unsuccessful intermediate runs.

Actual Chrome/WASM execution remains unverified: trusted localhost certificate absent. Owner positive verifier/live run, visual/device acceptance and runtime servicing remain open. Task03.02 is not closed and Task03.03 is not authorized to start.


## Day09 Task03.02 final acceptance corrections — 2026-12-28

This section supersedes older Task03.02 completion/security claims below. Task03.02 remains **owner acceptance pending**, and Task03.03 has not started. Start was clean `main` at `cf7f6c8`; no owner changes were present. No commit, push, deployment, runtime installation, production credential setup or real Gemini request was performed.

Browser auth/APIs/WASM are denied on HTTP even with HTTPS disabled. An enabled gateway requires its certificate and explicit server-only `LUMOS_BROWSER_AUTH_CONFIG` file at startup. Credential paths must be absolute, named browser-auth.json, bounded, outside the published public root, and free of reparse-point ancestors. Setup defaults outside the repository, restricts the directory before writing, and installs a fresh user-only file ACL. Password hashes remain credentials.

Login always requires a single-use pre-auth token; replacement login revokes the presented prior cookie. Mutation origins must match the request's allowlisted loopback host and HTTPS port; logout now checks origins too. Browser API no-store headers precede authorization, so 401/403 responses are covered. Session creation/read/revocation are synchronized, with exact 2-hour idle and 24-hour absolute boundaries. Browser tools are refused server-side and disabled in UI until an authoritative evidence display exists. Text, conversation list/open/delete and logout remain in scope; local history is cleared on failed session checks, and late results cannot restore state cleared on logout.

Verification distinguishes published asset hosting over real TLS and fake-Gemini API integration from actual Chrome interaction. The installed trust check (`dotnet dev-certs https --check --trust`) returned **No valid certificate found**. Actual integrated Chrome login/chat remains BLOCKED; no certificate-validation bypass or trust-store modification was made. Test TLS uses an isolated generated root with hostname and certificate-chain validation, not unconditional certificate acceptance. Real owner/live Gemini verification and physical-device/visual acceptance remain pending.

Current runtime review and exact owner commands are in [RUNBOOK](RUNBOOK.md). Test commands/results, including unsuccessful intermediate runs, are in [DEV_LOG](DEV_LOG.md). Task02.04 production execution remains unconditionally disabled; publication or phase closure is not implied.


## Task03.02 — security corrections, 2026-12-22

| Acceptance criterion | Verified evidence/status |
|---|---|
| Existing baseline | Build 0 warnings/errors; 386/386 passed after BFF implementation |
| HTTPS enforcement | `/api/browser/*` + WASM gated to HTTPS port when `browserPort > 0`; 6 BrowserHttpsEnforcementTests pass |
| Secure=true unconditional | Session and clear-cookie no longer conditional on `IsHttps` |
| Pre-auth antiforgery | `GET /api/browser/antiforgery`; single-use 10-min token; required on login when `browserPort > 0` |
| Logout antiforgery | `AuthenticateAsync + IsAntiforgeryValid` before session revocation; `LogoutWithoutAntiforgeryReturns403` test passes |
| Origin validation | `ConversationGroupFilter` validates `Origin` on POST/DELETE mutations when `browserPort > 0` |
| Cache-Control: no-store | Added to all auth and conversation responses; `AuthEndpointsHaveNoCacheControlHeader` test passes |
| Idle session timeout | 2h idle tracked in `BrowserSessionStore._lastAccess` |
| Dev cert private key | `FindDevCertificate` requires `HasPrivateKey` |
| ACL fail-closed | `Setup-BrowserAuth.ps1` deletes file + exits 1 on ACL failure |
| Conversation state on logout | `Login.razor` calls `Conversation.ClearLocalState()` before `AuthState.NotifyLogout()` |
| Pre-auth in `BrowserApiClient` | `LoginAsync` fetches pre-auth token; `LogoutAsync` sends antiforgery |
| Test results | **396 passed, 0 failed** (386 prior + 4 BrowserAuth security + 6 BrowserHttpsEnforcement) |
| BUG tracker | BUG-006 through BUG-013 documented and FIXED |
| Documentation | BROWSER_AUTH, CONVERSATION_INTEGRATION, MOBILE_SECURITY, PHASE_03, RUNBOOK, DECISIONS, CODE_REFERENCE updated |
| Security gates | Task02.04 Codex gate remains OPEN; production generation disabled |
| Still pending | Owner visual/exit review; Verify-MobileConversation.ps1 owner execution |

No completion percentage. Task02.04 Codex runtime isolation gate remains OPEN.

## Task03.02 — browser authentication and real text conversation, 2026-12-22

| Acceptance criterion | Verified evidence/status |
|---|---|
| Existing baseline | Clean main ca4af6c; restore; build 0 warnings/errors; 365/365 passed, 0 failed |
| Browser auth architecture | BFF in Lumos.Cloud; same-origin HTTPS; IPv4 loopback only; no bearer token or Gemini key in WASM |
| Single-owner login | PBKDF2-SHA256 (310k iterations); no hardcoded creds; Setup-BrowserAuth.ps1 required; rate limiting 5/15min; session fixation prevention |
| Session security | HttpOnly/Secure/SameSite=Strict cookie; antiforgery in response body; X-XSRF-Token on mutations; no localStorage/sessionStorage tokens |
| Backend BFF endpoints | /api/browser/login, /api/browser/logout, /api/browser/session, /api/browser/conversations/*, /api/browser/providers/health, /api/browser/tools |
| Blazor auth integration | BrowserApiClient, BrowserAuthenticationStateProvider, CascadingAuthenticationState, AddAuthorizationCore(); no AddAuthentication in WASM |
| Real conversation | ConversationState → BrowserApiClient → Cloud → IConversationService → BrainRuntime → Gemini; messages in-memory only |
| Avatar UI integration | Idle/Sending/Error phases only; static portraits; no fabricated states |
| Chat UI | AuthorizeView gated; message bubbles; typing indicator; Enter/Shift+Enter; tool opt-in checkbox |
| AI tools | enableTools per-message opt-in; BrowserOwner role passes to FunctionCallOrchestrator |
| PWA cache | Service worker unchanged; existing exclusion covers all /api/ paths |
| Local HTTPS | FindDevCertificate() reads CurrentUser cert store; LUMOS_BROWSER_PORT env var |
| Automated tests | 365 → 386 total; 10 BrowserAuthTests + 11 BrowserConversationTests; 0 failures |
| Owner scripts | Setup-BrowserAuth.ps1 (interactive PBKDF2 setup); Verify-MobileConversation.ps1 (loopback checks) |
| Documentation | BROWSER_AUTH.md; CONVERSATION_INTEGRATION.md; PHASE_03/PROGRESS/DECISIONS/RUNBOOK updated |
| Security gates | No bearer token in WASM; no Gemini key in browser; no wildcard CORS; IPv4 loopback only; Task02.04 Codex gate remains OPEN |
| Still pending | Owner visual/exit review; physical Android/iOS; Verify-MobileConversation.ps1 owner execution |
| Publication/next task | Do NOT commit, push or begin Task03.03 until owner visual sign-off |

No completion percentage. Task02.04 Codex runtime isolation gate remains OPEN.

## Task03.01 — current independent Mobile foundation,2026-12-21

| Acceptance criterion | Verified evidence/status |
|---|---|
| Owner architecture/avatars | Blazor WASM PWA and male/female human concepts explicitly approved; Phase03 independent of open Codex gate |
| Existing baseline | Clean main0e93fe2; restore; build0 warnings/errors28.65s;320/320 passed,22s,baseline.trx |
| Project/reference boundary | Seventh project Mobile net10/C#14, zero references; unchanged backend graph and regression cases |
| UI/design/screens | Nine screens/not-found, design tokens/approved logo, responsive portrait/landscape, actual headless screenshots |
| Appearance preferences | Male/Female and language/motion validated/persisted; corrupted/denied storage fallback, serialized updates/cancellation |
| PWA boundaries | Standalone manifest; publish-only hash-listed public shell, no API/auth/private/write/Authorization/query cache or replay |
| Regression/source checks | Asset follow-up:365 .NET cases pass,0 failed/skipped13s; build0 warnings/errors31.44s;9 JavaScript checks pass; exact commands/results in DEV_LOG |
| Browser verification | Real isolated Chrome DOM/routes/selection/reload/manifest/keyboard and published offline shell verified; console/network final result in DEV_LOG |
| Approved human images | Both exact PNGs verified2026-12-22: SHA256/1086x1448/PNG-signature confirmed by regression tests; both shown on Home/avatars/Settings; premium CSS vignette/glow added; 7 actual-portrait screenshots in docs/images/task0301; no3D/lip-sync claim |
| Security gates | No browser API/auth/secrets/media/execution; Cloud remains IPv4 loopback; Codex production gate unchanged/OPEN |
| Maintenance follow-up | Mobile vulnerable template package corrected to10.0.16; installed ASP.NET shared-runtime patch review remains OPEN |
| Still pending | Owner visual/exit review, physical Android/iOS/install/a11y/performance checks, separate03.02 auth/API authorization; approved static PNG import is complete |
| Publication/next task | Owner explicitly authorized GitHub publication after the implementation report;03.02 not started; verification/review gates unchanged |

No percentages or claim of whole Phase03/Phase02 security closure. Historical task tables/evidence below are preserved and superseded only where they state Mobile/Phase03 unstarted. PHASE_03 is the active roadmap.

## Task02.04 — verified infrastructure and open security acceptance

| Criterion | Actual evidence/status |
|---|---|
| Owner13:32 live AI tools | Exact output below;2/2, mean6312ms; final-round891/25/916 only |
| Baseline | Clean main da21365; isolated restore/build0 warnings/errors35.88s;245 pass9s |
| CLI discovery | Native0.179.0 version/help + fixed candidate --help parse; no generation/auth read |
| Modular runtime/workspaces | Agent-only queue/runner/strict synthetic allowlist, fixed native argv/stdin/env controls; no project/package changes |
| Owner approval | Exact immutable single-use device/workspace/kind/text/deadline; expiry/replay/foreign changes rejected |
| Typed SignalR | Fake Codex task 745e36dc-c4c1-4d43-a161-0f0df92029ff / approvalfe57fd72-5635-4e7a-891c-3d811adaad01; exit0/result/count/runs1 verified |
| Authorization/data | Eight Owner routes, Device forbidden; second Gemini opt-in, no model approval or source/output disclosure |
| Limits/lifecycle | Queue/concurrency/records/events/streams/deadlines/cancel/uncertainty quarantine; real reconnect no replay |
| Workspace negative tests | Real Windows junction/descendant and Git alternates/executable config rejected |
| Build/full tests |0 warnings/errors13.14s;320 passed,0 failed/skipped17s, codex-acceptance.trx |
| Preserved transport | Separate processes6c4271b3-5e2c-438f-918a-af1174a29734 matching pong; IPv4 loopback;19 saved401 checks |
| Docs/operator tooling | Required catalog/diagrams/runbook; script AST and no-usage guard pass; local lint19/0/0 |
| Effective isolation/auth/config/tree | OPEN; production generation unconditionally disabled; not certified by mocks |
| Live Codex | NOT RUN; explicit Owner execution and verified isolation required |
| Exit review | Owner pending; GitHub publication separately requested after implementation; no actual source review or Phase03 |

No completion percentage. Earlier pending-AI-tool/Task03 counts are historical, superseded by exact owner evidence; safety gates remain open.

## Owner live AI-tool verification — 2026-12-21, 13:32 local

Owner executed `./scripts/Verify-AITools.ps1 -AllowApiCharges -TargetDeviceId pc-one`. Exact sanitized owner-supplied evidence:

```text
AI TOOL: conversationId=556c5c42-cd50-4bfa-9131-767ff3fd67e0 tool=list_connected_devices invocationId=15c17437-47fb-4e18-aa38-45e7d36f7ddb taskId=none status=Completed code=DevicesListed elapsedMs=7160 finalRoundInputTokens=380 finalRoundOutputTokens=12 finalRoundTotalTokens=392
AI TOOL: conversationId=556c5c42-cd50-4bfa-9131-767ff3fd67e0 tool=system_ping invocationId=a009a567-b935-4793-a9d1-565bdb9359e2 taskId=a4119e50-e8c1-4f0a-a628-ec211c669e48 status=Completed code=PongVerified elapsedMs=5464 finalRoundInputTokens=511 finalRoundOutputTokens=13 finalRoundTotalTokens=524
AI TOOLS VERIFIED: conversationId=556c5c42-cd50-4bfa-9131-767ff3fd67e0 discovery=True correlatedPong=True
```

Successful tools2/2; mean observed operation duration6312 ms; final-round input891/output25/total916 tokens. These totals cover final rounds only, not complete provider consumption. Actual correlated SignalR ping verified by owner script. This is owner evidence, not agent live execution; it proves neither persistent memory nor Codex isolation. Historical pending-AI-tool checkpoints below are superseded by this run; live Codex verification remains pending.

## Task 02.03 — evidence-based acceptance, 2026-12-21

| Criterion | Verified evidence / status |
|---|---|
| Owner conversation verification | Exact approximately10:55 output below;2/2 turns,269 input/37 output/306 total, context/history correlated |
| BUG-002 | Resolved by owner local User-auth setup, no source fix; persistent vs ephemeral setup documented |
| Baseline | Restore successful;0 warnings/errors2.55s;184/184 tests11s |
| Structured function wire | Typed declarations/closed schema/calls/responses, opaque same-provider continuation, thought exclusion and injected/partial/parallel rejection tests |
| Registry and authorization | Exactly two reviewed Owner/ReadOnly registrations; safe schema/type/identity/expiry checks before dispatch; Device route403 |
| Real tool execution | Fake Gemini through real Kestrel/WebSockets/Agent: 972d85bc-9fd2-4d58-a8a5-378c4c7ac715 matches result, Succeeded/pong |
| Bounds/no replay | Duplicate semantic/ID handling, count/round limits, cancellation after dispatch, offline/unsupported identity, malformed output and failure-after-ping tests |
| Provider/conversation preservation | All184 original cases pass with61 additional cases; no actual credentials/network AI in tests |
| Complete build | Isolated artifacts build0 warnings/errors8.59s; ordinary Debug copy blocked by running owner Cloud (not stopped) |
| Full tests |245 passed,0 failed/skipped,7s; tools-reviewed.trx |
| Separate processes/listener |46e2759b-cc80-4cf1-95b2-f4ef600da3a5 matches result; Succeeded/pong; IPv4 loopback only |
| Saved HTTP contract |11 requests/assertions pass; lint11 scanned,0 errors/warnings |
| Documentation/security review | Required docs/catalogs/script/diagrams updated; final diff/secret/branding checks recorded in DEV_LOG |
| Live AI tools | PENDING explicit owner execution; no model availability/production-security claim |
| Task exit | Owner review and live AI-tool verification pending; owner separately requested GitHub publication after implementation; no Task02.04/deployment |

Prior pending-live-conversation entries are historical; owner verification below supersedes them. No estimated completion percentage is used.

## Owner live conversation verification — 2026-12-21, approximately10:55 local

Owner executed `./scripts/Verify-Conversation.ps1 -AllowApiCharges`. Exact sanitized evidence supplied by the owner:

```text
CONVERSATION: id=96736fcf-2f63-4f67-b44b-985d3728ccc0 turn=1 status=Succeeded elapsedMs=1152 inputTokens=113 outputTokens=26 totalTokens=139
CONVERSATION: id=96736fcf-2f63-4f67-b44b-985d3728ccc0 turn=2 status=Succeeded elapsedMs=818 inputTokens=156 outputTokens=11 totalTokens=167
MULTI-TURN VERIFIED: id=96736fcf-2f63-4f67-b44b-985d3728ccc0 turns=2 visibleMessages=4 codeWordCorrelated=True
```

Successful turns2/2; mean observed latency985 ms;269 input/37 output/306 total tokens. This verifies visible multi-turn context/history and code-word correlation for that run only. It does not establish persistent memory, long-term performance, tool execution or future availability. No live request was executed by the implementation agent. Earlier conversation-live-pending checkpoints below are superseded by this owner evidence; live AI-tool verification remains pending.


## Task02.02 — verified acceptance evidence (2026-12-21)

| Criterion | Evidence / status |
|---|---|
| Owner provider smoke recorded | All three09:50 successes and exact latencies/counts above; total18 input/5 output/23 total, zero thought/cache |
| BUG-001 | Owner credential incident resolved without source fix; seven typed-classification regression cases pass |
| Baseline | Restore succeeded; build0 warnings/errors4.74 s;121 tests pass11 s before implementation |
| Conversation model/context/personality | Typed UUID sessions/messages; user/model contents and separate configured instructions; immutable/multilingual/session-isolation fixtures pass |
| Resource/concurrency limits | History/context/capacity/TTL/queue limits, parallel turns, cancelled waiter cleanup, delete serialization and no late/partial commits tested |
| Owner Cloud API | Create/list/history/send/delete/health/usage; seven-route401/403 tests; malformed/forged fields and size/ID/capacity limits tested |
| Long-lived provider state | Actual HTTP second-conversation quota hold/circuit cooldown and cumulative usage without another provider attempt |
| Missing optional setup | Real Agent ping remains successful with missing/invalid Gemini config; safe conversation503 |
| Thought-text exclusion / no tools | Flagged thoughts/signatures absent from visible history, next context, HTTP responses and captured logs; no execution path |
| Final build/tests | Complete six-project build0 warnings/errors6.28 s;184 passed,0 failed/skipped,10 s; TRX artifacts/task0202/final.trx |
| Real process + saved API checks | a25ffd1f-054f-409f-b33d-40f8e819fac4 correlated Succeeded/pong; IPv4 loopback only;10 requests/assertions pass; lint0 issues |
| Documentation | Required docs, exact symbol/config/API catalog, diagrams, XML docs, BUG tracker/runbook/evidence updated |
| Live conversation | **Pending owner execution**; opt-in script parsed only, no live or chargeable request automatically executed |
| Owner review/publication | Owner explicitly authorized Task02.02 GitHub publication2026-12-21; live conversation verification/final review remain pending; no deployment or Task02.03 |

First181-case run had one existing reconnect replay503; targeted retry and later synchronized181/184-case runs passed. Cause of the original503 was not proven; safe-code diagnostics/new-server registry barrier added without weakening assertions. No remaining build/test blocker is observed. Known volatile-state/local-auth/HTTP/secret-store/cost/idempotency/untrusted-output limits remain in SECURITY/CONVERSATION_ENGINE. No estimated percentage or whole-Phase02 closure.


## Owner live provider verification — 2026-12-21, 09:50

Owner-reported actual execution: `./scripts/Verify-GeminiProviders.ps1 -AllowApiCharges`. This was executed by the owner, not the implementation agent.

| Provider | Status | Elapsed ms | Input tokens | Output tokens | Total tokens | Thought tokens | Cached tokens |
|---|---|---:|---:|---:|---:|---:|---:|
| gemini-primary | Succeeded | 1560 | 6 | 2 | 8 | 0 | 0 |
| gemini-secondary | Succeeded | 1173 | 6 | 1 | 7 | 0 | 0 |
| gemini-backup | Succeeded | 1109 | 6 | 2 | 8 | 0 | 0 |
| Total | Three successful independent probes | — | 18 | 5 | 23 | 0 | 0 |

This verifies the three providers at that time; it does not establish continuous availability, pricing, conversation behavior or production security. Historical pending-live statements below describe earlier checkpoints and are superseded for the provider smoke only. Live conversation verification remains pending owner execution. Real credential values were not supplied or inspected. See [BUG_TRACKER.md](BUG_TRACKER.md) for the resolved configuration incident.

Current evidence (2026-12-21): Phase01 closed by explicit owner approval; correlated pong/loopback evidence preserved. Owner live provider smoke passed09:50. Task02.02 conversation/Cloud implementation builds with0 warnings/errors and184 tests pass; live conversation verification/final owner review remain pending. Estimates below are historical planning ranges.

| Phase | Deliverable | Target effort (days) | Status | Evidence / actual |
|---|---|---:|---|---|
| 00 | Planning and starter documentation | — | Draft ready | This pack; owner review pending |
| 01 | Foundation and authenticated local API/agent; no VPS work | 1–2 | Closed — owner approved2026-12-20 | Earlier clean build/45 tests; owner task/result b9c5bdf2-0eb3-4da4-95d1-441ab6cd7845, Succeeded/pong, IPv4 loopback only; development limitations retained |
| 02 | Task02: text conversations and Cloud integration; tools/Codex deferred | 1–2 | Automated/local verification passed; live conversation/owner review pending |184 tests pass, build0 warnings/errors; real local HTTP/SignalR, fake Gemini; separate owner provider smoke passed |
| 03 | Mobile PWA and voice | 2–3 | Not started | — |
| 04 | Desktop/browser automation | 3–5 | Not started | — |
| 05 | Durable tasks, memory, reminders | 2–4 | Not started | — |
| 06 | UI/branding polish | 1–2 | Not started | — |
| 07 | Security, deployment, end-to-end tests | 2–3 | Not started | — |

Total estimated implementation effort: 12–21 development days; 21-day target is provisional. Early demo around day 5 is a stretch target for text, safe PC tools and basic voice/Codex integration; full voice reliability and automation may take longer.

## Daily metrics
Record planned hours, actual hours, completed acceptance criteria, test evidence, blockers and next action. Completion percentage = verified acceptance criteria / total defined criteria; do not use time elapsed as progress. Later phases need detailed acceptance criteria before reporting an overall percentage.

## Phase entry template
Phase / owner / start / target / actual finish / status / acceptance criteria / evidence / blockers / next step.

## Phase 01 — historical foundation evidence

Owner: repository owner; implementation: coding agent. Start and verification date: 2026-12-20. Actual hours and deadline were not measured; phase finish is not declared.

| Current task acceptance criterion | Result | Evidence |
|---|---|---|
| All four required projects | Verified | `dotnet sln Lumos.slnx list` lists Cloud, Agent, Contracts and Tests |
| Correct project references | Verified | Four cases in `ProjectStructureTests.ProjectReferencesRespectLayerBoundaries` pass |
| Successful solution build | Verified | `dotnet build Lumos.slnx --no-restore`: 0 warnings, 0 errors |
| All current tests pass | Verified | `dotnet test Lumos.slnx --no-build --no-restore --logger 'console;verbosity=normal'`: 4 passed, 0 failed, 0 skipped |
| Documentation updated | Implemented; owner review pending | README and specification, architecture, reference, concepts, decisions, runbook, journal, phase and tracker updated |
| Existing branding preserved | Verified | Logo SHA-256 unchanged; tracked asset absent from diff |

Five criteria have executable/file evidence; documentation has been updated and awaits owner review. No overall phase completion percentage is asserted. Authentication, ping, validation, offline/reconnect tests and owner phase exit approval are unverified. No blocking implementation issue was observed. Exact SDK pin needs 10.0.404 installed; the architecture tests require the source checkout. CLI version differed from the supplied environment (observed 0.179.0). Next: owner reviews foundation diff and the pending connectivity exit criteria; no next phase was started.

## Phase 01 / Task 02 evidence

| Acceptance criterion | Verified evidence |
|---|---|
| Baseline rechecked before changes | Build 0 warnings/errors and original four architecture cases pass |
| New source builds cleanly | Debug/net10.0 build 0 warnings/errors |
| Existing/new tests pass | 45 passed, 0 failed, 0 skipped; real socket tests included; TRX under ignored artifacts/task02 |
| Authenticated ping and correlation | Real AgentRuntime/WebSocket test and separate Cloud/Agent process verification return pong with matching IDs |
| Reject unauthorized/invalid work | HTTP/hub 401/403; malformed/unsupported 400; duplicate 409; expired 410; offline 503; assignment/state tests |
| Offline/reconnect/cancellation | Cloud socket restart/re-registration/new ping; prior execution count unchanged; connected and initial-retry cancellation |
| Documentation and source hygiene | Current reference catalog, local API, diagrams/runbook/security/decisions/evidence updated; no reusable secrets added; logo hash unchanged |
| Owner exit review | Pending; subsequent GitHub publication separately authorized; no Phase 02 or deployment |

No percentage or phase advancement is inferred from elapsed time. In-memory recovery, durable deduplication, full production identity/TLS and additional tools are not implemented. There is no known remaining build/test blocker. Next action is owner review of Task 02 and the Phase 01 exit gate.

## Owner-side verification — 2026-12-20

Historical evidence-recording checkpoint below initially kept closure pending; the subsequent implementation addendum explicitly approves Phase 01 closure. Its `ok wait` handoff is resolved. Evidence/security limitations remain unchanged; Phase 02 live verification is separate and still pending.

Source: owner-reported successful execution on the owner's Windows PC of `./scripts/Verify-LocalConnectivity.ps1`.

| Observed result | Actual owner-supplied evidence |
|---|---|
| Real process Cloud/Agent communication | `REAL PROCESS E2E` from the verification script |
| Task/result correlation | Both IDs are `b9c5bdf2-0eb3-4da4-95d1-441ab6cd7845` |
| Successful ping response | `status=Succeeded output=pong` |
| Local listener restriction | `Verified Cloud listener: IPv4 loopback only.` |
| Formal Phase 01 closure | Subsequently approved explicitly in the Phase02 addendum; original verification evidence preserved |

Full verbatim output is preserved in PHASE_01 and DEV_LOG. Earlier automated/implementation-agent evidence remains intact; no owner-side build/test-suite/Postman run is claimed. Known development-authentication, local HTTP and volatile-state limitations remain in force. The owner's instruction to proceed is acknowledged; hold Phase 02 implementation while awaiting the task brief, as requested. No implementation, commit or push has occurred during this evidence-recording update.

## Task 02.01 — verified criteria

| Criterion | Actual evidence/status |
|---|---|
| Phase01 closure authorized | Explicit owner addendum; original owner verification preserved |
| Referenced credential resolution | Synthetic Process/User precedence, mapping, missing/error/redaction tests pass; real values never inspected or changed |
| Configurable priority providers | Configured three owner mappings; strict collection/model/reference/bounds validation and priority tests pass |
| Authorized failover and no quota evasion | Both gates required; known quota/billing/policy manager hold and no fallback on auth/content/uncertain outcomes tested |
| Rate/backoff/circuit/deadlines | Local limits, Retry-After, deterministic jitter/cooldown/recovery and cancellation tests pass |
| Usage/cost accounting | Reported tokens/cached/thought totals, unknown usage/prices and configured decimal estimate tests pass |
| Automated build/tests | Six-project Debug build0 warnings/errors;121 tests passed,0 failed/skipped; TRX under ignored artifacts/phase02 |
| Existing local transport | Full prior coverage retained; fresh separate-process ID8afc2e91-fc2c-4fb9-99f3-54874806efe8 returns matching pong/IPv4 loopback after empty-bootstrap hardening |
| Owner-only smoke protection | Mocked acknowledgment/one-attempt checks pass; PowerShell parsed without running; no-opt-in CLI returns expected2 before secret lookup |
| Live Gemini verification | **Owner verified2026-12-21 at09:50** for all three providers;18 input/5 output/23 total tokens. Live conversation is a separate pending gate |
| Documentation/diff/owner review | Updated implementation catalog, diagrams/security/runbook/evidence; owner authorized GitHub publication2026-12-21; live verification and final task review remain pending |

No percentages or whole-Phase02 closure asserted. Conversation orchestration, AI tool execution, Codex runtime, mobile, desktop and deployment remain unstarted. Next action: owner reviews Task02.01 and elects whether to run the explicitly charge-acknowledged smoke test.
