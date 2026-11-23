# Module ownership

One physical SQL Server database with one logical schema per module is intended. These ownership choices are implemented in module-owned DbContexts and SQL schemas. The source-reconciliation limit is recorded in `SCHEMA_DECISIONS.md`.

| Module / SQL schema | Tables | Ownership note |
|---|---:|---|
| Identity / `identity` | 3 | Business data owned by this module. |
| Profiles / `profiles` | 7 | StudentSubject belongs with StudentProfile, though it references Subject. |
| Catalog / `catalog` | 6 | Business data owned by this module. |
| Classes / `classes` | 7 | DemoVideo belongs with ClassOffering, though it references MediaAsset and UserAccount. |
| LiveSessions / `livesessions` | 1 | Business data owned by this module. |
| LearningResources / `learningresources` | 2 | Business data owned by this module. |
| QuestionBank / `questionbank` | 9 | Business data owned by this module. |
| Assessment / `assessment` | 12 | Business data owned by this module. |
| Media / `media` | 2 | Business data owned by this module. |
| Commerce / `commerce` | 12 | Business data owned by this module. |
| Payouts / `payouts` | 3 | Business data owned by this module. |
| Notifications / `notifications` | 3 | OutboxMessage is a notification/operations delivery concern. |
| Safeguarding / `safeguarding` | 3 | ConsentRecord is owned with safety and privacy records. |
| AuditReporting / `auditreporting` | 1 | Business data owned by this module. |
