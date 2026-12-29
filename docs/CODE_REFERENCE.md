# Code reference

Phase 06 (Tasks 06.01–06.09) full API catalog: **[CODE_REFERENCE_TASK_06.md](CODE_REFERENCE_TASK_06.md)**

Covers: DeploymentMode, ProductionConfiguration, HealthEndpoints, WorkflowStepDefinition, WorkflowExecutionEngine, AgentReconnectPolicy, DesignTimeDbContextFactory, ActionApproval session-binding fields, AgentSettings.IsRemoteHttps, BrowserGatewayOptions.FromProduction, ActionApprovalCoordinator.HashSessionId/HashArguments.

Phase 05 (Tasks 05.01–05.09) full API catalog: [CODE_REFERENCE_TASK_05.md](CODE_REFERENCE_TASK_05.md)

Phase 04 (Tasks 04.01–04.09) full API catalog: **[CODE_REFERENCE_TASK_04.md](CODE_REFERENCE_TASK_04.md)**

Covers: Lumos.Persistence (entities, DbContext, repositories, search), Lumos.Brain (IEmbeddingProvider, GeminiEmbeddingProvider, SyntheticEmbeddingProvider, MemoryRetrievalService), Lumos.Cloud (BrowserMemoryEndpoints, BrowserProfileEndpoints, BrowserPersistentConversationEndpoints), Lumos.Mobile (MemoryApiDtos, Memory.razor, ConversationHistory.razor, BrowserApiClient Phase 04 methods).

Tasks 03.03–03.08 API catalog: [CODE_REFERENCE_TASK_0303_TO_0308.md](CODE_REFERENCE_TASK_0303_TO_0308.md)

Current Task03.03 changes are listed below. Prior Day09 changes: [Task03.02 final API/config/tool catalog](CODE_REFERENCE_TASK_0302_FINAL.md).

## Task03.03 — Gemini Live voice (2026-12-28)

### New types — `src/Lumos.Brain/Live/`

| Type | Purpose |
|---|---|
| `LiveProviderConfiguration` | Nonsecret JSON config record; `Model`, `CredentialReference`, `MaxConcurrentSessions`, `MaxSessionDurationSeconds`, `AllowedVoices`, `DefaultVoice`, `SystemInstruction`; `Validate()` checks all constraints; `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]` |
| `LiveSessionOptions` | Per-session request: `Voice` (required), `LanguageCode` (required), `SystemInstruction` (optional) |
| `LiveSessionStatus` | `Connected`, `AuthenticationFailed`, `ProviderUnavailable`, `InvalidSetup` |
| `LiveServerEventType` | `Audio`, `TurnComplete`, `Interrupted` |
| `LiveServerEvent` | `Type`, `AudioData` (ReadOnlyMemory<byte>?) |
| `IGeminiLiveClientFactory` | `IsConfigured`, `MaxConcurrentSessions`, `CreateSessionAsync(LiveSessionOptions, CancellationToken)` → `(LiveSessionStatus, IGeminiLiveSession?)` |
| `IGeminiLiveSession` | `SendAudioAsync`, `SendEndOfTurnAsync`, `ReceiveAsync`, `CloseAsync`, `IAsyncDisposable` |
| `GeminiLiveClientFactory` | Real factory; connects to Gemini Live WSS via `SecretValue.BuildWebSocketUri`; sends setup JSON; receives base64 PCM |
| `GeminiLiveSession` | Channel-backed; `ParseAndEnqueueEvent` for audio/interrupted/turnComplete; `ReceiveAsync` returns null on close |

### New methods — `src/Lumos.Brain/Credentials.cs`

| Member | Signature |
|---|---|
| `SecretValue.BuildWebSocketUri` | `internal Uri BuildWebSocketUri(Uri baseUri)` — appends `?key={Uri.EscapeDataString(value)}`; throws `InvalidOperationException` after `Dispose()` |

### New types — `src/Lumos.Cloud/Voice/`

