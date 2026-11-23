# UR GURU Backend

UR GURU is a .NET 10 ASP.NET Core modular monolith with SQL Server persistence. The solution has one API, fourteen business modules, a placeholder worker, and a unit/API test project. The current business reference is the [BRD v6.2.2](docs/Database/UR_GURU_Full_Corrected_BRD_v6.2.2.pdf) and the proposed [ERD v1.2](docs/Database/UR_GURU_ERD_v1.2_High_Resolution.png). Both remain review candidates.

## Run locally

Open `URGuru.sln` in Visual Studio, set `URGuru.Api` as the startup project and select its `URGuru.Api` launch profile. Press F5; Swagger opens at `https://localhost:7080/swagger`. The [Visual Studio run guide](docs/VISUAL_STUDIO_RUN.md) covers SQL Server Express, migrations, HTTPS certificates and checks.

From a terminal:

```powershell
dotnet restore URGuru.sln
dotnet build URGuru.sln --configuration Release --no-restore
dotnet test URGuru.sln --configuration Release --no-build --no-restore
dotnet run --project src/URGuru.Api/URGuru.Api.csproj
```

The Development configuration connects to `(local)\SQLEXPRESS` / `URGuru_Development` using Windows Authentication. Migrations are explicit and are not applied at API startup. `/health/live` checks only the process; a database-backed endpoint such as `/api/v1/teachers/?page=1` checks SQL connectivity.

## Current implementation

- Fourteen module DbContexts and an integration context have migrations. The local development database contains the ERD tables plus support tables for local authentication and verification. See [database status](docs/Database/README.md).
- The API has local registration/login, sessions, MFA, student/teacher profile and verification, teacher discovery, private evidence, and administrative identity routes. See [API setup](docs/API/README.md) for route coverage and SMTP configuration.
- `IDE-011` and `IDE-012` phone verification await an SMS provider. Marketplace transactions, live sessions, XACT scoring, and worker dispatch are not implemented business flows. Entity tables alone do not provide those flows.
- The optional prerecorded demo in the BRD is represented in the schema, but the old trial fields remain in the Classes schema and discovery response. See the [open discrepancy](docs/Database/README.md#open-brd-discrepancy).

This is a development backend, not a production deployment. Review [deployment readiness](docs/SECURITY_NOT_PRODUCTION_READY.md) before using real student, teacher, or payment data.

## Architecture

The API composes Identity, Profiles, Catalog, Classes, LiveSessions, LearningResources, QuestionBank, Assessment, Media, Commerce, Payouts, Notifications, Safeguarding, and AuditReporting. Each module owns its SQL schema and DbContext. Cross-module foreign keys are applied by the integration migration. Modules should communicate through contracts and avoid direct cross-module writes. The worker is currently a placeholder.

See [development conventions](docs/DEVELOPMENT_GUIDE.md), [dependency decisions](docs/DEPENDENCY_MATRIX.md), and [architecture decisions](docs/ADR/ADR-001-modular-monolith.md).
