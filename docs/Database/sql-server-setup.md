# SQL Server development connection

Requested target: `.\\SQLEXPRESS`, database `URGuru_Development`, Windows authentication. `appsettings.Development.json` now overrides the base `localhost` connection with the requested instance. The user verified the target in SSMS with zero user tables. EF still could not read its migration history from this process. Do not create a new database.

The EF migration-list attempt failed to connect to SQL Server with Named Pipes error 40. No service, registry, firewall or network settings were changed. On the development machine, inspect manually:

```powershell
sqlcmd -S '.\\SQLEXPRESS' -E -d URGuru_Development -Q "SELECT DB_NAME(); SELECT name FROM sys.tables ORDER BY name; SELECT * FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;"
```

If the history table does not exist, query the database and tables separately. This command only reads data. Do not apply migrations until the results and review script have been checked.
