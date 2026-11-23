# Development migration guide

The API development connection string targets `(local)\SQLEXPRESS` / `URGuru_Development` with Windows Authentication. `TrustServerCertificate=True` is local-development configuration only. The database has been migrated and verified; do not use `EnsureCreated()`.

To apply pending development migrations from PowerShell at the repository root:

```powershell
./scripts/Apply-DevelopmentMigrations.ps1
```

To run the API:

```powershell
dotnet run --project src/URGuru.Api/URGuru.Api.csproj
```

In SSMS, connect to `(local)\SQLEXPRESS` with Windows Authentication. Expand `Databases > URGuru_Development > Tables` and refresh. Tables are grouped under module SQL schemas. There are 71 ERD tables plus seven support tables for local auth and verification, for 78 business tables total. The 15 `__EFMigrationsHistory` tables are infrastructure tables and are excluded.

To add a module migration, first update the owning entity and Fluent API configuration, then run (example):

```powershell
dotnet tool restore
dotnet tool run dotnet-ef migrations add ChangeName --context IdentityDbContext --project src/Modules/Identity/URGuru.Modules.Identity.csproj --startup-project src/URGuru.Api/URGuru.Api.csproj --output-dir Infrastructure/Persistence/Migrations
```

Add cross-module FK changes to the API's `CrossModuleDbContext` migration only after both owning module migrations exist. Review the generated idempotent SQL script before updating a nonempty database. Do not drop or recreate the database to apply future changes.

Verified on 2026-11-21: 78 business tables, 15 migration-history tables, and seeded Admin, Student, Teacher roles in `URGuru_Development`. The original 71 ERD tables have 703 columns, 71 PKs, 133 FKs, and 25 non-PK unique indexes. The remaining visual-audit limitation is recorded in `SCHEMA_DECISIONS.md`.