| Type | Purpose |
|---|---|
| `VoiceSessionCoordinator` | `internal sealed class`; `TryStart(out Guid sessionId)`, `Release(Guid)`, `ActiveCount`, `Dispose()`; thread-safe `HashSet<Guid>` + `lock` |
| `BrowserVoiceEndpoints` | `MapVoiceEndpoints(IEndpointRouteBuilder)` — maps `/api/browser/voice/session`; `RunVoiceProxyAsync`, `VoiceProxy`, `SafeSendTextAsync`, `SafeCloseAsync` |

New parameter on `CloudApplication.Build`:

| Parameter | Type | Purpose |
|---|---|---|
| `liveClient` | `IGeminiLiveClientFactory?` | Optional voice factory; when non-null, registers `VoiceSessionCoordinator` and voice endpoint |

### New types — `src/Lumos.Mobile/Voice/`

| Type | Purpose |
|---|---|
| `VoicePhase` | `enum` Idle / Connecting / Ready / Listening / Thinking / Speaking / Error / Unavailable |
| `VoiceState` | Scoped Blazor service; `StartAsync`, `StopAsync`, `Mute`, `Unmute`; `[JSInvokable]` callbacks: `OnVoiceConnecting`, `OnVoiceListening`, `OnVoiceSpeaking`, `OnVoiceSessionEnd` |

### New JS files — `src/Lumos.Mobile/wwwroot/js/`

| File | Purpose |
|---|---|
| `voice-engine.js` | `window.lumosVoice` frozen object: `start(wsUrl, voice, language, dotNetRef)`, `stop()`, `mute()`, `unmute()`; `resampleToInt16(floatSamples, fromRate)`; `schedulePcmPlayback(pcmBuffer)` |
| `pcm-capture-processor.js` | AudioWorklet processor `PcmCaptureProcessor`; `chunkSize=4096`; posts `Float32Array` transferable |

### New test types — `tests/Lumos.Tests/`

| Type | File | Tests |
|---|---|---|
| `SyntheticLiveClientFactory` | `LiveTestDoubles.cs` | `IsConfigured=true`; configurable `MaxConcurrentSessions`; `NextStatus` for failure simulation |
| `SyntheticLiveSession` | `LiveTestDoubles.cs` | Channel-backed; `AudioChunksSent`, `EndOfTurnCount`, `EnqueueEvent`, `CompleteSession` |
| `LiveProtocolTests` | `LiveProtocolTests.cs` | 34 tests: config validation, JSON, `SecretValue.BuildWebSocketUri`, synthetic factory/session |
| `VoiceSessionTests` | `VoiceSessionTests.cs` | 14 tests: capacity, concurrent stress (50 workers, max=3) |
| `VoiceGatewayTests` | `VoiceGatewayTests.cs` | 8 tests: HTTP→403, unauth→401, non-WS→400, no-factory→503, capacity→503, full WS start→ready→end→ended, audio forwarding, failed session→error |

### New config — `config/gemini-live.json`

```json
{
  "model": "models/gemini-2.0-flash-live-001",
  "credentialReference": "LUMOS_GEMINI_KEY_01",
  "maxConcurrentSessions": 2,
  "maxSessionDurationSeconds": 900,
  "allowedVoices": ["Puck", "Charon", "Kore", "Fenrir", "Aoede"],
  "defaultVoice": "Kore",
  "systemInstruction": null
}
```

### New scripts

| Script | Purpose |
|---|---|
| `scripts/Verify-LiveVoice.ps1` | Non-billable: config parse/validate, credential presence, .NET/JS tests, endpoint probe. `-AllowApiCharges`: live Cloud WS probe |

## Task03.02 security corrections — 2026-12-22

New types added to `Lumos.Cloud/Browser/`:

