-- LUMOS SQL Server 2025 — schema verification
-- Run after EF Core migrations to confirm expected tables are present
-- and the lumos_app account has correct permissions.
--
-- Table names match EF Core DbSet property names (pluralised entity names).
--
-- Usage:
--   sqlcmd -S 127.0.0.1,1433 -U lumos_app -P <password> -d LUMOS -i verify-schema.sql

USE [LUMOS];
GO

PRINT '=== LUMOS Schema Verification ===';
PRINT '';

-- Expected tables (exact EF Core entity table names)
DECLARE @expected TABLE (TableName NVARCHAR(128));
INSERT INTO @expected VALUES
    -- Phase 04 entities
    ('OwnerProfiles'),
    ('Conversations'),
    ('ConversationMessages'),
    ('MemoryRecords'),
    ('MemoryEmbeddings'),
    ('MemoryAuditLogs'),
    -- Phase 05 entities
    ('ScheduledTasks'),
    ('Reminders'),
    ('CapabilityExecutions'),
    ('WorkflowDefinitions'),
    ('WorkflowExecutions'),
    ('WorkflowStepExecutions'),
    ('ActionApprovals'),
    ('ExecutionAuditLogs');

-- Check which tables exist
DECLARE @missing INT = 0;
SELECT
    e.TableName,
    CASE WHEN t.name IS NOT NULL THEN 'EXISTS' ELSE 'MISSING' END AS [Status]
FROM @expected e
LEFT JOIN sys.tables t ON t.name = e.TableName AND t.schema_id = SCHEMA_ID('dbo')
ORDER BY e.TableName;

SELECT @missing = COUNT(*)
FROM @expected e
LEFT JOIN sys.tables t ON t.name = e.TableName AND t.schema_id = SCHEMA_ID('dbo')
WHERE t.name IS NULL;

IF @missing > 0
BEGIN
    PRINT '';
    PRINT '[WARN] ' + CAST(@missing AS NVARCHAR) + ' table(s) missing. Run EF Core migrations first:';
    PRINT '  LUMOS_EF_PROVIDER=sqlserver dotnet ef database update --project src/Lumos.Persistence --startup-project src/Lumos.Cloud';
END
ELSE
BEGIN
    PRINT '';
    PRINT '[OK] All expected tables are present.';
END
GO

-- Verify ActionApprovals has Phase 06 columns
IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'ActionApprovals' AND COLUMN_NAME = 'RequesterSessionIdHash')
    PRINT '[OK] ActionApprovals.RequesterSessionIdHash column present (Phase 06).';
ELSE
    PRINT '[WARN] ActionApprovals.RequesterSessionIdHash column missing — Phase 06 migration not applied.';
GO

-- Verify ScheduledTasks has Phase 07 columns
IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'ScheduledTasks' AND COLUMN_NAME = 'ClaimedAtUtc')
    PRINT '[OK] ScheduledTasks.ClaimedAtUtc column present (Phase 07).';
ELSE
    PRINT '[WARN] ScheduledTasks.ClaimedAtUtc column missing — Phase 07 migration not applied.';
GO

IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'ScheduledTasks' AND COLUMN_NAME = 'SuspendedForReviewSince')
    PRINT '[OK] ScheduledTasks.SuspendedForReviewSince column present (Hardening).';
ELSE
    PRINT '[WARN] ScheduledTasks.SuspendedForReviewSince column missing — apply latest EF Core migrations.';
GO

-- Verify migrations have been applied (EF Core __EFMigrationsHistory table)
IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = '__EFMigrationsHistory')
BEGIN
    PRINT '[OK] EF migrations history table present.';
    SELECT MigrationId, ProductVersion FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
END
ELSE
    PRINT '[WARN] EF migrations history table missing — schema may have been created without migrations.';
GO

-- Verify lumos_app can query key tables (runs as the connected user)
BEGIN TRY
    SELECT TOP 1 1 FROM dbo.Conversations;
    PRINT '[OK] SELECT on Conversations: OK';
END TRY
BEGIN CATCH
    PRINT '[FAIL] SELECT on Conversations: ' + ERROR_MESSAGE();
END CATCH
GO

BEGIN TRY
    SELECT TOP 1 1 FROM dbo.ActionApprovals;
    PRINT '[OK] SELECT on ActionApprovals: OK';
END TRY
BEGIN CATCH
    PRINT '[FAIL] SELECT on ActionApprovals: ' + ERROR_MESSAGE();
END CATCH
GO

BEGIN TRY
    SELECT TOP 1 1 FROM dbo.ScheduledTasks;
    PRINT '[OK] SELECT on ScheduledTasks: OK';
END TRY
BEGIN CATCH
    PRINT '[FAIL] SELECT on ScheduledTasks: ' + ERROR_MESSAGE();
END CATCH
GO

PRINT '';
PRINT 'Verification complete.';
GO
