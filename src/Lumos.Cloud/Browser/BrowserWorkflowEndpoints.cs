using System.Security.Claims;
using Lumos.Cloud.Workflow;
using Lumos.Contracts;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;

namespace Lumos.Cloud;

/// <summary>Browser-authenticated CRUD endpoints for workflow definitions and executions.</summary>
internal static class BrowserWorkflowEndpoints
{
    private const int MaxPageSize = 50;

    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/browser/workflows").RequireAuthorization("BrowserOwner");
        group.AddEndpointFilter(NoCacheFilter);

        // Workflow definitions
        group.MapGet("", ListDefinitionsAsync);
        group.MapPost("", CreateDefinitionAsync);
        group.MapGet("/{id:guid}", GetDefinitionAsync);
        group.MapPut("/{id:guid}", UpdateDefinitionAsync);
        group.MapDelete("/{id:guid}", DeleteDefinitionAsync);

        // Workflow executions
        group.MapGet("/{id:guid}/executions", ListExecutionsAsync);
        group.MapGet("/executions/{execId:guid}", GetExecutionAsync);
        // Owner-initiated workflow execution and cancellation
        group.MapPost("/{id:guid}/execute", ExecuteWorkflowAsync);
        group.MapPost("/executions/{execId:guid}/cancel", CancelExecutionAsync);
    }

    private static async Task<IResult> ListDefinitionsAsync(
        IWorkflowRepository repo, bool? active = null, CancellationToken cancellationToken = default)
    {
        var defs = await repo.ListDefinitionsAsync(active, cancellationToken);
        return Results.Ok(new { definitions = defs.Select(DefinitionView).ToArray() });
    }

    private static async Task<IResult> CreateDefinitionAsync(
        CreateWorkflowRequest? request,
        IWorkflowRepository repo,
        ClaimsPrincipal user, HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        if (!request.IsValid()) return Results.Problem(statusCode: 400, title: "Invalid workflow definition.");

        var def = new WorkflowDefinition
        {
            Id = Guid.NewGuid(),
            Name = request.Name,
            Description = request.Description ?? string.Empty,
            DefaultTargetDeviceId = request.DefaultTargetDeviceId ?? string.Empty,
            StepsJson = request.StepsJson ?? "[]",
            MaxDurationSeconds = Math.Clamp(request.MaxDurationSeconds ?? 300, 10, 3600),
            StopOnFailure = request.StopOnFailure ?? true,
            IsActive = true
        };
        var saved = await repo.CreateDefinitionAsync(def, cancellationToken);
        return Results.Created($"/api/browser/workflows/{saved.Id}", DefinitionView(saved));
    }

    private static async Task<IResult> GetDefinitionAsync(
        Guid id, IWorkflowRepository repo, CancellationToken cancellationToken)
    {
        var def = await repo.GetDefinitionAsync(id, cancellationToken);
        return def is null ? Results.NotFound() : Results.Ok(DefinitionView(def));
    }

    private static async Task<IResult> UpdateDefinitionAsync(
        Guid id, UpdateWorkflowRequest? request,
        IWorkflowRepository repo,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        var def = await repo.GetDefinitionAsync(id, cancellationToken);
        if (def is null) return Results.NotFound();

        if (request.Name is not null) def.Name = request.Name;
        if (request.Description is not null) def.Description = request.Description;
        if (request.StepsJson is not null) def.StepsJson = request.StepsJson;
        if (request.IsActive.HasValue) def.IsActive = request.IsActive.Value;
        await repo.UpdateDefinitionAsync(def, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteDefinitionAsync(
        Guid id, IWorkflowRepository repo,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        var deleted = await repo.DeleteDefinitionAsync(id, cancellationToken);
        return deleted ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> ListExecutionsAsync(
        Guid id, IWorkflowRepository repo, CancellationToken cancellationToken)
    {
        var execs = await repo.ListExecutionsAsync(id, limit: MaxPageSize, cancellationToken);
        return Results.Ok(new { executions = execs.Select(ExecutionView).ToArray() });
    }

    private static async Task<IResult> GetExecutionAsync(
        Guid execId, IWorkflowRepository repo, CancellationToken cancellationToken)
    {
        var exec = await repo.GetExecutionAsync(execId, cancellationToken);
        return exec is null ? Results.NotFound() : Results.Ok(ExecutionView(exec));
    }

    private static async Task<IResult> ExecuteWorkflowAsync(
        Guid id,
        IWorkflowRepository repo,
        WorkflowExecutionEngine? engine,
        ClaimsPrincipal user, HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (engine is null)
            return Results.Problem(statusCode: 503, title: "Workflow execution engine not configured.");
        var def = await repo.GetDefinitionAsync(id, cancellationToken);
        if (def is null) return Results.NotFound();
        if (!def.IsActive || def.IsDeleted)
            return Results.Problem(statusCode: 409, title: "Workflow is not active.");

        try
        {
            var execId = await engine.StartAsync(def, "owner", cancellationToken);
            return Results.Accepted($"/api/browser/workflows/executions/{execId}",
                new { executionId = execId, status = "Dispatched" });
        }
        catch (InvalidOperationException ex)
        {
            return Results.Problem(statusCode: 400, title: ex.Message);
        }
    }

    private static async Task<IResult> CancelExecutionAsync(
        Guid execId,
        WorkflowExecutionEngine? engine,
        ClaimsPrincipal user, HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (engine is null)
            return Results.Problem(statusCode: 503, title: "Workflow execution engine not configured.");
        var cancelled = await engine.CancelAsync(execId, "Owner requested cancellation.", cancellationToken);
        return cancelled ? Results.NoContent() : Results.NotFound();
    }

    private static object DefinitionView(WorkflowDefinition d) => new
    {
        id = d.Id,
        name = d.Name,
        description = d.Description,
        defaultTargetDeviceId = d.DefaultTargetDeviceId,
        maxDurationSeconds = d.MaxDurationSeconds,
        stopOnFailure = d.StopOnFailure,
        isActive = d.IsActive,
        stepCount = string.IsNullOrEmpty(d.StepsJson) ? 0 : CountJsonArrayItems(d.StepsJson)
    };

    private static object ExecutionView(WorkflowExecution e) => new
    {
        id = e.Id,
        workflowDefinitionId = e.WorkflowDefinitionId,
        status = e.Status.ToString(),
        lastCompletedStepIndex = e.LastCompletedStepIndex,
        initiatorType = e.InitiatorType,
        startedAtUtc = e.StartedAtUtc,
        completedAtUtc = e.CompletedAtUtc,
        elapsedMs = e.ElapsedMs
    };

    private static int CountJsonArrayItems(string json)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            return doc.RootElement.GetArrayLength();
        }
        catch { return 0; }
    }

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        ctx.HttpContext.Response.Headers.Pragma = "no-cache";
        return await next(ctx);
    }
}

/// <summary>Request to create a workflow definition.</summary>
internal sealed record CreateWorkflowRequest
{
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string? DefaultTargetDeviceId { get; init; }
    public string? StepsJson { get; init; }
    public int? MaxDurationSeconds { get; init; }
    public bool? StopOnFailure { get; init; }

    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(Name) && Name.Length <= 200;
}

/// <summary>Patch request for a workflow definition.</summary>
internal sealed record UpdateWorkflowRequest
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public string? StepsJson { get; init; }
    public bool? IsActive { get; init; }
}