| Type | File | Purpose |
|---|---|---|
| `BrowserGatewayOptions` | `BrowserGatewayOptions.cs` | Holds `BrowserPort`; `HasBrowserPort`; `IsValidOrigin(HttpContext)` — validates `Origin` header against `https://localhost:{port}` and `https://127.0.0.1:{port}`; returns `true` when `!HasBrowserPort` |
| `BrowserPreAuthStore` | `BrowserPreAuthStore.cs` | Single-use 10-minute pre-login antiforgery tokens; `Generate()` → `string?` (null at capacity); `Consume(string?)` → `bool`; max 100 tokens; evicts expired on generate |

Modified types:

| Type | Change |
|---|---|
| `BrowserSessionStore` | Added `IdleTimeout = TimeSpan.FromHours(2)`; `_lastAccess` `ConcurrentDictionary`; `Create()` evicts idle; `Get()` checks/updates idle; `Remove()` clears `_lastAccess` |
| `BrowserEndpoints` | `AppendSessionCookie`/`ClearSessionCookie`: `Secure = true` unconditional; `LogoutAsync`: requires antiforgery; `NoCacheHeaders()` helper; `GET /api/browser/antiforgery` pre-auth endpoint |
| `BrowserConversationEndpoints` | `ConversationGroupFilter`: `Cache-Control: no-store` + origin validation on POST/DELETE; `NoCacheFilter` on health/usage/tools |
| `CloudApplication.Build` | Added `bool bindHttpsListener = true` parameter; HTTPS enforcement middleware; `BrowserGatewayOptions` registered always; `BrowserPreAuthStore` registered alongside browser services; `FindDevCertificate` requires `HasPrivateKey` |
| `LocalTestHost.StartAsync` | Always passes `bindHttpsListener: false`; added `int browserPort = 0` parameter |

New test classes:

| Class | File | Tests |
|---|---|---|
| `BrowserHttpsEnforcementTests` | `tests/Lumos.Tests/BrowserHttpsEnforcementTests.cs` | 6 — session/login/conversations/antiforgery blocked on HTTP when `browserPort=9999`; owner API unaffected; `browserPort=0` bypasses enforcement |

New tests in `BrowserAuthTests`:
- `LogoutWithoutAntiforgeryReturns403WhenAuthenticated`
- `SessionCookieHasSecureAttribute`
- `AuthEndpointsHaveNoCacheControlHeader`
- `PreAuthEndpointReturnsToken`

## Task03.01 final avatar integration — 2026-12-22

AvatarAssets.MaleImported/FemaleImported are true for the exact two1086x1448 PNGs; SHA256 and dimensions confirmed by regression tests. Shared AvatarPortrait shows real portraits with contain fitting and has distinct imported-but-failed versus unimported fallback text. Premium CSS added to app.css: `.assistant-panel` box-shadow ambient glow; `.avatar-portrait` richer letterbox background and `::after` vignette (z-index:1, pointer-events:none, transparent center → dark edge blend); `.asset-caption` and `.placeholder-caption` z-index:2 above vignette. No Razor/component/JS/worker/security changes. No new dependency, auth/API/voice/lip-sync or renderer capability. CODE_REFERENCE_TASK_0301 records component signatures; app.css documents the token/layout system.

## Current Task03.01 catalog

[CODE_REFERENCE_TASK_0301.md](CODE_REFERENCE_TASK_0301.md) is the exact component/class/method/parameter/route/configuration/dependency/JavaScript/test catalog for the browser-only foundation. It defines shared behavior profiles covering inputs, outputs, call flow, validation, effects, exceptions, cancellation, examples, security and test references, then lists every new signature/path. The original backend catalogs remain authoritative for unchanged backend code. No Cloud endpoint or task protocol was added by Mobile.

## Current Task02.04 catalog

[CODE_REFERENCE_TASK_0204.md](CODE_REFERENCE_TASK_0204.md) documents all new/changed classes/interfaces/functions/DTOs/enums/configuration/routes/scripts/tests with exact signatures/paths, inputs/outputs/effects/dependencies, errors/security/cancellation/examples/test references. Public APIs emit XML docs.

