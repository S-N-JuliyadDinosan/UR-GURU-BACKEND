# Database source and status

The current business source is `UR_GURU_Full_Corrected_BRD_v6.2.2.pdf`. The proposed v1.2 diagram is `UR_GURU_ERD_v1.2_High_Resolution.png`; the reconciled, machine-readable model is `UR_GURU_Complete_ERD_v1.2_Reconciled.dbml`. See `SCHEMA_DECISIONS.md` for assumptions and the remaining visual audit.

Fourteen module DbContexts and a cross-module integration context have EF Core migrations. The local `URGuru_Development` database has already been migrated; do not use `EnsureCreated` or recreate it to solve a startup problem. Follow `MIGRATION_GUIDE.md` for later schema changes.

## Open BRD discrepancy

BRD v6.2.2 replaces scheduled live trials with optional prerecorded demos. It explicitly removes `ClassOffering.TrialAvailable` and `ClassBatch.TrialCapacity`. Both columns still exist in the reconciled DBML, the Classes EF model and its initial migration. `PRO-020` and `PRO-021` also expose the trial fields. This is a schema and API contract correction, not a startup blocker. Before dropping columns from an existing database, inspect any stored values and create a reviewed follow-up migration. The BRD also leaves schema sign-off and some business constraints open.
