# Support Safety MVP

All four routes require an active authenticated user. Admin routes additionally require the Admin role. Responses use `Cache-Control: no-store`. Existing safeguarding tables are reused; no schema migration is required.

| Method | Route | Contract |
| --- | --- | --- |
| POST | `/api/v1/support/cases` | `caseType`, `subject`, `description`; returns 201 |
| GET | `/api/v1/support/me/cases` | Owner-only paginated cases |
| GET | `/api/v1/admin/support/cases` | Admin queue with reporter, assignee and internal action history |
| PATCH | `/api/v1/admin/support/cases/{caseId}` | Optional `status`, `priority`, `assignedAdminId`; required `notes` |

Case types: HelpRequest, Complaint, Safeguarding. Priorities: Low, Medium, High, Critical. Statuses: Open, UnderReview, Escalated, Resolved, Closed. Enum input uses names (case insensitive), not numeric strings.

Submission trims subject and description, limited to 300 and 4000 characters. Safeguarding starts at High priority; other types start at Medium. Clients cannot supply reporter, initial status or initial priority.

Lists accept `page` (default 1), `pageSize` (default 20, maximum 100), and optional `status`, `caseType`, `priority`. Results contain `items`, `page`, `pageSize`, `totalCount`, `totalPages`. Own cases sort newest first; admin queue sorts highest priority first then oldest first. Internal actions and administrator identifiers are excluded from user responses.

Updates require a real change and notes of 1–2000 characters. Assignment requires an active Admin user. Null assignment leaves assignment unchanged. Resolve before closing; closed cases are immutable. Reopening a resolved case clears its resolution timestamp. Each update saves its action with actor, timestamp, status/priority transition and internal notes in the same SaveChanges transaction.

Validation returns 400, missing cases 404, invalid closed-case operations 409; authentication and role failures return 401/403. This implementation does not send external notifications or contact emergency services. Production simultaneous admin edits currently follow last-write-wins behavior.

Validation: `dotnet test tests/URGuru.IntegrationTests --filter FullyQualifiedName~SupportTests`.

Example submission:

```json
{"caseType":"Safeguarding","subject":"Concern about a class","description":"Private details for the support team."}
```

Example admin escalation:

```json
{"status":"Escalated","priority":"Critical","notes":"Escalated for administrator review."}
```

Verification uses the existing WebApplicationFactory test host and EF InMemory database. SQL Server verification requires `URGURU_TEST_SQLSERVER` and has not been performed for this module. Test processes require permission to communicate with their runner outside the restricted sandbox.

2026-11-30 verification: SupportTests and OpenApiEndpointTests passed (4 tests, 0 failures). The Support flow covers authenticated submission, default safeguarding priority, owner isolation, admin authorization, queue priority ordering, pagination/input validation, missing cases, escalation, resolution, closure and private audit history. The build succeeded with one existing WithOpenApi deprecation warning in TeacherProfileEndpoints.