See CODEX_INTEGRATION/CODEX_RUNTIME/WORKSPACE_SECURITY/TASK_APPROVAL for runtime, approval/state/process diagrams and effective-isolation gates. No project edge or package added. Baseline245/final320 pass and clean isolated build verified; only fake Codex generation used. Live production remains blocked and owner verification pending. Historical catalogs below are preserved.

## Current Task02.03 catalog

[CODE_REFERENCE_TASK_0203.md](CODE_REFERENCE_TASK_0203.md) records all new/changed types, interfaces, enums, DTO fields, exact method signatures, paths, dependencies, validation/effects/errors/security/cancellation, examples, scripts and related tests. [AI_TOOL_REGISTRY](AI_TOOL_REGISTRY.md), [FUNCTION_CALLING](FUNCTION_CALLING.md) and [TOOL_SECURITY](TOOL_SECURITY.md) describe the implemented two-tool boundary and diagrams.

Brain now references Contracts; Cloud composes policy/registry/bridge with existing singleton provider state. No new project or NuGet dependency. Public production APIs have XML docs. Final build0 warnings/errors;245 tests pass. Owner live conversation is verified; live AI tools and Task02.03 owner review remain pending. Earlier catalogs below are historical where superseded.

## Current Task02.02 catalog

[CODE_REFERENCE_TASK_0202.md](CODE_REFERENCE_TASK_0202.md) documents all new/changed classes, interfaces, functions, DTO/config properties, endpoints, scripts and tests: exact signatures/paths, purposes, inputs/outputs, effects, validation, dependencies, errors, security, cancellation, examples and limitations. [CONVERSATION_ENGINE.md](CONVERSATION_ENGINE.md) supplies schemas/limits/diagrams; BUG_TRACKER records BUG-001. Public production APIs emit XML docs. Cloud now references Brain; older catalogs below remain historical where superseded.

Final Task02.02: build0 warnings/errors,184 tests passed. Owner's live provider smoke is separate evidence from fake-provider tests. Live conversation verification and final owner review remain pending. No automatic commit/push or Task02.03.


## Current Phase 02 / Task 01 catalog

See [CODE_REFERENCE_PHASE_02.md](CODE_REFERENCE_PHASE_02.md) for all new provider/credential/usage/smoke classes, interfaces, functions, DTOs, configuration properties, project references and test/tool signatures. [GEMINI_INTEGRATION.md](GEMINI_INTEGRATION.md), [API_KEY_MANAGEMENT.md](API_KEY_MANAGEMENT.md) and [API_USAGE_TRACKING.md](API_USAGE_TRACKING.md) supply the operational contracts/diagrams. Public APIs emit XML docs. No provider HTTP endpoint was added; existing local routes remain unchanged. Live Gemini verification is pending owner execution.

## Phase 01 / Task 02 catalog (preserved)

Authenticated local SignalR connectivity is implemented. See [CODE_REFERENCE_TASK_02.md](CODE_REFERENCE_TASK_02.md) for every current class/function, DTO field, configuration, dependency, endpoint, call flow, validation rule, exception/cancellation behavior and related test. [LOCAL_API.md](LOCAL_API.md) is the HTTP/wire contract. XML documentation accompanies public contract APIs and source summaries describe infrastructure/test members. Task 02 introduces no shell/model/desktop tools; only PingTool returns fixed pong.

## Historical foundation catalog — retained for documentation history

The following table and foundation implementation entries describe Task 01, before Task 02 authorization. TaskRequest, TaskResult, AgentHub and PingTool are now implemented as cataloged above; ITaskExecutor remains a proposed future abstraction, not a current API.

| Proposed item | Responsibility | Inputs | Output / effects |
|---|---|---|---|
| TaskRequest | Typed dispatch envelope | ID, tool, expiry, validated arguments | Serializable request |
| TaskResult | Correlated execution outcome | Task ID, status, safe result/error | Serializable result |
| AgentHub | Authenticated transport | Device identity, messages | Dispatch / acknowledgment / result |
| ITaskExecutor.ExecuteAsync | Run an allowlisted tool | TaskRequest, CancellationToken | TaskResult; bounded local effect |
| PingTool | Connectivity proof | Validated ping request | pong; no OS modification |

