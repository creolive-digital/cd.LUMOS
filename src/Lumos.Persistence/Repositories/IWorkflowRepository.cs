using Lumos.Persistence.Entities;

namespace Lumos.Persistence.Repositories;

/// <summary>Persistent storage for workflow definitions and execution history.</summary>
public interface IWorkflowRepository
{
    // Definitions
    /// <summary>Returns the workflow definition by primary key, or null if not found.</summary>
    Task<WorkflowDefinition?> GetDefinitionAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Returns all workflow definitions, optionally filtered by active state.</summary>
    Task<IReadOnlyList<WorkflowDefinition>> ListDefinitionsAsync(bool? activeOnly = null, CancellationToken cancellationToken = default);
    /// <summary>Persists a new workflow definition.</summary>
    Task<WorkflowDefinition> CreateDefinitionAsync(WorkflowDefinition definition, CancellationToken cancellationToken = default);
    /// <summary>Saves changes to an existing workflow definition.</summary>
    Task UpdateDefinitionAsync(WorkflowDefinition definition, CancellationToken cancellationToken = default);
    /// <summary>Soft-deletes the workflow definition. Returns false if the definition was not found.</summary>
    Task<bool> DeleteDefinitionAsync(Guid id, CancellationToken cancellationToken = default);

    // Executions
    /// <summary>Returns the workflow execution by primary key, or null if not found.</summary>
    Task<WorkflowExecution?> GetExecutionAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Returns recent executions, optionally filtered by definition ID, newest first.</summary>
    Task<IReadOnlyList<WorkflowExecution>> ListExecutionsAsync(Guid? definitionId = null, int limit = 50, CancellationToken cancellationToken = default);
    /// <summary>Persists a new workflow execution record.</summary>
    Task<WorkflowExecution> CreateExecutionAsync(WorkflowExecution execution, CancellationToken cancellationToken = default);
    /// <summary>Saves changes to an existing workflow execution record.</summary>
    Task UpdateExecutionAsync(WorkflowExecution execution, CancellationToken cancellationToken = default);
    /// <summary>Appends a step execution record to the given workflow execution.</summary>
    Task AddStepExecutionAsync(WorkflowStepExecution step, CancellationToken cancellationToken = default);
    /// <summary>Saves changes to an existing workflow step execution record.</summary>
    Task UpdateStepExecutionAsync(WorkflowStepExecution step, CancellationToken cancellationToken = default);
}
