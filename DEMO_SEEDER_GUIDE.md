# UR-GURU Complete Demo Data Seeder Guide

## 1. Implementation Overview

The UR-GURU Demo Seeder replaces the legacy `TeacherDevSeeder.cs` and `StudentDevSeeder.cs` utilities with a modular, deterministic, idempotent demo seeding pipeline located in `src/URGuru.Api/DemoSeeders/`.

It populates realistic Sri Lankan GCE Advanced Level data (Grades 12 and 13, Biological Science & Physical Science streams, Tamil/Sinhala/English mediums) across all implemented UR-GURU modules without modifying business logic, frontend code, API contracts, or database migrations.

**Safety Guarantees:**
- Executes strictly in `Development` (`Production` and `Staging` are rejected immediately).
- Requires explicit CLI invocation (never auto-runs on HTTP startup).
- Generates deterministic RFC 4122 GUIDs via `DemoSeedConstants.GuidFor(...)` and records an ownership manifest (`DemoSeederManifest` in `audit.AuditLogs`).
- Never triggers real payment gateways, SMTP emails, SMS, OTPs, or LiveKit rooms (`AllowExternalServices = false`).
- `reset-demo` requires `--confirm` (or `--yes`), rejects unsafe/production databases, verifies manifest ownership, and removes **only** demo-owned records and synthetic local files.

---

## 2. Seeder Architecture (`src/URGuru.Api/DemoSeeders/`)

| File | Responsibility |
|---|---|
| `DemoSeedOptions.cs` | Configuration binding (`"DemoSeeder"`), target counts, passwords, and safety flags. |
| `DemoSeedConstants.cs` | Deterministic SHA-256 GUID factory, Sri Lankan A/L master IDs, personas, and valid local PDF/MP4/PNG byte builders. |
| `DemoSeedContext.cs` | Execution context tracking cross-module entities, manifest IDs, storage keys, warnings, and counters. |
| `AdminDemoSeeder.cs` | Validates master catalog, seeds 2 Admin accounts, `SyllabusVersion` + `Topic` rows, and single active `PricingPolicy`. |
| `TeacherDemoSeeder.cs` | Seeds 10 Sri Lankan teachers across `Approved`, `Submitted`, `InterviewScheduled`, and `Rejected` stages with onboarding reviews and PNG verification documents. |
| `StudentDemoSeeder.cs` | Seeds 50 Sri Lankan students across Grades 12/13, `BIO`/`MATHS`, Tamil/Sinhala/English, 12 districts, schools, and `StudentSubjects`. |
| `ClassDemoSeeder.cs` | Seeds 20 `ClassOfferings`, `ClassSubjects`, and 10 `DemoVideos` (local MP4 files via `IPrivateStorageProvider`). |
| `BatchDemoSeeder.cs` | Seeds 30 `ClassBatches` (`Ongoing`, `Scheduled`, `Completed`, `Cancelled`, `Draft`) and `"Asia/Colombo"` `BatchSchedules`. |
| `PaymentDemoSeeder.cs` | Seeds `Orders`, `Payments`, `PaymentEvents`, and `BatchSeatReservations` in LKR without hitting PayHere. |
| `EnrollmentDemoSeeder.cs` | Seeds 100 `Enrollments` (`Active`, `Completed`, `Pending`, `Cancelled`, `Refunded`) respecting batch capacity (`<= 20`) and unique student-batch rules. |
| `RefundDemoSeeder.cs` | Seeds 5 `Refunds` (`Processed`, `Approved`, `Requested`, `Rejected`) and updates order/payment/enrollment state consistently. |
| `EarningsDemoSeeder.cs` | Calculates `TeacherEarnings` and balanced double-entry `FinancialLedgerEntries` (`CASH_CLEARING`, `TUITION_GMV_LIABILITY`, `PLATFORM_COMMISSION_REVENUE`, `TEACHER_EARNINGS_PAYABLE`, `REFUND_PAYABLE`). |
| `PayoutDemoSeeder.cs` | Seeds 10 `TeacherPayouts` (`Processed`, `Approved`, `Draft`, `Cancelled`) strictly within each teacher's unheld eligible earnings. |
| `LiveSessionDemoSeeder.cs` | Seeds 50 relative-dated `LiveSessions` (`Completed`, `Active` today, `Scheduled` today/upcoming, `Cancelled`) and `LiveSessionChangeLogs`. |
| `AttendanceDemoSeeder.cs` | Seeds 200 `LiveAttendances` for enrolled students with realistic join/leave timestamps and natural absences. |
| `ResourceDemoSeeder.cs` | Seeds 30 `LearningMaterials` backed by valid `%PDF-` files saved in local `PrivateStorage`. |
| `XactDemoSeeder.cs` | Seeds approved `ExternalQuestionSource`, 20 5-year `XactPastPapers`, 300 MCQs (concepts/translations/answer keys), 15 `XactExams`, and 100 `XactAttempts` with consistent topic breakdowns. |
| `AssignmentDemoSeeder.cs` | Seeds 20 `XactAssignments` (`TeacherPaper` MCQs) and ~50 `XactAssignmentStudents` (completed + pending). |
| `NotificationDemoSeeder.cs` | Seeds 150 read and unread `Notifications` across Students, Teachers, and Admins referencing seeded entities. |
| `AuditDemoSeeder.cs` | Seeds 50 `AuditLogs`, `SupportCases` (`Safeguarding`), `ForumPosts`/`ForumComments`/`ForumReports` (`Community`), and the `DemoSeederManifest`. |
| `DemoDataSeeder.cs` | Dependency-ordered orchestrator (`SeedAllAsync`), partial runners, status inspection, and safe manifest-based `ResetDemoAsync`. |
| `DemoSeedCli.cs` | CLI command dispatcher wired into `Program.cs`. |