## Mandatory entry template (copy for every implemented public function)
- Symbol / exact signature / source file / module / phase
- Purpose and concept (why it exists)
- Parameters, validation and return value
- Dependencies and call flow
- Side effects, permissions and trust boundaries
- Exceptions, timeout, cancellation and retry semantics
- Example usage, test file/case, known limitations
- Last changed date / commit (when available)

Maintain XML documentation in code and this searchable catalog together. Never mark proposed functions as implemented until source and tests exist.

## Implemented project and dependency catalog — Phase 01

All entries below were introduced on 2026-12-20; no implementation commit has been created. Paths are repository-relative. Build verification uses Debug/net10.0. Source contains no hand-written public production classes, methods, endpoints, messages or tools yet. An empty Contracts library deliberately avoids inventing a protocol ahead of the deferred design.

| Project / SDK / output | Purpose and inputs | Outputs, dependencies and side effects | Errors, security and verification |
|---|---|---|---|
| `src/Lumos.Contracts/Lumos.Contracts.csproj`, `Microsoft.NET.Sdk`, Library (default) | Shared dependency boundary; C# source and SDK configuration | `Lumos.Contracts.dll` and `.xml`; implicit `Microsoft.NETCore.App` framework reference; no NuGet or project references | Build/SDK errors propagate; no runtime input or effects; dependency theory Contracts case |
| `src/Lumos.Cloud/Lumos.Cloud.csproj`, `Microsoft.NET.Sdk.Web`, executable (Web SDK default) | ASP.NET Core Web API host; framework host configuration and startup arguments | `Lumos.Cloud.dll`, apphost, `.deps.json`, `.runtimeconfig.json`, `.xml` and settings; references Contracts; implicit `Microsoft.NETCore.App` and `Microsoft.AspNetCore.App`; no direct NuGet packages | Startup/configuration/bind errors propagate; local listener, no application endpoints; dependency theory Cloud case; build verified, host startup not exercised |
| `src/Lumos.Agent/Lumos.Agent.csproj`, `Microsoft.NET.Sdk`, `OutputType=Exe` | User-session console foundation; no operational arguments accepted | `Lumos.Agent.dll`, apphost, runtime metadata and `.xml`; references Contracts and implicit `Microsoft.NETCore.App`; no direct NuGet packages | Standard console output only; build, run and Agent reference case verified |
| `tests/Lumos.Tests/Lumos.Tests.csproj`, `Microsoft.NET.Sdk`, Library | xUnit architecture checks against checkout metadata | References all three production projects plus test packages below; produces test assembly and runner output; no production dispatch | Reads local project XML; checkout required; all four cases pass |

### Exact project reference edges

| Declaring project | `ProjectReference Include` value | Purpose / output / limitation |
|---|---|---|
| Cloud | `..\Lumos.Contracts\Lumos.Contracts.csproj` | Future use of shared contracts; build dependency and assembly reference |
| Agent | `..\Lumos.Contracts\Lumos.Contracts.csproj` | Same shared boundary; no Cloud dependency |
| Tests | `..\..\src\Lumos.Cloud\Lumos.Cloud.csproj` | Builds and makes Cloud available to future tests |
| Tests | `..\..\src\Lumos.Agent\Lumos.Agent.csproj` | Builds and makes Agent available to future tests |
| Tests | `..\..\src\Lumos.Contracts\Lumos.Contracts.csproj` | Builds and makes Contracts available to future tests |

Contracts has zero reference edges. References do not launch an executable or establish network communication. `ProjectStructureTests` verifies the exact declared edges; it does not evaluate conditional/imported references or runtime assembly behavior. SDK errors include missing referenced files and cyclic graphs.

### NuGet dependencies (resolved inventory)

