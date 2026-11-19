# UR GURU Backend — Modular Monolith Starter

**State:** Foundation scaffold — NOT a complete application, NOT production-ready.  
**Stack:** C# / ASP.NET Core on **.NET 10 LTS**, SQL Server / Azure SQL planned, EF Core 10, fourteen logical modules, optional worker.  
**Scope:** responsive-web Student/Teacher clients and separate Admin portal; Biology and Mathematics first; XACT is the MCQ/assessment feature.  
**Architecture source:** UR GURU BRD v6.2 + Technical Architecture v1.1 + proposed 70-table ERD v1.1 (review candidates, not signed-off migrations).

## First run

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Git.
2. Open terminal in this repository root.
3. Run:

```bash
dotnet restore URGuru.sln
dotnet build URGuru.sln --configuration Release
dotnet test URGuru.sln --configuration Release
dotnet run --project src/URGuru.Api
```

When the API is running, test `/health/live`. In the **Development** environment only, `/openapi/v1.json` and `/_dev/modules` are available. There are **no business endpoints** yet. The health check is a **process liveness check**, not a DB/provider readiness guarantee.

To run in explicit Development mode:

```bash
# PowerShell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src/URGuru.Api

# bash
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/URGuru.Api
```

## Why modular monolith?

There is **one API deployment** and multiple module projects compiled into that API. Each module has API, Application, Domain, Infrastructure and Contracts folders. External providers live behind interfaces/adapters. Modules must not directly access each other's tables or DbContexts. No module is a microservice.

| Module | Release | Planned SQL schema | Purpose |
|---|---|---|---|
| `Identity` | R0 | `identity` | Login, credentials, roles and sessions |
| `Profiles` | R0 | `profiles` | Student/teacher profiles, verification, guardians |
| `Catalog` | R0 | `catalog` | Streams, subjects, syllabus, topic and medium rules |
| `Classes` | R1 | `classes` | Teacher discovery, trials, batches, enrollments and attendance |
| `LiveSessions` | R1 | `livesessions` | Join permissions, meeting sessions and recording policy |
| `LearningResources` | R1 | `resources` | Class notes and versioned access-controlled materials |
| `QuestionBank` | R2 | `questionbank` | Question concepts, translations, options, answer-key versioning |
| `Assessment` | R2 | `assessment` | XACT mocks, attempts, scoring, paper assignment |
| `Media` | R2 | `media` | Uploads, explanation video review and playback |
| `Commerce` | R1 | `commerce` | Orders, verified payment, entitlements, refunds and ledger |
| `Payouts` | R1 | `payouts` | Teacher earnings and payout reconciliation |
| `Notifications` | R0 | `notifications` | Notification templates, deliveries and retries |
| `Safeguarding` | R0 | `safeguarding` | Consents, student safety reports and escalation |
| `AuditReporting` | R0 | `audit` | Privileged audit and operational reporting |

**A separate Worker executable is included only as a placeholder.** It does not dispatch events, handle payments, or process outbox messages yet. Do not use it for production tasks until outbox, retries, leases, deduplication, idempotency and monitoring are implemented.

## Dependencies and vendor decisions

Core NuGet versions are centrally pinned in `Directory.Packages.props` (do not add versions individually to csproj files).

| Package | Where | Why |
|---|---|---|
| `Microsoft.AspNetCore.OpenApi` | API | OpenAPI schema (Development only) |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | API | JWT validation infrastructure; issuer/audience **not configured** |
| `Microsoft.EntityFrameworkCore.SqlServer` | modules | Module-owned SQL Server DbContexts when implemented |
| `Microsoft.EntityFrameworkCore.Design` | API | Tooling for future EF migrations |
| `Microsoft.Extensions.Hosting` | Worker | Background hosted services |
| `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` | test project | Base unit tests |

Built into ASP.NET Core: DI, logging, options, basic health checks, ProblemDetails, authorization, CORS. **Not yet installed and not needed for scaffold:** PayHere/other gateway SDK, LiveKit/Agora, Redis, Azure client SDKs, external event bus, video transcoder, YARP, AI tools. Select these by approved ADR, then add package adapters as required.

## Configuration and security

- `appsettings.json` has **no secrets** and deliberately does not connect to a database.
- `Authentication:Authority` and `Authentication:Audience` must be supplied **before running outside Development**. These are for an approved external OIDC/JWT issuer, **not** a fake demo JWT key. Login endpoints and RBAC business policies are not yet built.
- Do not commit connection strings, gateway signatures, access tokens, teacher verification documents or student data.
- Use `dotnet user-secrets` for local secrets (or environment variables) and a managed secret store for production.
- CORS defaults to local Angular development origins, not `*`.
- The API intentionally **does not auto-migrate** a database. Approve ERD, schema ownership, migration plan and business keys first.
- All future operations require resource-level authorization, input validation, rate limits and relevant auditing, not merely JWT middleware.
- Do not enable payment callbacks, live join tokens, uploads or XACT scoring before controls are implemented.

## Start implementing

1. Confirm release order: Marketplace-first vs XACT-first (architecture gives R1 then R2 but prototype includes XACT).
2. Approve Bio/Maths subject mapping, medium availability and academic question-rights process.
3. Review the ERD under `docs/Database/` against the **team-approved** database table list. It is only a **proposal**.
4. For each module, define entities, `DbContext`, schema mapping and migrations in that module's `Infrastructure` folder. Keep domain classes independent of EF Core.
5. Implement typed routes, commands/queries, validators, tests and policy checks one slice at a time.
6. Add a transactional outbox + idempotent worker **before** money/entitlement workflows go live.
7. Approve provider/legal/finance decisions and measurable NFRs before production.

For more detail see `docs/DEVELOPMENT_GUIDE.md`, `docs/DEPENDENCY_MATRIX.md` and `docs/ADR/`.

## GitHub: push this to an empty PRIVATE repository

```bash
git init
git branch -M main
git add .
git commit -m "chore: bootstrap UR GURU modular monolith backend"
git remote add origin https://github.com/YOUR-USERNAME/YOUR-NEW-PRIVATE-REPO.git
git push -u origin main
```

Do not create a GitHub README/gitignore/license during remote creation if you want a clean first push. **Private is recommended** because architecture and proposed ERD disclose internal system design. Enable protected `main`, pull-request review and secret scanning after first push.
