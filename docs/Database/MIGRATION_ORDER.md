# Migration order

Run `scripts/Apply-DevelopmentMigrations.ps1`. It verifies that `URGuru_Development` exists, checks for unexpected existing tables, restores and builds the solution, then applies these idempotent EF Core migrations:

1. Identity
2. Catalog
3. Profiles
4. Safeguarding
5. Classes
6. LiveSessions
7. LearningResources
8. Media
9. QuestionBank
10. Assessment
11. Commerce
12. Payouts
13. Notifications
14. AuditReporting
15. CrossModuleDbContext: 71 cross-module FK constraints, after all referenced tables exist

Each module has a separate `__EFMigrationsHistory` table in its SQL schema. The final migration uses the `integration` schema for its history. Rerunning the script applies only pending migrations.
