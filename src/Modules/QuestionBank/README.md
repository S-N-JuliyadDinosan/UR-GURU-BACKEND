# QuestionBank module — R2

**Database schema (proposal):** `questionbank`  
**Responsibility:** Question concepts, translations, options, answer-key versioning

All internal layers are placeholders; there are no DB contexts, migrations, real API endpoints or business rules yet. `AddQuestionBankModule` registers only identifying metadata so the composition root can verify all modules load.

When implementing: place business invariants in Domain, application orchestration in Application, HTTP handlers in Api, EF Core repositories/migrations in Infrastructure, and public cross-module abstractions in Contracts. **Never directly query another module's DbContext**. Reconcile table names with `docs/Database/UR_GURU_Complete_ERD_v1.1.dbml` and the approved ERD before migrations.
