-- LUMOS SQL Server 2025 — schema verification
-- Run after EF Core migrations to confirm expected tables are present
-- and the lumos_app account has correct permissions.
--
-- Usage:
--   sqlcmd -S 127.0.0.1,1433 -U lumos_app -P <password> -d LUMOS -i verify-schema.sql

USE [LUMOS];
GO

PRINT '=== LUMOS Schema Verification ===';
PRINT '';

-- Expected tables (EF Core entity names)
DECLARE @expected TABLE (TableName NVARCHAR(128));
INSERT INTO @expected VALUES
    ('Conversations'),
    ('ConversationTurns'),
    ('MemoryEntries'),
    ('OwnerProfiles'),
    ('ActionApprovals'),
    ('ScheduledTasks'),
    ('Reminders'),
    ('CapabilityExecutions'),
    ('WorkflowDefinitions'),
    ('WorkflowExecutions'),
    ('WorkflowStepExecutions');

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
    PRINT '[WARN] ' + CAST(@missing AS NVARCHAR) + ' table(s) missing. Run EF Core migrations first.';
END
ELSE
BEGIN
    PRINT '';
    PRINT '[OK] All expected tables are present.';
END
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

PRINT '';
PRINT 'Verification complete.';
GO
