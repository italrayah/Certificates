/*
    Certificates portal - step 1 of 2: create the database and give the portal's SQL login access.

    Run in SQL Server Management Studio on the database server, signed in as a sysadmin.
    Change the two values below first if needed. Safe to run more than once.
*/
DECLARE @DbName sysname = N'TrainingCertificates';   -- database name (must match the connection string)
DECLARE @Login  sysname = N'devsqluser';     -- existing SQL Server login the portal connects with

IF SUSER_ID(@Login) IS NULL
BEGIN
    RAISERROR(N'SQL login "%s" does not exist. Create it first (Security > Logins > New Login, SQL Server authentication), then run this script again.', 16, 1, @Login);
    RETURN;
END;

IF DB_ID(@DbName) IS NULL
BEGIN
    DECLARE @create nvarchar(max) = N'CREATE DATABASE ' + QUOTENAME(@DbName) + N';';
    EXEC (@create);
    PRINT N'Database ' + @DbName + N' created.';
END
ELSE
    PRINT N'Database ' + @DbName + N' already exists.';

-- The portal reads and writes data, and creates/updates its own tables when a new version is published
-- (read + write + DDL rights; it does not need db_owner).
DECLARE @grant nvarchar(max) = N'
USE ' + QUOTENAME(@DbName) + N';
IF DATABASE_PRINCIPAL_ID(N''' + REPLACE(@Login, '''', '''''') + N''') IS NULL
    CREATE USER ' + QUOTENAME(@Login) + N' FOR LOGIN ' + QUOTENAME(@Login) + N';
ALTER ROLE db_datareader ADD MEMBER ' + QUOTENAME(@Login) + N';
ALTER ROLE db_datawriter ADD MEMBER ' + QUOTENAME(@Login) + N';
ALTER ROLE db_ddladmin   ADD MEMBER ' + QUOTENAME(@Login) + N';';
EXEC (@grant);

PRINT N'Login ' + @Login + N' can now use ' + @DbName + N'. Next: run 02_CreateTables.sql.';
