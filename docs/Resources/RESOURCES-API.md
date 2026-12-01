# Resources API implementation contract

Implementation proposal for MVP-08-001 through MVP-08-004. Product/DTO review remains pending; this document does not assert stakeholder approval.

## Upload

`POST /api/v1/teacher/classes/{classId}/materials?title=Notes&fileName=notes.pdf&batchId={optionalBatchId}&description={optionalDescription}`

Bearer token of an approved owning teacher. Raw `application/pdf` request body (not multipart). Title required, 200 characters maximum; description optional, 1000 maximum; filename required, 255 maximum with no path separators or control characters and a .pdf extension. Maximum 20 MiB, enforced for both declared and streamed lengths via bounded streaming directly to storage (no full-file MemoryStream buffering). PDF header validation checks the initial byte signature, not malware scanning. Private object storage key is server-generated and never returned. Optional batch must belong to the class and must not be cancelled. Archived classes reject uploads.

Returns 201 MaterialDto: id, classId, batchId, title, description, fileName, fileSizeBytes, status, createdAtUtc. 400 invalid metadata/content; 401 unauthenticated; 403 wrong role; 404 inaccessible class/batch; 413 excessive upload; 415 unsupported media type; 503 storage unavailable. Storage is cleaned up when persistence, streaming or validation fails.

## List

`GET /api/v1/classes/{classId}/materials?skip=0&take=50`

Authenticated approved class owner or student with current active enrollment. Access starts/ends are enforced; cancelled batches do not grant access. Class-wide resources require enrollment in any eligible class batch. Batch-scoped resources require enrollment in that batch. Only active materials are returned, ordered by creation descending and ID. Maximum page size 100. Invalid paging returns 400; inaccessible classes return 404. Archived classes do not expose resources.

## Download

`GET /api/v1/materials/{materialId}/download`

Returns `{ url, expiresAtUtc }` after authorization. URL is relative, user-bound, protected by ASP.NET Data Protection, and expires in five minutes. Fetch it using the same Bearer authorization header. The internal file endpoint rechecks material status, class status, teacher approval or enrollment, batch scope and access times on every request. Download is an attachment with `application/pdf`, `nosniff`, and `Cache-Control: no-store`. A revoked entitlement or withdrawn resource invalidates previously issued links. Unauthorized/inaccessible or invalid links return 404; unauthenticated requests return 401.

## Withdraw/archive

`PATCH /api/v1/teacher/materials/{materialId}/status`

Body: `{ "status": "Archived" }` or `{ "status": "Withdrawn" }`. Approved class owner only. Returns 204 and preserves metadata and stored file. Concurrency-safe atomic transition using conditional `ExecuteUpdateAsync` on relational SQL Server (and synchronization lock in in-memory test host). Repeating the same state is idempotent (204); changing an existing terminal state returns 409 Conflict. Reactivation is not supported.

## Deployment and verification

Uses the existing LearningMaterials entity/table; no schema changes. Existing private storage registration supplies local files only in Development and fails closed elsewhere. A production private storage adapter and malware scanning remain deployment work. No public file URLs are exposed.

Integration coverage includes owner upload, PDF metadata/header validation, size limit, role/authentication checks, enrollment and batch scope, link expiry/tampering/user binding, withdrawal, refund revocation, truncated/empty body validation, storage cancellation cleanup, and concurrent status transitions. Run `dotnet test tests/URGuru.IntegrationTests/URGuru.IntegrationTests.csproj --filter FullyQualifiedName~ResourceTests`.

SQL Server follow-up, 2026-11-30: `SqlServerResourceTests` passed (1 passed, 0 failed, 0 skipped) against local SQL Server with Windows authentication. The test applied migrations to a generated disposable database, verified no pending migrations, and confirmed concurrent Archived/Withdrawn requests produce one 204 and one 409 with the winning terminal state persisted. The fixture deleted its test database afterward. `URGURU_TEST_SQLSERVER` was configured only for the test process; it is not persisted in application settings.