---

## 3. Required Configuration

### `appsettings.Development.json`
Holds `"DemoSeeder"` defaults (counts, safety flags, `DemoDatabaseName = "URGuru_Demo"`, `AllowExternalServices = false`). Existing `URGuru_Development` user-secrets and test suites remain untouched.

### Opt-In Demo Runtime Profile (`appsettings.Demo.json`)
Activated **only** in `Development` when `URGURU_DEMO_MODE=true`. Configures:
- Dedicated SQL Server database: `Server=localhost;Database=URGuru_Demo;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;`
- `"XactPolicy"` (enables `/api/v1/xact/exams` & scoring)
- `"CommercePolicy"` (`CommissionPolicyApproved: true`, `EarningsImmediatelyEligibleForPayout: true`, `RefundPolicyApproved: true`)

---

## 4. Dedicated Demo Database Setup (`URGuru_Demo`)

Run all commands from `UR-GURU-BACKEND\`:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:URGURU_DEMO_MODE = "true"

# 1. Create database (if needed) & apply EF Core migrations
dotnet ef database update --project src/URGuru.Api/URGuru.Api.csproj

# 2. Seed complete demo dataset
dotnet run --project src/URGuru.Api/URGuru.Api.csproj --no-launch-profile -- seed-demo

# 3. Verify counts & manifest
dotnet run --project src/URGuru.Api/URGuru.Api.csproj --no-launch-profile -- seed-demo-status

# 4. Start API server connected to URGuru_Demo
dotnet run --project src/URGuru.Api/URGuru.Api.csproj
```

---

## 5. CLI Commands Reference

| Command | Description |
|---|---|
| `dotnet run --project .\src\URGuru.Api -- seed-demo [--reset-passwords]` | Runs the complete dependency-ordered demo seeder. |
| `dotnet run --project .\src\URGuru.Api -- seed-teacher [--email <email>] [--name <fullName>] [--reset-password]` | Seeds/updates a single approved teacher with an active class batch. |
| `dotnet run --project .\src\URGuru.Api -- seed-student [--email <email>] [--name <fullName>] [--batch-id <guid>] [--reset-password]` | Seeds/updates a single student enrolled in an active batch. |
| `dotnet run --project .\src\URGuru.Api -- seed-xact [--reset-passwords]` | Seeds XACT past papers, MCQs, exams, attempts, and teacher assignments. |
| `dotnet run --project .\src\URGuru.Api -- seed-payments [--reset-passwords]` | Seeds orders, PayHere payments, enrollments, refunds, earnings, and payouts. |
| `dotnet run --project .\src\URGuru.Api -- seed-demo-status` | Reports total table counts vs. manifest-tracked demo counts. |
| `dotnet run --project .\src\URGuru.Api -- reset-demo --confirm` | Safely deletes only manifest-tracked demo records from `URGuru_Demo` and cleans local demo files. |

---

## 6. Demo Login Accounts

| Role / Persona | Email | Password | Portal Scenario |
|---|---|---|---|
| **Primary Admin** | `admin.demo@example.com` | `Admin@Demo123` | Full Admin dashboard, finance/ledger, teacher approvals, refunds, payouts, audit logs. |
| **Operations Admin** | `admin.ops@example.com` | `Admin@Demo123` | Secondary Admin reviewer account. |
| **Approved Teacher** | `teacher.demo@example.com` | `Teacher@Demo123` | Approved Biology/Chemistry lecturer (`Dr. Aravindan Sivagnanam`) with classes, batches, live sessions, resources, earnings & payouts. |
| **Pending Teacher** | `teacher.pending@example.com` | `Teacher@Demo123` | Pending applicant (`Dilani Perera`, `Submitted`) awaiting admin verification; blocked (`403`) from `ApprovedTeacher` actions. |
| **Active Student** | `student.demo@example.com` | `Student@Demo123` | Active Bio (Tamil, Gr 12) student with multiple enrollments, attendance, downloadable PDFs, payments, and assignments. |
| **New Student** | `student.new@example.com` | `Student@Demo123` | Newly onboarded Maths (Sinhala, Gr 12) student with 0 enrollments for marketplace discovery & checkout demo. |
| **XACT Student** | `student.xact@example.com` | `Student@Demo123` | High-performing Bio (English, Gr 13) student with completed XACT past papers, mock exams, and topic analytics. |