Only Tests has explicit packages. Versions below were observed with `dotnet list Lumos.slnx package --include-transitive`; all production projects reported no packages. The SDK's framework references are separate from these packages. Installation/restore reads configured NuGet feeds and writes local caches plus ignored `obj/`; no credentials were added. Restore may fail on unavailable feeds, TLS, package resolution or cache permissions. Test dependencies are not runtime dependencies of Cloud or Agent.

| Dependency | Version | Scope / purpose |
|---|---|---|
| Microsoft.NET.Test.Sdk | 17.14.1 | Direct; integrates VSTest discovery/execution into `dotnet test` |
| xunit | 2.9.3 | Direct; framework, attributes and assertions |
| xunit.runner.visualstudio | 3.1.4 | Direct; VSTest adapter; `PrivateAssets=all` prevents propagation to consumers |
| Microsoft.CodeCoverage | 17.14.1 | Transitive test SDK instrumentation support; coverage collection not run |
| Microsoft.TestPlatform.ObjectModel | 17.14.1 | Transitive runner/test discovery types |
| Microsoft.TestPlatform.TestHost | 17.14.1 | Transitive test process host |
| Newtonsoft.Json | 13.0.3 | Transitive test-platform serialization; no production JSON dependency |
| xunit.abstractions | 2.0.3 | Transitive runner/framework interfaces |
| xunit.analyzers | 1.18.0 | Transitive compile-time xUnit checks |
| xunit.assert | 2.9.3 | Transitive assertion implementation |
| xunit.core | 2.9.3 | Transitive xUnit core package |
| xunit.extensibility.core | 2.9.3 | Transitive core attributes and extensibility types |
| xunit.extensibility.execution | 2.9.3 | Transitive theory discovery and execution |

The unused template coverage collector was removed. No OpenAPI package, SignalR client, Gemini SDK or desktop automation package was added. Versions are direct PackageReference pins with restored transitive versions above; no package lock file or vulnerability audit was introduced, and no vulnerability-free claim is made.

## Implemented startup blocks and methods

### Cloud top-level entry block — `src/Lumos.Cloud/Program.cs`

- **Signature/module:** compiler-generated `Program` entry point from top-level statements; no hand-written public API. Phase 01.
- **Purpose/call flow:** `WebApplication.CreateBuilder(args)` loads framework defaults, configuration and services; `builder.Build()` constructs the host; `app.Run()` starts the listener and blocks until framework-managed shutdown. No application routes, authentication or custom middleware are registered.
- **Inputs/validation:** `string[] args` from the process; standard ASP.NET Core configuration (JSON, environment and command-line providers). The framework parses configuration; this scaffold accepts no task messages or user API input. Configuration overrides are trusted local developer input.
- **Outputs/effects:** long-running web host, console lifecycle logs and default HTTP loopback binding. No task storage or execution. Default requests have no application endpoint (runtime HTTP responses were not tested).
- **Dependencies:** Web SDK shared frameworks, settings, launch profile when used; Contracts is a declared future shared dependency but no types are consumed yet.
- **Errors/cancellation/retry:** framework configuration, service construction, I/O and address-in-use errors propagate; no application retry or timeout. `Run()` uses framework lifetime shutdown (Ctrl+C); there is no custom asynchronous I/O requiring an application cancellation token.
- **Security/permissions:** standard-user local listener; HTTP is for local development only. URLs and host filtering are defaults that local overrides can change; they are not authentication. No secrets are logged by application code. Hosting is not production-ready.
- **Example/test:** `dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj --no-build --no-restore`; build and reference theory verified, actual host startup/HTTP behavior untested.

### Agent top-level entry block — `src/Lumos.Agent/Program.cs`

