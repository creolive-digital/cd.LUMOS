-- LUMOS SQL Server 2025 — create application login and user
-- Run as a sysadmin after provision-database.sql.
-- Replace REPLACE_WITH_STRONG_PASSWORD with the actual password (never commit real passwords).
--
-- Usage:
--   sqlcmd -S 127.0.0.1,1433 -U sa -P <password> -i create-login.sql

USE master;
GO

-- Create a SQL Server login for the LUMOS application runtime.
-- Use Windows Authentication if running on the same host (preferred).
IF NOT EXISTS (SELECT name FROM sys.server_principals WHERE name = N'lumos_app')
BEGIN
    CREATE LOGIN [lumos_app]
        WITH PASSWORD = N'REPLACE_WITH_STRONG_PASSWORD',
             CHECK_EXPIRATION = ON,
             CHECK_POLICY = ON,
             DEFAULT_DATABASE = [LUMOS];
    PRINT 'Login lumos_app created.';
END
ELSE
BEGIN
    PRINT 'Login lumos_app already exists.';
END
GO

USE [LUMOS];
GO

-- Create the database user mapped to the login.
IF NOT EXISTS (SELECT name FROM sys.database_principals WHERE name = N'lumos_app')
BEGIN
    CREATE USER [lumos_app] FOR LOGIN [lumos_app];
    PRINT 'User lumos_app created in LUMOS database.';
END
ELSE
BEGIN
    PRINT 'User lumos_app already exists. Skipping creation.';
END
GO

-- Grant minimum permissions via dedicated role (see runtime-permissions.sql).
-- Do NOT use db_owner, db_datareader, or db_datawriter directly.
PRINT 'Run runtime-permissions.sql to assign object-level permissions.';
GO
