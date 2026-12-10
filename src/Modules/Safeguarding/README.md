# Safeguarding module — R0

**Database schema (proposal):** `safeguarding`  
**Responsibility:** Consents, student safety reports and escalation

SupportCase and SupportCaseAction entities and EF configurations are implemented. The composition root's shared URGuruDbContext persists these tables. Four Support Safety MVP HTTP endpoints are implemented in `src/URGuru.Api/Support`, following the existing API service pattern. See `docs/Support-Safety.md` for contracts, privacy rules and validation. Consent workflows remain outside this implementation. `AddSafeguardingModule` registers identifying metadata.

When implementing: place business invariants in Domain, application orchestration in Application, HTTP handlers in Api, EF Core repositories/migrations in Infrastructure, and public cross-module abstractions in Contracts. **Never directly query another module's DbContext**. Reconcile table names with `docs/Database/UR_GURU_Complete_ERD_v1.1.dbml` and the approved ERD before migrations.
