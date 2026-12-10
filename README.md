# UR GURU — Backend Foundation

UR GURU is an online educational platform engineered as a modular monolith in ASP.NET Core (.NET 10) backed by Microsoft SQL Server.

## Architecture Decisions

- **Topology**: One deployable modular monolith backend (`URGuru.Api`), not 15 independent microservices.
- **Persistence**: ONE coordinated Microsoft SQL Server database (`URGuru_Development`), ONE EF Core `URGuruDbContext`, and ONE coordinated migration history.
- **Schema Isolation**: Module-specific tables are isolated into separate database schemas (`identity`, `profiles`, `catalog`, `community`, etc.).
- **Pricing Rule**: Platform-controlled hourly class pricing (rate × teaching hours). Teachers cannot customize rates.
- **Batch Capacity**: Group batch capacity is strictly capped at a maximum of 20 students.
- **Identity & Verification**:
  - Supports 3 roles: `Student`, `Teacher`, `Admin`.
  - NIC validation applies **ONLY to teachers**. Students are **NEVER** required to submit NIC.
  - Server-side RBAC and authorization policies (`StudentOnly`, `TeacherOnly`, `AdminOnly`, `ApprovedTeacher`, `ActiveUser`).
  - No MFA for MVP.
- **Financial Processing**: Manual teacher payouts and manual refund handling. No automatic bank transfers.
- **MCQ & Practice (XACT)**:
  - Consumes external **Exam Munnodi** APIs only.
  - UR GURU does not own Exam Munnodi source code and does not implement local question-bank authoring. Correct answers and explanations remain withheld prior to test submission.
- **Community**: Subject-based forums only. Direct student-to-student and teacher-student private messaging is strictly excluded.

---

## Module Inventory

| Module | Schema | Purpose & Scope |
| :--- | :--- | :--- |
| **BuildingBlocks** | Shared | Common contracts, `IClock`, persistence abstractions, security policies. |
| **Integrations** | External | External provider boundaries (`ExamMunnodi`, `IPaymentGateway`, `ILiveVideoProvider`, `IPrivateStorageProvider`). |
| **Identity** | `identity` | ASP.NET Core Identity users, roles, password hashes, lockout, and refresh sessions. |
| **Profiles** | `profiles` | Student profiles (Grade 12/13, mediums) and Teacher profiles with NIC & document review. |
| **Catalog** | `catalog` | Streams (Bio, Maths), Subjects, Syllabus versions, Topics, and Student subject enrollments. |
| **Classes** | `classes` | Class offerings, group batches (<=20 capacity), and enrollments. |
| **LiveSessions** | `livesessions` | Live video session lifecycle and attendance (no automatic recording). |
| **LearningResources** | `resources` | Protected lesson notes, PDFs, and slide assets. |
| **QuestionBank** | `questionbank` | Exam Munnodi external catalogue adapter. |
| **Assessment** | `assessment` | XACT practice, mock exams, student attempts, and scoring. |
| **Media** | `media` | Teacher demonstration videos and moderation. |
| **Commerce** | `commerce` | Fixed pricing checkout, payments, and manual refunds. |
| **Payouts** | `payouts` | Teacher earnings, commissions, and manual payouts. |
| **Notifications** | `notifications` | In-app notifications and scheduled class reminders. |
| **Safeguarding** | `safeguarding` | Child safety, complaints, and admin case escalation. |
| **AuditReporting** | `audit` | Administrative audit logging and sensitive activity tracking. |
| **Community** | `community` | Subject-based student discussion forums (no direct messaging). |

---

## Status Classification

- **IMPLEMENTED**:
  - Modular monolith solution structure with 15 modules, `URGuru.Api`, `URGuru.Worker`, `BuildingBlocks`, and `Integrations`.
  - Central Package Management (.NET 10 servicing `10.0.15`).
  - ASP.NET Core Identity integration with `URGuruDbContext`.
  - JWT Bearer authentication and policy-based authorization (`StudentOnly`, `TeacherOnly`, `AdminOnly`, `ApprovedTeacher`, `ActiveUser`).
  - Identity, Profiles, and Curriculum domain models and EF mappings.
  - Confirmed reference data seed (Roles: Student/Teacher/Admin, Streams: Biological Science/Physical Science, Subjects: Bio/Chem/Phys/Combined Maths).
  - Initial EF Core migration: `20261123012339_M001_IdentityAndCurriculum`.
  - Community module foundation registered in solution and DI.
  - Exam Munnodi client abstraction and typed HTTP client.
  - External provider interfaces (Payment, Video, Storage, Email).
  - Authentication registration/verification, JWT login/refresh/logout, password recovery/change and session revocation. See [authentication API](docs/Identity/auth-api.md), [Resend/local email setup](docs/Identity/email-setup.md), and [first-Admin setup & recovery](docs/Identity/admin-bootstrap-and-recovery.md).
  - Unit, authentication integration, loopback SMTP and opt-in real SQL Server tests.
  - GitHub Actions CI workflow covering `main` and `develop`.
- **FOUNDATION READY**:
  - `URGuruDbContext` migrations pipeline ready to apply to SQL Server upon local database instance availability.
  - Background worker host ready for hosted service handlers.
- **NOT IMPLEMENTED**:
  - Remaining business APIs across modules (authentication APIs are implemented; other features are developed separately).
- **BLOCKED**:
  - Exam Munnodi production endpoint credentials, question schema, and topic ID mapping (adapter ready).
  - Payment gateway and Live Video vendor selection/credentials. See [PayHere Sandbox & Commerce Policy setup](docs/Payments/payhere-sandbox-setup.md).

---

## Getting Started

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/) (version `10.0.404` or compatible)
- Microsoft SQL Server (LocalDB, Express, or SQL Server container)
- SQL Server Management Studio (SSMS)

### Build & Test

```powershell
# Restore tool manifest (installs local dotnet-ef)
dotnet tool restore

# Restore all projects
dotnet restore URGuru.sln

# Build entire solution
dotnet build URGuru.sln

# Run unit and integration tests
dotnet test URGuru.sln
```

### Running the API Host

```powershell
dotnet run --project src/URGuru.Api/URGuru.Api.csproj
```

Health check endpoint: `GET http://localhost:5000/health/live`
OpenAPI specification: `GET http://localhost:5000/openapi/v1.json` (Development only)

### Database Migrations

Generate new migrations:
```powershell
dotnet ef migrations add <MigrationName> --project src/URGuru.Api/URGuru.Api.csproj --startup-project src/URGuru.Api/URGuru.Api.csproj --output-dir Persistence/Migrations
```

Apply migrations to SQL Server (`URGuru_Development`):
```powershell
dotnet ef database update --project src/URGuru.Api/URGuru.Api.csproj --startup-project src/URGuru.Api/URGuru.Api.csproj
```

### Environment & Secrets

Never commit real credentials. Configure local secrets via `dotnet user-secrets`:
```powershell
cd src/URGuru.Api
dotnet user-secrets set "ConnectionStrings:SqlServer" "Server=localhost;Database=URGuru_Development;Trusted_Connection=True;TrustServerCertificate=True"
dotnet user-secrets set "Jwt:Key" "YOUR_STRONG_RANDOM_SECRET_KEY_HERE"
```
