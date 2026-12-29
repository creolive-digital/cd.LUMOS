-- LUMOS SQL Server 2025 — runtime permissions (least privilege)
-- Run as a sysadmin after create-login.sql and after EF Core migrations have
-- created the schema (dotnet ef database update or the app's auto-migrate on startup).
--
-- The lumos_app account gets SELECT/INSERT/UPDATE/DELETE on all LUMOS tables
-- and EXECUTE on any stored procedures. No schema-alter or DROP is granted.
--
-- Usage:
--   sqlcmd -S 127.0.0.1,1433 -U sa -P <password> -d LUMOS -i runtime-permissions.sql

USE [LUMOS];
GO

-- Create a minimal application role if it does not exist.
IF NOT EXISTS (SELECT name FROM sys.database_principals WHERE name = N'lumos_runtime_role' AND type = 'R')
BEGIN
    CREATE ROLE [lumos_runtime_role];
    PRINT 'Role lumos_runtime_role created.';
END
GO

-- Grant DML on all user tables via schema grant (applies to current and future tables
-- because EF Core owns the dbo schema; revoke schema-alter separately).
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO [lumos_runtime_role];
PRINT 'Granted SELECT/INSERT/UPDATE/DELETE on schema dbo.';
GO

-- Allow EF Core to query schema metadata (required for CanConnectAsync and migrations check).
GRANT VIEW DEFINITION TO [lumos_runtime_role];
GO

-- Add the application user to the runtime role.
ALTER ROLE [lumos_runtime_role] ADD MEMBER [lumos_app];
PRINT 'Added lumos_app to lumos_runtime_role.';
GO

-- Explicitly deny dangerous operations.
-- Note: DENY CONTROL is omitted — CONTROL implies CONNECT in SQL Server's permission
-- hierarchy, so DENY CONTROL would override GRANT CONNECT and block the login entirely.
-- Not granting CONTROL in the first place is sufficient; there is no need to DENY it.
DENY ALTER TO [lumos_app];
DENY CREATE TABLE TO [lumos_app];
DENY CREATE VIEW TO [lumos_app];
DENY CREATE PROCEDURE TO [lumos_app];
DENY BACKUP DATABASE TO [lumos_app];
DENY BACKUP LOG TO [lumos_app];
GO

PRINT 'Runtime permissions applied. Run verify-schema.sql to confirm.';
GO
