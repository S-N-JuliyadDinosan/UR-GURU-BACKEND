# Catalog module — R0

**Database schema (proposal):** `catalog`  
**Responsibility:** Streams, subjects, syllabus, topic and medium rules

Catalog entities and mappings are owned here; the coordinated `URGuruDbContext` persists them. The API host implements the five MVP-02 curriculum endpoints in `src/URGuru.Api/Curriculum`, following the existing Identity/Profiles host pattern. `AddCatalogModule` registers module metadata. See `docs/Curriculum/implementation.md` for contracts, validation, SQL tests and model limitations.

When implementing: place business invariants in Domain, application orchestration in Application, HTTP handlers in Api, EF Core repositories/migrations in Infrastructure, and public cross-module abstractions in Contracts. **Never directly query another module's DbContext**. Reconcile table names with `docs/Database/UR_GURU_Complete_ERD_v1.1.dbml` and the approved ERD before migrations.
