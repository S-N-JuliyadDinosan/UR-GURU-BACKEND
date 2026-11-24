# Curriculum implementation — MVP-02

Uses existing Catalog entities and coordinated SQL Server context. No schema changes, migrations, production data changes or invented curriculum content. Controlled Second Brain baselines remain unchanged; their DTO/status definitions are drafts. This document describes the implemented contract for review.

## Endpoints

All routes require a valid active JWT session. Read routes allow any authenticated role. The academic update additionally requires StudentOnly.

| Method / route | Required input | Success |
| --- | --- | --- |
| GET /api/v1/curriculum/streams | None | 200, active BIO/MATHS streams |
| GET /api/v1/curriculum/subjects | Query: streamId, grade, medium | 200, eligible subjects |
| GET /api/v1/curriculum/syllabuses | Query: subjectId | 200, available versions, newest effective year first |
| GET /api/v1/curriculum/topics | Query: subjectId, syllabusVersionId | 200, topics ordered by unit, orderIndex, ID |
| PUT /api/v1/students/me/academic-profile | JSON below | 200, persisted academic profile |

List responses are arrays of explicit DTOs, not EF entities. Malformed/missing filters return 400. Unsupported/missing/inactive reference resources on read routes return 404. Valid empty lists return 200 with `[]`. Topic lookup validates that the syllabus belongs to the supplied subject. Historical syllabus versions can be read explicitly.

Subjects must belong to an active BIO/MATHS stream, be active and have a current syllabus. Grade is limited to 12/13 and medium to Tamil/Sinhala/English. No academic-year or grade/medium-specific syllabus mapping exists in the current model: those values are validated, not used to invent subject-level availability restrictions. UG-RULE-003/004's richer year-specific eligibility/history requires a separately reviewed model extension. StudentSubject currently records current selection, not academic-year history.

The existing seed provides streams, subjects and stream mappings, but no real syllabus versions/topics. Empty eligible-subject results are expected until reviewed curriculum data is loaded through a separately authorized data-management/import process. No fake syllabus content is seeded by this implementation.

## Academic profile replacement

```json
{
  "grade": 12,
  "medium": "Tamil",
  "streamId": "44444444-4444-4444-4444-444444444444",
  "subjectIds": ["66666666-6666-6666-6666-666666666661"]
}
```

This example requires an active current syllabus for the seeded Biology subject. Call subjects first and choose returned IDs. This is PUT, not PATCH: all four fields are required. Unknown properties, null/empty/duplicate subject lists, empty GUIDs, unsupported grades/mediums, inactive streams and ineligible subjects return 400. At least one subject is required; IsMandatory is returned as metadata and does not override the explicit MVP at-least-one selection rule.

Ownership comes exclusively from JWT `sub`. Missing student profile returns 404; teachers/admins without Student role receive 403. The endpoint updates only grade, medium, stream and StudentSubject rows; school/district, roles and account state remain untouched. It never creates paid enrollments, payments or entitlements. Successful responses contain grade, medium, streamId, sorted subjectIds and updatedAtUtc with no-store/no-cache headers.

Validation completes before mutation. Retained subject rows retain their identifiers/timestamps. Identical retries preserve UpdatedAtUtc and create no duplicates. SQL Server uses a serializable transaction plus an update lock on the student's profile to serialize concurrent replacements through this endpoint.

As a conservative integration rule consistent with the existing profile endpoint, active class enrollments block changed academic selections with 409; identical retries are allowed. The existing profile PATCH now directs curriculum changes through this endpoint once subject selections exist. School/district edits are unaffected. This guard is an implementation decision for review, not a claim of stakeholder approval. Future enrollment writers must coordinate the same transaction/locking protocol; this implementation does not claim race protection for unimplemented or external writers.

## Swagger checks

Log in, Authorize with the accessToken, then call:

1. GET streams.
2. GET subjects with a returned stream ID, grade=12, medium=Tamil.
3. GET syllabuses using a returned subject ID.
4. GET topics using a returned subject ID and matching syllabus ID.
5. PUT academic-profile using one or more eligible subject IDs.
6. GET /api/v1/users/me to observe the updated grade/medium/stream.

The existing users/me DTO does not include selected subject IDs; the PUT response includes the saved set. No additional read endpoint or users/me contract change is introduced.

## Verification

`CurriculumTests` cover authentication, filter validation, current-syllabus eligibility, ordering, cross-subject syllabus mismatch, academic ownership/role restrictions, strict request fields, invalid-request atomicity, active-enrollment conflict, idempotency, replacement, profile integration and OpenAPI security. The opt-in SQL case applies existing migrations in its own generated `URGuru_CurriculumTests_<guid>` database, exercises concurrent retries/replacement and removes only that database.

Set `URGURU_TEST_SQLSERVER` to a SQL Server connection with permission to create/delete a disposable database. Run `dotnet build URGuru.sln` and `dotnet test URGuru.sln`. Without that variable the SQL cases are explicitly skipped. InMemory tests alone do not prove SQL locking behavior.

Local verification on 2026-11-24: solution build succeeded with 0 errors and one pre-existing TeacherProfileEndpoints WithOpenApi deprecation warning. Full suite: 11 unit tests and 123 integration tests passed, with 0 failures/skips. Both isolated SQL Server tests ran, including concurrent academic-profile retries. No background API process was started, no development data was reset and no Git commit/push/branch switch was performed.
