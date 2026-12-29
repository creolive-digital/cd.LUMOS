using System.Text.Json;
using Lumos.Contracts;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Lumos.Cloud.Workflow;

/// <summary>
/// Executes workflow definitions step-by-step via the CapabilityCoordinator.
/// Each step is validated against the capability registry before dispatch.
/// L3 capabilities cannot be executed in automated workflows (require interactive approval).
/// No shell execution, arbitrary code, or unbounded loops are permitted.
/// </summary>
internal sealed class WorkflowExecutionEngine(
    CapabilityCoordinator capabilities,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<WorkflowExecutionEngine> logger)
{
    private static readonly JsonSerializerOptions s_jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
    };

    // Disallow L3+ from automated workflow execution (requires interactive approval).
    private static readonly HashSet<string> s_blockedCapabilityPrefixes =
        new(StringComparer.OrdinalIgnoreCase) { "screen." };

    // ---- Public API ----

    /// <summary>
    /// Starts a workflow execution. Returns the execution ID immediately; execution proceeds in background.
    /// Call <see cref="GetExecutionAsync"/> to poll status.
    /// </summary>
    internal async Task<Guid> StartAsync(
        WorkflowDefinition definition,
        string initiatorType,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!definition.IsActive || definition.IsDeleted)
            throw new InvalidOperationException("Workflow definition is not active.");

        var steps = ParseAndValidateSteps(definition);

        var execution = new WorkflowExecution
        {
            Id = Guid.NewGuid(),
            WorkflowDefinitionId = definition.Id,
            Status = CapabilityStatus.Dispatched,
            LastCompletedStepIndex = -1,
            InitiatorType = initiatorType,
            StartedAtUtc = clock.GetUtcNow()
        };

        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
            await repo.CreateExecutionAsync(execution, cancellationToken);
        }

        // Fire-and-forget background execution (not awaited by caller).
        _ = Task.Run(() => RunAsync(definition, execution.Id, steps,
            TimeSpan.FromSeconds(Math.Clamp(definition.MaxDurationSeconds, 60, 3600))), CancellationToken.None);

        return execution.Id;
    }

    /// <summary>Requests cancellation of a running workflow execution.</summary>
    internal async Task<bool> CancelAsync(Guid executionId, string reason, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var execution = await repo.GetExecutionAsync(executionId, cancellationToken);
        if (execution is null) return false;
        if (execution.Status is CapabilityStatus.Succeeded or CapabilityStatus.Failed or CapabilityStatus.Expired)
            return false;
        execution.Status = CapabilityStatus.Failed;
        execution.CancellationReason = reason.Length > 500 ? reason[..500] : reason;
        execution.CompletedAtUtc = clock.GetUtcNow();
        execution.ElapsedMs = (long)(clock.GetUtcNow() - execution.StartedAtUtc).TotalMilliseconds;
        await repo.UpdateExecutionAsync(execution, cancellationToken);
        logger.LogInformation("Workflow execution {Id} cancelled: {Reason}", executionId, reason);
        return true;
    }

    // ---- Internal ----

    private async Task RunAsync(
        WorkflowDefinition definition,
        Guid executionId,
        IReadOnlyList<WorkflowStepDefinition> steps,
        TimeSpan totalTimeout)
    {
        using var cts = new CancellationTokenSource(totalTimeout);
        var token = cts.Token;
        var startedAt = clock.GetUtcNow();
        CapabilityStatus finalStatus = CapabilityStatus.Succeeded;

        try
        {
            await SetExecutionStatusAsync(executionId, CapabilityStatus.Running, null, token);

            for (var i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                token.ThrowIfCancellationRequested();

                var stepExecution = new WorkflowStepExecution
                {
                    Id = Guid.NewGuid(),
                    WorkflowExecutionId = executionId,
                    StepIndex = step.StepIndex,
                    CapabilityId = step.CapabilityId,
                    StartedAtUtc = clock.GetUtcNow(),
                    Status = CapabilityStatus.Running
                };
                await AddStepExecutionAsync(stepExecution, token);

                bool stepSucceeded;
                string? stepPayload = null;
                CapabilityErrorCode stepError = CapabilityErrorCode.None;

                try
                {
                    var targetDevice = step.TargetDeviceId ?? definition.DefaultTargetDeviceId;
                    var now = clock.GetUtcNow();
                    var capRequest = new CapabilityRequest(
                        RequestId: Guid.NewGuid(),
                        ProtocolVersion: Protocol.Version,
                        TargetDeviceId: targetDevice,
                        CapabilityId: step.CapabilityId,
                        Arguments: step.Arguments ?? new Dictionary<string, string>(),
                        ApprovalToken: null, // Automated workflows cannot supply L3 approval tokens.
                        CreatedAtUtc: now,
                        ExpiresAtUtc: now.AddSeconds(step.TimeoutSeconds + 5));

                    using var stepCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    stepCts.CancelAfter(TimeSpan.FromSeconds(step.TimeoutSeconds + 10));

                    var (code, snapshot) = await capabilities.SubmitAsync(capRequest, stepCts.Token);
                    if (code != CapabilityErrorCode.None)
                    {
                        stepError = code;
                        stepSucceeded = false;
                    }
                    else
                    {
                        // Poll for completion with per-step timeout.
                        var waitResult = await WaitForCompletionAsync(capRequest.RequestId,
                            TimeSpan.FromSeconds(step.TimeoutSeconds), stepCts.Token);
                        stepSucceeded = waitResult.Succeeded;
                        stepPayload = waitResult.Payload;
                        stepError = waitResult.ErrorCode;
                    }
                }
                catch (OperationCanceledException)
                {
                    stepError = CapabilityErrorCode.ExecutionTimeout;
                    stepSucceeded = false;
                }
                catch (Exception)
                {
                    stepError = CapabilityErrorCode.AgentError;
                    stepSucceeded = false;
                }

                stepExecution.Status = stepSucceeded ? CapabilityStatus.Succeeded : CapabilityStatus.Failed;
                stepExecution.ResultPayload = stepPayload;
                stepExecution.ErrorCode = stepError;
                stepExecution.CompletedAtUtc = clock.GetUtcNow();
                await UpdateStepExecutionAsync(stepExecution, token);
                await UpdateLastCompletedStepAsync(executionId, step.StepIndex, token);

                if (!stepSucceeded)
                {
                    logger.LogWarning("Workflow {ExecId} step {Step} failed: {Code}", executionId, step.StepIndex, stepError);
                    if (definition.StopOnFailure && !step.ContinueOnFailure)
                    {
                        finalStatus = CapabilityStatus.Failed;
                        break;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            finalStatus = CapabilityStatus.Failed;
            logger.LogWarning("Workflow {ExecId} timed out or cancelled", executionId);
        }
        catch (Exception ex)
        {
            finalStatus = CapabilityStatus.Failed;
            logger.LogWarning("Workflow {ExecId} aborted: {Msg}", executionId, ex.GetType().Name);
        }

        var elapsed = (long)(clock.GetUtcNow() - startedAt).TotalMilliseconds;
        await CompleteExecutionAsync(executionId, finalStatus, elapsed, CancellationToken.None);
    }

    private sealed record WaitResult(bool Succeeded, string? Payload, CapabilityErrorCode ErrorCode);

    private async Task<WaitResult> WaitForCompletionAsync(
        Guid requestId,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + timeout;
        while (clock.GetUtcNow() < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var snapshot = capabilities.Get(requestId);
            if (snapshot is null) return new WaitResult(false, null, CapabilityErrorCode.AgentError);
            if (snapshot.Status == CapabilityStatus.Succeeded)
                return new WaitResult(true, snapshot.Result?.Payload, CapabilityErrorCode.None);
            if (snapshot.Status == CapabilityStatus.Failed || snapshot.Status == CapabilityStatus.Expired)
                return new WaitResult(false, null, snapshot.Result?.ErrorCode ?? CapabilityErrorCode.AgentError);
            await Task.Delay(500, cancellationToken);
        }
        return new WaitResult(false, null, CapabilityErrorCode.ExecutionTimeout);
    }

    private static IReadOnlyList<WorkflowStepDefinition> ParseAndValidateSteps(WorkflowDefinition definition)
    {
        List<WorkflowStepDefinition> steps;
        try
        {
            steps = JsonSerializer.Deserialize<List<WorkflowStepDefinition>>(definition.StepsJson, s_jsonOpts)
                ?? throw new InvalidOperationException("Steps JSON is null.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Workflow steps JSON invalid: {ex.Message}");
        }

        if (steps.Count == 0) throw new InvalidOperationException("Workflow has no steps.");
        if (steps.Count > 20) throw new InvalidOperationException("Workflow exceeds 20-step limit.");

        for (var i = 0; i < steps.Count; i++)
        {
            steps[i].Validate();
            // Prevent L3+ capabilities in automated workflows.
            foreach (var blocked in s_blockedCapabilityPrefixes)
                if (steps[i].CapabilityId.StartsWith(blocked, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        $"Step {steps[i].StepIndex}: '{steps[i].CapabilityId}' requires interactive approval and cannot be used in automated workflows.");
        }

        // Ensure step indices are unique and ordered.
        var indices = steps.Select(s => s.StepIndex).ToList();
        if (indices.Distinct().Count() != indices.Count)
            throw new InvalidOperationException("Duplicate step indices.");

        return steps.OrderBy(s => s.StepIndex).ToList();
    }

    // ---- Persistence helpers ----

    private async Task SetExecutionStatusAsync(Guid id, CapabilityStatus status, string? cancellationReason, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var execution = await repo.GetExecutionAsync(id, ct);
        if (execution is null) return;
        execution.Status = status;
        execution.CancellationReason = cancellationReason;
        await repo.UpdateExecutionAsync(execution, ct);
    }

    private async Task UpdateLastCompletedStepAsync(Guid id, int stepIndex, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var execution = await repo.GetExecutionAsync(id, ct);
        if (execution is null) return;
        if (stepIndex > execution.LastCompletedStepIndex)
            execution.LastCompletedStepIndex = stepIndex;
        await repo.UpdateExecutionAsync(execution, ct);
    }

    private async Task CompleteExecutionAsync(Guid id, CapabilityStatus status, long elapsedMs, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var execution = await repo.GetExecutionAsync(id, ct);
        if (execution is null) return;
        execution.Status = status;
        execution.CompletedAtUtc = clock.GetUtcNow();
        execution.ElapsedMs = elapsedMs;
        await repo.UpdateExecutionAsync(execution, ct);
    }

    private async Task AddStepExecutionAsync(WorkflowStepExecution step, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        await repo.AddStepExecutionAsync(step, ct);
    }

    private async Task UpdateStepExecutionAsync(WorkflowStepExecution step, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        await repo.UpdateStepExecutionAsync(step, ct);
    }
}
