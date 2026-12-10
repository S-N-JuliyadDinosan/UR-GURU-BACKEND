# XACT Teacher MVP (Module 11)

All teacher routes require an active, approved teacher (`AuthorizationPolicies.ApprovedTeacher`). The student assignments route requires an active student (`AuthorizationPolicies.StudentOnly`). All responses set `Cache-Control: no-store` and `Pragma: no-cache`. Existing `xact` tables (`XactExams`, `XactExamQuestions`, `XactAssignments`, `XactAssignmentStudents`, `XactAttempts`, `ExternalQuestionSources`) are reused; no schema migration is required.

| API ID | Method | Route | Access | Summary |
| --- | --- | --- | --- | --- |
| `MVP-11-001` | `POST` | `/api/v1/xact/teacher/papers` | Approved Teacher | Create teacher MCQ paper (`ExamType = TeacherPaper`) using permitted external question references (`201 Created`). |
| `MVP-11-002` | `GET` | `/api/v1/xact/teacher/papers` | Approved Teacher | Paginated list of papers owned by the teacher (`subjectId`, `status`, `page`, `pageSize`). |
| `MVP-11-003` | `GET` | `/api/v1/xact/teacher/papers/{paperId}` | Approved Teacher (Owner) | Owner-only paper detail and ordered question references; never exposes answer keys or explanations. |
| `MVP-11-004` | `POST` | `/api/v1/xact/teacher/papers/{paperId}/assign` | Approved Teacher (Owner) | Assign a published paper to eligible actively enrolled students (by `batchId` and/or `studentIds`), preventing duplicates (`201 Created`). |
| `MVP-11-005` | `GET` | `/api/v1/xact/me/assignments` | Student | Paginated list of papers assigned to the authenticated student (`status`, `completed`, `page`, `pageSize`), linking to common `paperId` (`ExamId`) without leaking answer keys or pre-submit scores. |
| `MVP-11-006` | `GET` | `/api/v1/xact/teacher/assignments/{assignmentId}/results` | Approved Teacher (Owner) | Assignment results scoped strictly to assigned students, reading existing `XactAttempts` scoring data without recomputing scores. |

## Key Rules & Safeguards
- **Ownership & Isolation:** Non-owned papers, batches, and assignments return uniform `404 Not Found`. Students only see their own `XactAssignmentStudent` rows.
- **Subject Scope:** When a teacher has declared `TeacherApplicationSubjects`, authoring a paper for an unauthorized subject returns `403 Forbidden`.
- **Content Rights & Caching (`ReferenceOnly`):** Respects `ExternalQuestionSource.AllowedCachingPolicy`; supplying `permittedSnapshotReference` when the source enforces `ReferenceOnly` returns `400 Bad Request`. Answer keys and explanations are never included in paper or student assignment responses.
- **Recipient Eligibility:** Students must have an active, non-suspended account and an `Active` enrollment within its access window (`AccessStartsAtUtc <= now` and `AccessEndsAtUtc == null || AccessEndsAtUtc > now`) in a non-archived class / non-cancelled batch owned by the teacher.
- **Duplicates & Paper Reuse:** Duplicate question references or duplicate `studentIds` in a payload return `400 Bad Request`. Re-assigning a paper to students who already have an active uncompleted assignment for that paper returns `409 Conflict`. Once a prior assignment is completed/closed/cancelled, reusing the paper creates a new assignment without modifying historical results.

## Verification
- `dotnet test tests/URGuru.IntegrationTests/URGuru.IntegrationTests.csproj --no-restore --filter "FullyQualifiedName~XactTeacher|FullyQualifiedName~XactSource|FullyQualifiedName~OpenApiEndpointTests"` — **14 passed, 0 failed, 0 skipped** (5 `XactTeacherTests`, 5 `XactSourceTests`, 4 `OpenApiEndpointTests`).
- Note: Verification ran on EF InMemory via `WebApplicationFactory`; real SQL Server run (`URGURU_TEST_SQLSERVER`) and live Exam Munnodi HTTP integration remain pending external configuration.
