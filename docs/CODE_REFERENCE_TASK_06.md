# Code reference — Task 06

New and modified public/internal members introduced in Phase 06.

## Lumos.Cloud.Configuration

| Type | Member | Description |
|---|---|---|
| `DeploymentMode` | enum | `LocalDevelopment` (default) or `Production`. Read from `LUMOS_DEPLOY_MODE` env var in `Program.cs`. |
| `ProductionConfiguration` | record | Strongly-typed, fail-closed production config. Loaded from `LUMOS_PRODUCTION_CONFIG` path. |
| `ProductionConfiguration` | `PublicOrigin` | Required absolute HTTPS URI of the public-facing origin (e.g. `https://lumos.example.com`). |
| `ProductionConfiguration` | `TrustedProxies` | Comma-separated IP list of trusted reverse proxies. Default: `"127.0.0.1"`. |
| `ProductionConfiguration` | `InternalPort` | Kestrel internal listener port. Default: `5140`. |
| `ProductionConfiguration` | `BrowserPort` | Optional direct TLS listener port (0 = use Nginx TLS termination). |
| `ProductionConfiguration` | `RequireHttps` | Require HTTPS for browser surface. Default: `true`. |
| `ProductionConfiguration` | `SessionIdleTimeoutMinutes` | Session idle timeout in minutes (5–1440). Default: `120`. |
| `ProductionConfiguration` | `SessionAbsoluteLifetimeHours` | Absolute session lifetime in hours (1–168). Default: `24`. |
| `ProductionConfiguration` | `ApiRateLimitPerMinute` | Max API requests per minute per IP. Default: `300`. |
| `ProductionConfiguration` | `MaxRequestBodyBytes` | Max request body size in bytes. Default: `65536`. |
| `ProductionConfiguration` | `LogLevel` | Minimum log level string. Default: `"Information"`. |
| `ProductionConfiguration` | `DeploymentVersion` | Version label surfaced in `/health/status`. |
| `ProductionConfiguration` | `HealthDetailPublic` | Whether health endpoints expose detailed component status to anonymous callers. Default: `false`. |
| `ProductionConfiguration` | `SchedulerEnabled` | Whether `SchedulerService` is started. Default: `true`. |
| `ProductionConfiguration` | `ValidateForProduction()` | Validates all required fields. Throws `InvalidOperationException` on any failure. |
| `ProductionConfiguration` | `GetTrustedProxyAddresses()` | Parses `TrustedProxies` into `IReadOnlyList<IPAddress>`. Throws on invalid entries. |
| `ProductionConfiguration` | `LoadAsync(path, ct)` | Loads from file path. Throws if file not found or JSON invalid. `JsonUnmappedMemberHandling.Disallow` — unknown properties fail closed. |

## Lumos.Cloud.Health

| Type | Member | Description |
|---|---|---|
| `HealthEndpoints` | `Map(app, productionConfig?)` | Registers `/health/live`, `/health/ready`, `/health/status`, `/health/db` routes. Live and ready are anonymous; status and db require `Owner` authorization. |

## Lumos.Cloud.Workflow

| Type | Member | Description |
|---|---|---|
| `WorkflowStepDefinition` | record | One step in a workflow definition. Serialized inside `WorkflowDefinition.StepsJson`. |
| `WorkflowStepDefinition` | `StepIndex` | Zero-based position (0–99). |
| `WorkflowStepDefinition` | `CapabilityId` | Capability ID to execute. 1–128 chars. |
| `WorkflowStepDefinition` | `TargetDeviceId` | Optional device override; max 64 chars. `null` falls back to `WorkflowDefinition.DefaultTargetDeviceId`. |
| `WorkflowStepDefinition` | `Arguments` | Fixed argument dictionary. Max 32 entries; key ≤128, value ≤1024 chars. |
| `WorkflowStepDefinition` | `TimeoutSeconds` | Per-step timeout (1–300). Default: `30`. |
| `WorkflowStepDefinition` | `ContinueOnFailure` | When `true`, step failure does not abort the workflow even if `StopOnFailure` is set. |
| `WorkflowStepDefinition` | `Label` | Human-readable label shown in execution report. |
| `WorkflowStepDefinition` | `Validate()` | Validates all constraints. Throws `InvalidOperationException` on failure. |
| `WorkflowExecutionEngine` | `StartAsync(definition, initiatorType, ct)` | Creates a `WorkflowExecution` record and starts `RunAsync` as a background `Task`. Returns the execution ID. |
| `WorkflowExecutionEngine` | `CancelAsync(executionId, reason, ct)` | Marks an execution as `Failed` with the supplied reason. |
| `WorkflowExecutionEngine` | `RunAsync()` | (private) Executes steps sequentially via `CapabilityCoordinator.SubmitAsync`. Persists per-step results. |
| `WorkflowExecutionEngine` | `ParseAndValidateSteps(definition)` | Deserializes `StepsJson`, validates all steps, enforces 20-step limit, and blocks `screen.*` capability prefix. |
| `WorkflowExecutionEngine.WaitResult` | record | `Succeeded`, `Payload`, `ErrorCode` — result of polling one capability request to completion. |

## Lumos.Agent

| Type | Member | Description |
|---|---|---|
| `AgentReconnectPolicy` | `IRetryPolicy` implementation | Bounded, non-escalating reconnect backoff. |
| `AgentReconnectPolicy` | `NextRetryDelay(retryContext)` | Returns delays `[0s, 2s, 5s, 10s, 30s, 60s]`; caps at 60s beyond the table. Never returns `null` (always retries). |
| `AgentSettings` | `IsRemoteHttps` | `true` when `CloudAddress.Scheme == "https"`. HTTP is only allowed on loopback. |

## Lumos.Persistence

| Type | Member | Description |
|---|---|---|
| `DesignTimeDbContextFactory` | `CreateDbContext(args)` | `IDesignTimeDbContextFactory<LumosDbContext>` for `dotnet ef` tooling. `LUMOS_EF_PROVIDER=sqlserver` → SQL Server with placeholder connection string; default → SQLite in-memory. |
| `ActionApproval` | `RequesterSessionIdHash` | SHA-256 hex of the browser session ID that requested the approval. `null` for legacy/non-browser requests. Max 128 chars. |
| `ActionApproval` | `RequestCorrelationId` | Optional correlation ID supplied by the caller. Max 128 chars. |

## Lumos.Cloud (modified members)

| Type | Member | Description |
|---|---|---|
| `ActionApprovalCoordinator` | `HashSessionId(sessionId)` | `internal static`; SHA-256 hex of session ID, null-safe. Used in `BrowserApprovalEndpoints` and `BrowserCapabilityEndpoints`. |
| `ActionApprovalCoordinator` | `HashArguments(arguments)` | `internal static`; deterministic SHA-256 hex of sorted argument key=value pairs. |
| `BrowserGatewayOptions` | `FromProduction(config)` | Factory method; creates options from `ProductionConfiguration`, wiring `PublicOrigin` for reverse-proxy-compatible origin validation. |
