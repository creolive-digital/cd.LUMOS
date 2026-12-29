using Lumos.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Lumos.Persistence;

/// <summary>EF Core DbContext for LUMOS persistent storage. Provider selected at construction time.</summary>
public sealed class LumosDbContext : DbContext
{
    /// <inheritdoc />
    public LumosDbContext(DbContextOptions<LumosDbContext> options) : base(options) { }

    // Phase 04 entities
    /// <summary>Owner profile (single row).</summary>
    public DbSet<OwnerProfile> OwnerProfiles => Set<OwnerProfile>();
    /// <summary>Persisted conversation sessions.</summary>
    public DbSet<Conversation> Conversations => Set<Conversation>();
    /// <summary>Visible and hidden conversation messages.</summary>
    public DbSet<ConversationMessage> ConversationMessages => Set<ConversationMessage>();
    /// <summary>Long-term memory records.</summary>
    public DbSet<MemoryRecord> MemoryRecords => Set<MemoryRecord>();
    /// <summary>Vector embeddings for memory records.</summary>
    public DbSet<MemoryEmbedding> MemoryEmbeddings => Set<MemoryEmbedding>();
    /// <summary>Lightweight memory lifecycle audit log.</summary>
    public DbSet<MemoryAuditLog> MemoryAuditLogs => Set<MemoryAuditLog>();

