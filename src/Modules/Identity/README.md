# Identity module — R0

**Database schema (proposal):** `identity`  
**Responsibility:** Login, credentials, roles and sessions

The coordinated `URGuruDbContext` owns the Identity tables. The API host implements provisional `/api/v1/auth` HTTP contracts in `src/URGuru.Api/Identity`, including registration, email confirmation, login, refresh, logout and password recovery. `AddIdentityModule` still registers module metadata. Email delivery requires a configured `IEmailNotificationSender`; the default implementation fails closed with HTTP 503. See `docs/Identity/authentication-status.md` for verification and blockers.

When implementing: place business invariants in Domain, application orchestration in Application, HTTP handlers in Api, EF Core repositories/migrations in Infrastructure, and public cross-module abstractions in Contracts. **Never directly query another module's DbContext**. Reconcile table names with `docs/Database/UR_GURU_Complete_ERD_v1.1.dbml` and the approved ERD before migrations.
