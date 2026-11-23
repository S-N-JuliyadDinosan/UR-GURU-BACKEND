# MVP entity inventory

The coordinated `URGuruDbContext` registers all 45 requested logical entities across Identity, Profiles, Catalog, Classes, Commerce, Payouts, Media, LearningResources, LiveSessions, QuestionBank, Assessment, Notifications, Community, Safeguarding, and AuditReporting. The Identity provider also creates its standard join and claims tables. Existing module entity types were reused; this continuation created no new entity type.

`ExternalQuestionId` is a bounded string, not a GUID. No local question authoring entity, student NIC entity, MFA entity, direct message entity, or automated payout entity is present.

This is an implementation inventory, not approval of the candidate physical schema in the Second Brain.
