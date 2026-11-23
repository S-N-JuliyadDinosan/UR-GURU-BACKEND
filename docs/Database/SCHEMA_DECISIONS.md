# Schema decisions

- The v1.2 PNG is authoritative. The Draw.io conversion corrupts some names: `DemoVideo` becomes `UnknownTable`, and `OutboxMessage` becomes `OutboundMessage`. The implementation uses the PNG names.
- The v1.2 delta is `StudentSubject` (+7 columns, +2 FKs), optional `DemoVideo` (+11 columns, +3 FKs), removal of `TrialBooking` (-11 columns, -3 FKs), and removal of `Enrollment.TrialId` (-1 column, -1 FK). The v1.1 baseline has 70 tables, 697 columns, and 132 FKs; the reconciliation yields 71 tables, 703 columns, and 133 FKs.
- SQL `datetime` is used because the PNG labels these columns `DATETIME`; the older DBML used `datetime2`.
- Unspecified nullability is represented as nullable, except primary keys. All FK deletion behavior is `NO ACTION` to avoid cascading paths and preserve financial, assessment, and audit records. These are implementation decisions, not claims from the PNG.
- Each module owns one DbContext, one SQL schema, and one migrations-history table. The API integration context owns only the 71 cross-module FK constraints; it has no business tables.
- `StudentSubject` belongs to Profiles because it represents a student's selection. `DemoVideo` belongs to Classes because it is attached to a ClassOffering. Their cross-module references remain identifier properties in the domain model.
- The database was verified empty before migration. The 14 module migrations and final integration migration applied successfully on 2026-11-20. SQL Server reports 71 business tables, 703 business columns, 71 PKs, 133 FKs, 25 non-PK unique indexes, and 15 migration-history tables, each with one applied migration.
- **Remaining review:** the baseline columns inherited from v1.1 were not individually checked against every row in the v1.2 PNG. Matching totals and the visible deltas do not eliminate possible compensating differences. Perform a full image-to-DBML audit before treating this as a production schema.
