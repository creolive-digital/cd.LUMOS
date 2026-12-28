# Automation engine

The automation engine provides owner-defined multi-step workflows. A `WorkflowDefinition` is an ordered sequence of capability steps; a `WorkflowExecution` tracks one run of that definition. All types are in `src/Lumos.Persistence/`.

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

Each element in `StepsJson` describes one step:

| Field | Type | Description |
|---|---|---|
| `StepIndex` | int | Zero-based execution order. |
| `CapabilityId` | string | Capability to execute. Must be registered; validated at workflow creation. |
| `TargetDeviceId` | string? | Overrides `DefaultTargetDeviceId` if set. |
| `Arguments` | dict | Fixed argument dictionary. No runtime expression substitution. |
| `ContinueOnFailure` | bool | If `StopOnFailure` is true at the workflow level but this step has `ContinueOnFailure = true`, this step's failure does not abort the workflow. |

## WorkflowExecution entity

| Field | Type | Description |
|---|---|---|
| `Id` | Guid | Primary key. |
| `WorkflowDefinitionId` | Guid | FK to `WorkflowDefinition`. |
| `Status` | CapabilityStatus | Execution status. |
| `LastCompletedStepIndex` | int | Zero-based index of the last completed step; `-1` if not started. |
| `InitiatorType` | string | `"owner"` or `"scheduler"`. |
| `CancellationReason` | string? | Set when status is `Cancelled`. |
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

- Workflow step arguments (`Arguments`) are fixed dictionaries set at definition time by the owner. They are not AI-generated and not subject to runtime expression substitution.
- `StepsJson` is validated before storage. Steps referencing unregistered capability IDs are rejected at definition creation time.
- AI-generated workflow proposals (e.g., from a Gemini function-calling interaction) are always proposals until the owner explicitly saves them as a definition. The automation engine never executes a workflow from a raw AI response.
- Workflow-initiated capability executions are attributed as `InitiatorType = "workflow"` in `CapabilityExecution` audit records.
- L3 capabilities within a workflow require approval tokens at execution time, the same as direct capability calls. The workflow executor does not auto-generate tokens.
