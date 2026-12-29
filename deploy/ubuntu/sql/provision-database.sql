-- LUMOS SQL Server 2025 — initial database provisioning
-- Run as a sysadmin (sa or equivalent) ONCE during first-time setup.
-- The application uses EF Core migrations; this script only creates the database
-- and sets server-level options. Run create-login.sql after this script.
--
-- Usage:
--   sqlcmd -S 127.0.0.1,1433 -U sa -P <password> -i provision-database.sql

USE master;
GO

-- Create the LUMOS database with appropriate settings.
-- Adjust MAXSIZE, FILEGROWTH as needed for your storage capacity.
IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = N'LUMOS')
BEGIN
    CREATE DATABASE [LUMOS]
    ON PRIMARY
    (
        NAME = N'LUMOS',
        FILENAME = N'/var/opt/mssql/data/LUMOS.mdf',
        SIZE = 256MB,
        MAXSIZE = 10GB,
        FILEGROWTH = 256MB
    )
    LOG ON
    (
        NAME = N'LUMOS_log',
        FILENAME = N'/var/opt/mssql/data/LUMOS_log.ldf',
        SIZE = 64MB,
        MAXSIZE = 2GB,
        FILEGROWTH = 64MB
    );
    PRINT 'Created database LUMOS.';
END
ELSE
BEGIN
    PRINT 'Database LUMOS already exists. Skipping creation.';
END
GO

-- Set recommended options.
ALTER DATABASE [LUMOS] SET RECOVERY FULL;
ALTER DATABASE [LUMOS] SET AUTO_SHRINK OFF;
ALTER DATABASE [LUMOS] SET AUTO_CREATE_STATISTICS ON;
ALTER DATABASE [LUMOS] SET AUTO_UPDATE_STATISTICS ON;
ALTER DATABASE [LUMOS] SET READ_COMMITTED_SNAPSHOT ON;  -- Enables RCSI; reduces blocking
ALTER DATABASE [LUMOS] SET ALLOW_SNAPSHOT_ISOLATION ON;
GO

PRINT 'Database options set. Run create-login.sql to provision the application account.';
GO