    // Phase 05 entities
    /// <summary>Durable scheduled capability executions.</summary>
    public DbSet<ScheduledTask> ScheduledTasks => Set<ScheduledTask>();
    /// <summary>Owner reminders with optional recurrence.</summary>
    public DbSet<Reminder> Reminders => Set<Reminder>();
    /// <summary>Persistent capability execution records.</summary>
    public DbSet<CapabilityExecution> CapabilityExecutions => Set<CapabilityExecution>();
    /// <summary>Owner-defined automation workflow definitions.</summary>
    public DbSet<WorkflowDefinition> WorkflowDefinitions => Set<WorkflowDefinition>();
    /// <summary>Workflow execution runs.</summary>
    public DbSet<WorkflowExecution> WorkflowExecutions => Set<WorkflowExecution>();
    /// <summary>Per-step execution records within a workflow run.</summary>
    public DbSet<WorkflowStepExecution> WorkflowStepExecutions => Set<WorkflowStepExecution>();
    /// <summary>Owner approval records for L3 capability requests.</summary>
    public DbSet<ActionApproval> ActionApprovals => Set<ActionApproval>();
    /// <summary>Bounded audit log for capability execution lifecycle events.</summary>
    public DbSet<ExecutionAuditLog> ExecutionAuditLogs => Set<ExecutionAuditLog>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // SQLite does not support DateTimeOffset natively in ORDER BY / comparisons.
        // Map all DateTimeOffset columns to long (Unix ms) so SQLite sorts correctly.
        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var dtoConverter = new ValueConverter<DateTimeOffset, long>(
                v => v.ToUnixTimeMilliseconds(),
                v => DateTimeOffset.FromUnixTimeMilliseconds(v));
            var dtoNullableConverter = new ValueConverter<DateTimeOffset?, long?>(
                v => v.HasValue ? v.Value.ToUnixTimeMilliseconds() : (long?)null,
                v => v.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(v.Value) : (DateTimeOffset?)null);

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(DateTimeOffset))
                        property.SetValueConverter(dtoConverter);
                    else if (property.ClrType == typeof(DateTimeOffset?))
                        property.SetValueConverter(dtoNullableConverter);
                }
            }
        }

        // ---- Phase 04 model configuration ----

        modelBuilder.Entity<OwnerProfile>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.DisplayName).HasMaxLength(100).IsRequired();
            e.Property(p => p.PreferredLanguage).HasMaxLength(20).IsRequired().HasDefaultValue("en");
            e.Property(p => p.ResponseStyle).HasMaxLength(50).IsRequired().HasDefaultValue("conversational");
            e.Property(p => p.PreferredAvatar).HasMaxLength(50);
            e.Property(p => p.PreferredVoice).HasMaxLength(50);
            e.Property(p => p.TimeZoneId).HasMaxLength(100);
            e.Property(p => p.ExplicitPreferences).HasMaxLength(4096);
        });

        modelBuilder.Entity<Conversation>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.Title).HasMaxLength(200).IsRequired();
            e.HasMany(c => c.Messages)
             .WithOne(m => m.Conversation)
             .HasForeignKey(m => m.ConversationId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(c => c.MemoryRecords)
             .WithOne(r => r.SourceConversation)
             .HasForeignKey(r => r.SourceConversationId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
        });

        modelBuilder.Entity<ConversationMessage>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Role).HasMaxLength(20).IsRequired();
            e.Property(m => m.Content).HasMaxLength(32000).IsRequired();
            e.HasIndex(m => new { m.ConversationId, m.CreatedAtUtc });
        });

        modelBuilder.Entity<MemoryRecord>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Category).HasMaxLength(50).IsRequired();
            e.Property(r => r.Content).HasMaxLength(8192).IsRequired();
            e.Property(r => r.SourceType).HasMaxLength(50).IsRequired();
            e.Property(r => r.RetentionPolicy).HasMaxLength(50).IsRequired();
            e.HasIndex(r => r.IsDeleted);
            e.HasIndex(r => r.IsOwnerConfirmed);
            e.HasIndex(r => r.Category);
            e.HasOne(r => r.Embedding)
             .WithOne(emb => emb.MemoryRecord)
             .HasForeignKey<MemoryEmbedding>(emb => emb.MemoryRecordId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(r => r.AuditLogs)
             .WithOne(a => a.MemoryRecord)
             .HasForeignKey(a => a.MemoryRecordId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MemoryEmbedding>(e =>
        {
            e.HasKey(emb => emb.Id);
            e.Property(emb => emb.ModelName).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<MemoryAuditLog>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Action).HasMaxLength(50).IsRequired();
            e.Property(a => a.ActorType).HasMaxLength(50).IsRequired();
            e.HasIndex(a => a.MemoryRecordId);
            e.HasIndex(a => a.Timestamp);
        });

        // ---- Phase 05 model configuration ----

        modelBuilder.Entity<ScheduledTask>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.Title).HasMaxLength(200).IsRequired();
            e.Property(t => t.CapabilityId).HasMaxLength(128).IsRequired();
            e.Property(t => t.TargetDeviceId).HasMaxLength(64).IsRequired();
            e.Property(t => t.ArgumentsJson).HasMaxLength(4096).IsRequired();
            e.Property(t => t.RecurrenceRule).HasMaxLength(100);
            e.Property(t => t.TimeZoneId).HasMaxLength(100).IsRequired();
            e.Property(t => t.MissedRunPolicy).HasMaxLength(20).IsRequired();
            e.HasIndex(t => t.NextFireAtUtc);
            e.HasIndex(t => t.IsActive);
            e.HasIndex(t => t.IsDeleted);
            e.HasIndex(t => t.ClaimedAtUtc);
            e.HasIndex(t => t.SuspendedForReviewSince);
            e.HasMany(t => t.Executions)
             .WithOne(ex => ex.ScheduledTask)
             .HasForeignKey(ex => ex.ScheduledTaskId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
        });

        modelBuilder.Entity<Reminder>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Title).HasMaxLength(200).IsRequired();
            e.Property(r => r.Body).HasMaxLength(2000);
            e.Property(r => r.TimeZoneId).HasMaxLength(100).IsRequired();
            e.Property(r => r.RecurrenceRule).HasMaxLength(100);
            e.HasIndex(r => r.FireAtUtc);
            e.HasIndex(r => r.IsActive);
            e.HasIndex(r => r.IsDeleted);
        });

        modelBuilder.Entity<CapabilityExecution>(e =>
        {
            e.HasKey(ex => ex.Id);
            e.Property(ex => ex.CapabilityId).HasMaxLength(128).IsRequired();
            e.Property(ex => ex.TargetDeviceId).HasMaxLength(64).IsRequired();
            e.Property(ex => ex.ArgumentsJson).HasMaxLength(4096).IsRequired();
            e.Property(ex => ex.ResultPayload).HasMaxLength(65536);
            e.Property(ex => ex.ApprovalTokenHash).HasMaxLength(128);
            e.Property(ex => ex.InitiatorType).HasMaxLength(20).IsRequired();
            e.HasIndex(ex => ex.CapabilityId);
            e.HasIndex(ex => ex.TargetDeviceId);
            e.HasIndex(ex => ex.RequestedAtUtc);
            e.HasIndex(ex => ex.Status);
            e.HasMany(ex => ex.AuditLogs)
             .WithOne(a => a.CapabilityExecution)
             .HasForeignKey(a => a.CapabilityExecutionId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(ex => ex.WorkflowExecution)
             .WithMany(we => we.CapabilityExecutions)
             .HasForeignKey(ex => ex.WorkflowExecutionId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
        });

        modelBuilder.Entity<WorkflowDefinition>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Name).HasMaxLength(200).IsRequired();
            e.Property(d => d.Description).HasMaxLength(2000);
            e.Property(d => d.DefaultTargetDeviceId).HasMaxLength(64).IsRequired();
            e.Property(d => d.StepsJson).HasMaxLength(32000).IsRequired();
            e.HasIndex(d => d.IsActive);
            e.HasIndex(d => d.IsDeleted);
            e.HasMany(d => d.Executions)
             .WithOne(we => we.WorkflowDefinition)
             .HasForeignKey(we => we.WorkflowDefinitionId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkflowExecution>(e =>
        {
            e.HasKey(we => we.Id);
            e.Property(we => we.InitiatorType).HasMaxLength(20).IsRequired();
            e.Property(we => we.CancellationReason).HasMaxLength(500);
            e.HasIndex(we => we.WorkflowDefinitionId);
            e.HasIndex(we => we.Status);
            e.HasIndex(we => we.StartedAtUtc);
            e.HasMany(we => we.StepExecutions)
             .WithOne(s => s.WorkflowExecution)
             .HasForeignKey(s => s.WorkflowExecutionId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkflowStepExecution>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.CapabilityId).HasMaxLength(128).IsRequired();
            e.Property(s => s.ResultPayload).HasMaxLength(65536);
            e.HasIndex(s => new { s.WorkflowExecutionId, s.StepIndex });
        });

        modelBuilder.Entity<ActionApproval>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.TokenHash).HasMaxLength(128).IsRequired(false); // Null while pending.
            e.Property(a => a.CapabilityId).HasMaxLength(128).IsRequired();
            e.Property(a => a.TargetDeviceId).HasMaxLength(64).IsRequired();
            e.Property(a => a.ArgumentsHash).HasMaxLength(128).IsRequired();
            e.Property(a => a.ResourceIdentifier).HasMaxLength(1024).IsRequired();
            e.Property(a => a.OperationName).HasMaxLength(100).IsRequired();
            e.Property(a => a.Description).HasMaxLength(2000).IsRequired();
            e.Property(a => a.RequesterSessionIdHash).HasMaxLength(128).IsRequired(false);
            e.Property(a => a.RequestCorrelationId).HasMaxLength(128).IsRequired(false);
            // SQLite treats NULL values as distinct in UNIQUE indexes, so multiple pending rows (null hash) are permitted.
            e.HasIndex(a => a.TokenHash).IsUnique();
            e.HasIndex(a => a.Status);
            e.HasIndex(a => a.ExpiresAtUtc);
            e.HasIndex(a => a.IsConsumed);
            e.HasIndex(a => a.RequesterSessionIdHash);
        });

        modelBuilder.Entity<ExecutionAuditLog>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Event).HasMaxLength(50).IsRequired();
            e.Property(a => a.ActorType).HasMaxLength(50).IsRequired();
            e.Property(a => a.CapabilityId).HasMaxLength(128).IsRequired();
            e.Property(a => a.TargetDeviceId).HasMaxLength(64).IsRequired();
            e.Property(a => a.SafeDetail).HasMaxLength(500);
            e.HasIndex(a => a.CapabilityExecutionId);
            e.HasIndex(a => a.Timestamp);
        });
    }
}