*(All other seeded teachers `*.demo@example.com` use `Teacher@Demo123`; seeded students `student04.demo@example.com`..`student50.demo@example.com` use `Student@Demo123`.)*

---

## 7. Target Seeded Record Counts

- **Admins:** 2 | **Teachers:** 10 | **Students:** 50
- **ClassOfferings:** 20 | **ClassBatches:** 30 | **DemoVideos:** 10
- **Enrollments:** 100 | **LiveSessions:** 50 | **LiveAttendances:** 200
- **LearningMaterials:** 30 | **XactAssignments:** 20 (~50 student assignment links)
- **Orders:** ~100 | **Payments:** 100 | **Refunds:** 5 | **TeacherEarnings:** 50 | **TeacherPayouts:** 10
- **XactPastPapers:** 20 | **XactMcqs:** 300 | **XactExams:** 15 | **XactAttempts:** 100
- **Notifications:** 150 | **AuditLogs:** 50 (plus SupportCases & Community ForumPosts/Comments)

---

## 8. Portal Demonstration Flows

### Student Portal Flow
1. Login as `student.new@example.com` (`Student@Demo123`) -> `GET /api/v1/students/me/enrollments` (empty) -> browse `GET /api/v1/teachers?subjectId=66666666-6666-6666-6666-666666666664&medium=Sinhala` -> view calculated LKR fee via `GET /api/v1/batches/{batchId}`.
2. Login as `student.demo@example.com` (`Student@Demo123`) -> inspect active & completed enrollments -> list batch sessions `GET /api/v1/batches/{batchId}/sessions` -> list & download class PDFs `GET /api/v1/classes/{classId}/materials` -> `GET /api/v1/materials/{materialId}/download` -> inspect payments, assignments, and unread notifications.

### Teacher Portal Flow
1. Login as `teacher.demo@example.com` (`Teacher@Demo123`) -> inspect `GET /api/v1/teacher/classes`, batch rosters, live session attendance, `GET /api/v1/teacher/me/earnings`, payouts, and `GET /api/v1/xact/teacher/papers`.
2. Login as `teacher.pending@example.com` -> verify `GET /api/v1/teachers/me/application` shows `"Submitted"` while `GET /api/v1/teacher/classes` returns `403 Forbidden`.

### Admin Portal Flow
1. Login as `admin.demo@example.com` (`Admin@Demo123`).
2. Inspect pending verification queue `GET /api/v1/admin/teachers/pending`, pending demo videos `GET /api/v1/admin/demos/pending`, refund requests `GET /api/v1/admin/refunds`, payouts `GET /api/v1/admin/payouts`, finance summary `GET /api/v1/admin/finance/summary`, balanced double-entry ledger `GET /api/v1/admin/finance/ledger` (`isBalanced: true`), support cases `GET /api/v1/admin/support/cases`, and `GET /api/v1/admin/audit-logs`.

### XACT Demonstration Flow
1. Login as `student.xact@example.com` (`Student@Demo123`).
2. Check availability `GET /api/v1/xact/availability`, view attempt history `GET /api/v1/xact/me/attempts`, and fetch scored topic breakdown `GET /api/v1/xact/attempts/{attemptId}/result` (`topicBreakdown` + explanations).

---

## 9. Demo Reset Instructions

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:URGURU_DEMO_MODE = "true"
dotnet run --project src/URGuru.Api/URGuru.Api.csproj --no-launch-profile -- reset-demo --confirm
```
To re-populate cleanly afterwards:
```powershell
dotnet run --project src/URGuru.Api/URGuru.Api.csproj --no-launch-profile -- seed-demo
```

---

## 10. Troubleshooting

- **`Refusing reset-demo on database '...'`:** `reset-demo` protects `URGuru_Development` and production/staging DBs by default. Ensure `URGURU_DEMO_MODE=true` is set so `URGuru_Demo` is targeted (or pass `--allow-current-db` explicitly on an isolated local dev DB).
- **`Missing required A/L catalogue subject IDs` / SQL connection failure:** Ensure SQL Server is running and `dotnet ef database update` has been applied to `URGuru_Demo`.
- **`XACT` creation returns `503` in Swagger:** Start the API with `$env:URGURU_DEMO_MODE = "true"` so `appsettings.Demo.json` loads `"XactPolicy"` and `"CommercePolicy"`.
- **Material download returns `404` / storage error:** Verify `App_Data/PrivateStorage` exists next to the built `URGuru.Api` output or re-run `seed-demo`.
