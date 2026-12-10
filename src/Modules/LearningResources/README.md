# LearningResources module

**Database schema:** `resources`
**Responsibility:** Private class and batch learning materials.

The existing LearningMaterial entity and EF configuration are used by Resources HTTP endpoints in `src/URGuru.Api/Resources/ResourceEndpoints.cs`, registered by the API composition root. The modular monolith uses its existing coordinated URGuruDbContext; this change adds no separate DbContext or migration.

Implemented: approved owning teacher PDF upload (20 MiB maximum), entitled student/owner material listing, user-bound five-minute download links with access revalidation, and idempotent archive/withdrawal preserving metadata. Files remain private. Local storage is available in Development; non-Development fails closed until a production storage provider is configured. PDF signature checking does not replace malware scanning.

See `docs/Resources/RESOURCES-API.md` for the proposed request/response contract, access rules, deployment limitations and test command. Contract/product approval remains pending.