- **Signature/module:** compiler-generated entry point from top-level statements; no hand-written public API. Phase 01.
- **Purpose:** `Console.WriteLine(string? value)` displays `LUMOS Agent foundation ready. Task execution is not configured.` and lets the process exit normally.
- **Inputs/outputs:** fixed literal only; command-line arguments are unused; one line on stdout, normal process exit code 0. No task acceptance or return DTO.
- **Dependencies/effects:** .NET console facilities and inherited stdout handle; declared Contracts reference remains unused. Synchronous output only, no network/process launch/background loop.
- **Errors/cancellation/retry:** output I/O failures propagate; no retry, timeout or async cancellation. Normal startup was actually run and exited 0.
- **Security/example/test:** no external data or secrets in output, no elevation required. Run with `dotnet run --project src/Lumos.Agent/Lumos.Agent.csproj --no-build --no-restore`; reference theory Agent case and manual stdout check.

### `public sealed class Lumos.Tests.ProjectStructureTests`

- **Path/module:** `tests/Lumos.Tests/ProjectStructureTests.cs`, Tests, Phase 01.
- **Purpose:** xUnit fixture guarding declared project layering. Implicit public parameterless constructor `ProjectStructureTests()` has no inputs, custom dependencies, effects or application exception behavior; xUnit creates the instance. XML summary documents the class.
- **Security:** fixed checkout paths, no shell or network operations. It does not verify runtime authorization.

### `public void ProjectReferencesRespectLayerBoundaries(string projectPath, string[] expectedReferences)`

- **Path:** `tests/Lumos.Tests/ProjectStructureTests.cs`; XML summary, parameters and remarks in source.
- **Purpose/concept:** one theory with four inline cases prevents infrastructure dependencies entering Contracts, Cloud/Agent referencing each other, or the expected test references disappearing.
- **Inputs/validation:** fixed repository-relative project path plus array of allowed repository-relative references. The cases are Cloud→Contracts, Agent→Contracts, Contracts→empty, Tests→all production projects. An absent/blank `Include` fails an assertion. These parameters are test fixtures, not an external API.
- **Output/call flow:** returns `void` on success; resolves root via `FindRepositoryRoot`, loads `.csproj` with `XDocument.Load`, reads `ProjectReference` entries, resolves Include paths relative to each project, sorts both sets using `StringComparer.OrdinalIgnoreCase`, then calls `Assert.Equal`. Ignores source ordering; compares exact edge sets, including unexpected/duplicate references. Does not mutate XML or launch referenced applications.
- **Dependencies:** `System.Xml.Linq`, `System.IO`, LINQ and xUnit; .NET SDK implicitly supplies framework assemblies and the test project adds a global `Xunit` using.
- **Effects/errors:** bounded ancestor reads plus project-file reads; missing checkout/files, access failures, malformed XML and invalid paths propagate as test failures; xUnit throws assertion failures on mismatches. No retries, network calls, asynchronous I/O or cancellation parameters.
- **Security/example/verification:** source checkout is trusted test input; run through `dotnet test Lumos.slnx --no-build --no-restore`. Four cases passed (0 failed/0 skipped) on 2026-12-20. Does not inspect evaluated MSBuild imports/conditions, source behavior, authentication or connectivity.

### `private static string FindRepositoryRoot()`

- **Path:** `tests/Lumos.Tests/ProjectStructureTests.cs`; non-obvious root selection is explained in a source comment.
- **Purpose/inputs:** locate the checkout without depending on shell working directory; no parameters, starts from `AppContext.BaseDirectory` (test output directory).
- **Output/dependencies:** absolute path of the first ancestor containing `Lumos.slnx`; uses `DirectoryInfo.Parent`, `File.Exists` and `Path.Combine`. Walk terminates at the filesystem root.
- **Effects/errors:** reads directory/file metadata only; throws `DirectoryNotFoundException` if the marker is absent; invalid or inaccessible filesystem state can fail discovery. No retry, timeout or cancellation; synchronous bounded metadata checks only.
- **Security/test/limitations:** never executes file contents or searches unrelated repository trees; expects the test assembly to remain beneath this checkout. Exercised by all four theory cases; not tested as a standalone private function or from a detached test artifact.

## Configuration catalog

