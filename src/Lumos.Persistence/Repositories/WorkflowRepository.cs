using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Lumos.Persistence.Repositories;

/// <inheritdoc />
public sealed class WorkflowRepository(LumosDbContext db) : IWorkflowRepository
{
    /// <inheritdoc/>
    public async Task<WorkflowDefinition?> GetDefinitionAsync(Guid id, CancellationToken cancellationToken = default)
        => await db.WorkflowDefinitions.FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WorkflowDefinition>> ListDefinitionsAsync(bool? activeOnly = null, CancellationToken cancellationToken = default)
    {
        var query = db.WorkflowDefinitions.Where(d => !d.IsDeleted);
        if (activeOnly == true) query = query.Where(d => d.IsActive);
        else if (activeOnly == false) query = query.Where(d => !d.IsActive);
        return await query.OrderBy(d => d.Name).ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<WorkflowDefinition> CreateDefinitionAsync(WorkflowDefinition definition, CancellationToken cancellationToken = default)
    {
        if (definition.Id == Guid.Empty) definition.Id = Guid.NewGuid();
        definition.CreatedAtUtc = definition.UpdatedAtUtc = DateTimeOffset.UtcNow;
        db.WorkflowDefinitions.Add(definition);
        await db.SaveChangesAsync(cancellationToken);
        return definition;
    }

    /// <inheritdoc/>
    public async Task UpdateDefinitionAsync(WorkflowDefinition definition, CancellationToken cancellationToken = default)
    {
        definition.UpdatedAtUtc = DateTimeOffset.UtcNow;
        db.WorkflowDefinitions.Update(definition);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteDefinitionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var updated = await db.WorkflowDefinitions
            .Where(d => d.Id == id && !d.IsDeleted)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.IsDeleted, true)
                .SetProperty(d => d.UpdatedAtUtc, DateTimeOffset.UtcNow),
                cancellationToken);
        return updated > 0;
    }

    /// <inheritdoc/>
    public async Task<WorkflowExecution?> GetExecutionAsync(Guid id, CancellationToken cancellationToken = default)
        => await db.WorkflowExecutions.Include(e => e.StepExecutions).FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WorkflowExecution>> ListExecutionsAsync(Guid? definitionId = null, int limit = 50, CancellationToken cancellationToken = default)
    {
        var query = db.WorkflowExecutions.AsQueryable();
        if (definitionId.HasValue) query = query.Where(e => e.WorkflowDefinitionId == definitionId.Value);
        return await query.OrderByDescending(e => e.StartedAtUtc).Take(Math.Clamp(limit, 1, 200)).ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<WorkflowExecution> CreateExecutionAsync(WorkflowExecution execution, CancellationToken cancellationToken = default)
    {
        if (execution.Id == Guid.Empty) execution.Id = Guid.NewGuid();
        execution.StartedAtUtc = DateTimeOffset.UtcNow;
        db.WorkflowExecutions.Add(execution);
        await db.SaveChangesAsync(cancellationToken);
        return execution;
    }

    /// <inheritdoc/>
    public async Task UpdateExecutionAsync(WorkflowExecution execution, CancellationToken cancellationToken = default)
    {
        db.WorkflowExecutions.Update(execution);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task AddStepExecutionAsync(WorkflowStepExecution step, CancellationToken cancellationToken = default)
    {
        if (step.Id == Guid.Empty) step.Id = Guid.NewGuid();
        db.WorkflowStepExecutions.Add(step);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task UpdateStepExecutionAsync(WorkflowStepExecution step, CancellationToken cancellationToken = default)
    {
        db.WorkflowStepExecutions.Update(step);
        await db.SaveChangesAsync(cancellationToken);
    }
}
