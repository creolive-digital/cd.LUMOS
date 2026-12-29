# Automation engine

The automation engine provides owner-defined multi-step workflows. A `WorkflowDefinition` is an ordered sequence of capability steps; a `WorkflowExecution` tracks one run of that definition. All persistence types are in `src/Lumos.Persistence/`; the runtime execution engine is in `src/Lumos.Cloud/Workflow/WorkflowExecutionEngine.cs`.

## WorkflowDefinition entity

| Field | Type | Description |
|---|---|---|
| `Id` | Guid | Primary key. |
| `Name` | string | Display name shown to the owner. |
| `Description` | string? | Optional description. |
| `DefaultTargetDeviceId` | string | Target device for all steps unless overridden per step. |
| `StepsJson` | string | JSON array of `WorkflowStepDefinition` objects. Validated before storage. |
| `MaxDurationSeconds` | int | Total execution budget in seconds. Range: 60–3600. Default: 300. |
| `StopOnFailure` | bool | Whether to abort remaining steps when one step fails. Default `true`. |
| `IsActive` | bool | Inactive workflows cannot be executed. Default `true`. |
| `CreatedAtUtc` | DateTimeOffset | UTC creation timestamp. |
| `UpdatedAtUtc` | DateTimeOffset | UTC last-modified timestamp. |
| `IsDeleted` | bool | Soft delete flag. |

## WorkflowStepDefinition (embedded in StepsJson)

Each element in `StepsJson` describes one step. Defined in `src/Lumos.Cloud/Workflow/WorkflowStepDefinition.cs`:

| Field | Type | Constraints | Description |
|---|---|---|---|
| `StepIndex` | int | 0–99 | Zero-based execution order. |
| `CapabilityId` | string | 1–128 chars | Capability to execute. |
| `TargetDeviceId` | string? | ≤64 chars | Overrides `DefaultTargetDeviceId` if set; `null` inherits. |
| `Arguments` | dict? | Max 32 entries; key ≤128, value ≤1024 | Fixed argument dictionary. No runtime expression substitution. |
| `TimeoutSeconds` | int | 1–300 | Per-step timeout. Default: 30. |
| `ContinueOnFailure` | bool | — | When `true`, step failure does not abort the workflow even if `StopOnFailure = true`. |
| `Label` | string? | — | Human-readable label shown in execution report. |

`Validate()` enforces all constraints and throws `InvalidOperationException` on failure.

## WorkflowExecutionEngine (Phase 06)

`src/Lumos.Cloud/Workflow/WorkflowExecutionEngine.cs` provides the runtime execution. It is registered as a singleton when persistence is configured.

### Execution flow

1. `StartAsync(definition, initiatorType, ct)` — creates a `WorkflowExecution` record (status `Running`), fires `RunAsync` as a background `Task`, and returns the execution ID immediately.
2. `ParseAndValidateSteps(definition)` — deserializes `StepsJson`, validates each step, enforces the 20-step limit, and **blocks all `screen.*` capability prefixes** (L3 capabilities are not automatable without pre-staged approval tokens).
3. Per step, calls `CapabilityCoordinator.SubmitAsync(capRequest, stepCts.Token)` and polls for completion via an internal `WaitForCompletionAsync` loop (500 ms polling interval).
4. Per-step and total-execution timeouts are enforced via linked `CancellationTokenSource`.
5. Each step result is persisted via `UpdateStepExecutionAsync`; overall status via `CompleteExecutionAsync`.
6. `CancelAsync(executionId, reason, ct)` — marks an execution as `Failed` with the supplied reason.

### 20-step limit

Workflows may contain at most 20 steps. Definitions exceeding this limit are rejected at execution time (and should be rejected at creation time too).

### L3 capability restriction

Capabilities with the `screen.*` prefix (and any other prefix blocked in `s_blockedCapabilityPrefixes`) cannot be used in automated workflows. L3 capabilities require the owner to supply an approval token at execution time — the workflow executor has no mechanism for this and blocks them unconditionally.

## WorkflowExecution entity

| Field | Type | Description |
|---|---|---|
| `Id` | Guid | Primary key. |
| `WorkflowDefinitionId` | Guid | FK to `WorkflowDefinition`. |
| `Status` | CapabilityStatus | Execution status. |
| `LastCompletedStepIndex` | int | Zero-based index of the last completed step; `-1` if not started. |
| `InitiatorType` | string | `"owner"` or `"scheduler"`. |
| `CancellationReason` | string? | Set when status is `Failed` via `CancelAsync`. |
| `StartedAtUtc` | DateTimeOffset | UTC start time. |
| `CompletedAtUtc` | DateTimeOffset? | UTC completion time (null while running). |
| `ElapsedMs` | long? | Total elapsed milliseconds (null while running). |

## WorkflowStepExecution entity

One record per step within a `WorkflowExecution`:

| Field | Type | Description |
|---|---|---|
| `WorkflowExecutionId` | Guid | FK to `WorkflowExecution`. |
| `StepIndex` | int | Zero-based step index from the definition. |
| `CapabilityId` | string | Capability executed. |
| `TargetDeviceId` | string | Device that executed it. |
| `Status` | CapabilityStatus | Per-step status. |
| `ErrorCode` | CapabilityErrorCode | Error code if failed. |
| `ResultPayload` | string? | Result payload on success. |
| `ElapsedMs` | long? | Per-step elapsed milliseconds. |

## IWorkflowRepository

Key methods in `src/Lumos.Persistence/Repositories/IWorkflowRepository.cs`:

| Method | Description |
|---|---|
| `CreateDefinitionAsync` | Persists a new workflow definition. |
| `GetDefinitionAsync` | Retrieves a definition by ID. |
| `ListDefinitionsAsync` | Lists all non-deleted definitions. |
| `UpdateDefinitionAsync` | Updates an existing definition. |
| `DeleteDefinitionAsync` | Soft-deletes a definition. |
| `CreateExecutionAsync` | Persists a new execution record. |
| `UpdateExecutionAsync` | Updates execution status and progress fields. |
| `ListExecutionsAsync` | Lists executions for a definition. |

## Security constraints

- Step arguments are fixed dictionaries set at definition time by the owner. No runtime expression substitution.
- `StepsJson` is validated before storage. Steps referencing invalid capability IDs or violating size constraints are rejected.
- AI-generated workflow proposals are always proposals until the owner explicitly saves them as a definition. The automation engine never executes a workflow from a raw AI response.
- Workflow-initiated capability executions are attributed as `InitiatorType = "workflow"` in `CapabilityExecution` audit records.
- L3 capabilities within a workflow require pre-staged approval tokens. The workflow executor does not auto-generate or reuse approval tokens. `screen.*` prefix is blocked unconditionally in `ParseAndValidateSteps`.