Every entry is local development configuration introduced in Phase 01. No secret values, user/device credentials or API keys exist in these files.

| Path / setting | Input / value and purpose | Output, side effects, errors / security / verification |
|---|---|---|
| `Lumos.slnx` / Solution, Folder, Project Path | Four relative `.csproj` paths grouped under `/src/` and `/tests/` | SDK solution traversal/build graph; no execution on read; malformed/missing files fail SDK operations; list/build verified |
| `global.json` / `sdk.version` | `10.0.404` | Selects verified SDK; installation required; `dotnet --info` observed same version |
| `global.json` / `sdk.rollForward`, `sdk.allowPrerelease` | `disable`, `false` | Exact stable SDK selection; fails when unavailable rather than silently choosing another version; no auto-install |
| All four `.csproj` / `TargetFramework`, `LangVersion` | `net10.0`, `14.0` | .NET 10 API/runtime target and C# 14 compiler mode; unsupported SDK fails compilation; build verified |
| All four `.csproj` / `Nullable`, `ImplicitUsings` | `enable`, `enable` | Compile-time null analysis and generated common imports; warnings are not globally treated as errors; no runtime validation implied; build has no warnings |
| Three production `.csproj` / `GenerateDocumentationFile` | `true` | Emits `bin/<configuration>/net10.0/<assembly>.xml`; compiler warns for undocumented public members; output verified; build output ignored |
| Agent `.csproj` / `OutputType` | `Exe` | Console process entry point/apphost; run verified |
| Tests `.csproj` / `IsPackable`, `IsTestProject` | `false`, `true` | Avoid packing test artifacts, enable test tooling; test runner verified |
| Tests `.csproj` / `Using Include` | `Xunit` | Global xUnit namespace import, build-time only; test source compiles |
| Tests `.csproj` / PackageReference Version and PrivateAssets | Exact versions above; adapter `PrivateAssets=all` | NuGet test dependencies; adapter assets remain private to Tests; restore/list/build/test verified |
| Cloud `appsettings.json` / `Logging:LogLevel:Default`, `Microsoft.AspNetCore` | `Information`, `Warning` | Framework console log filtering; no application secret logging; other framework configuration can override; startup not exercised |
| Cloud `appsettings.json` / `Urls` | `http://localhost:5140` | Loopback HTTP default even without launch profile; port conflicts fail startup; local trusted environment/CLI overrides allowed; no remote transport security implied |
| Cloud `appsettings.json` / `AllowedHosts` | `localhost;127.0.0.1;[::1]` | Host-header allowlist; distinct from network binding and authentication; no authorization mechanism; untested runtime filtering |
| Cloud `Properties/launchSettings.json` / `$schema` | JSON Schema Store launch settings URI | Editor validation hint; app does not fetch schema at runtime |
| Same / `profiles:http:commandName` | `Project` | `dotnet run`/IDE launch profile uses this project, not a shell command |
| Same / `dotnetRunMessages`, `launchBrowser` | `true`, `false` | CLI launch messages enabled; automatic browser opening disabled |
| Same / `applicationUrl` | `http://localhost:5140` | Development launcher supplies local URL; matches appsettings; startup not run |
| Same / `environmentVariables:ASPNETCORE_ENVIRONMENT` | `Development` | Enables framework development environment only when profile used; not an authentication setting; do not expose remotely |
| `.gitignore` | Build/test/package output, IDE state, local logs, `.env*`, `secrets.json`, `appsettings.Local.json`, private certificate/key extensions | Git omits matching untracked files; does not untrack existing files or prevent every secret; `git check-ignore` verified representative paths; review diff manually. `appsettings.Local.json` is only an ignore convention and is not automatically loaded |

`appsettings.Development.json` was removed because it duplicated the base logging settings. Default framework environment/command-line providers remain available; do not place credentials on command lines. No custom configuration loader, CLI tool or application command was introduced. Commands and error results are cataloged in DEV_LOG; reusable recipes are in RUNBOOK.
