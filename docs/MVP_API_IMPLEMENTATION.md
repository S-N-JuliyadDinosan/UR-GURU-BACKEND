# MVP API implementation — remaining modules

Covers the tracker modules that were still "To Do" after Identity, Curriculum, Discovery, Classes and Demo Videos:
Live Classes, Payments, Resources, XACT (Source / Exams / Teacher), Notifications, Admin, Support Safety and Community.

All endpoints follow the existing conventions: minimal APIs under `src/URGuru.Api/<Feature>/`, one `URGuruDbContext`,
`no-store` caching, uniform 404 for resources the caller may not see, ProblemDetails errors, and audit/notification rows
written in the same `SaveChanges` as the change they describe. Shared helpers live in `Common/ApiCommon.cs`.

## Endpoint map (tracker ID → route)

| Module | Tracker IDs | File |
|---|---|---|
| Live Classes | MVP-06-001…007 | `LiveSessions/LiveSessionEndpoints.cs` |
| Payments | MVP-07-001…011 | `Payments/PaymentEndpoints.cs` |
| Finance admin | MVP-07-012/013, MVP-13-009/010/011 | `Payments/AdminFinanceEndpoints.cs` |
| Resources | MVP-08-001…004 | `Materials/MaterialEndpoints.cs` |
| XACT Source | MVP-09-001…004 | `Xact/XactCatalogEndpoints.cs` |
| XACT Exams | MVP-10-001…008 | `Xact/XactExamEndpoints.cs` |
| XACT Teacher | MVP-11-001…006 | `Xact/XactTeacherEndpoints.cs` |
| Notifications | MVP-12-001…003 | `Notifications/NotificationEndpoints.cs` |
| Admin | MVP-13-001…008, 012 | `Admin/AdminEndpoints.cs` |
| Support Safety | MVP-14-001…004 | `Support/SupportEndpoints.cs` |
| Community | MVP-15-001…006 | `Community/CommunityEndpoints.cs` |

MVP-13-001/002/003 (teacher review) delegate to the existing teacher-application workflow
(`TeacherPrecheckService`, `TeacherFinalReviewService`) instead of duplicating it.

Extra endpoints added for the admin frontend screens: `GET /api/v1/admin/{users,audit-logs,dashboard/summary,payments,refunds,payouts,community/reports}`,
`GET/POST /api/v1/admin/pricing-policies`, `GET /api/v1/admin/teachers/{id}/earnings`, `GET /api/v1/admin/demos/{id}/preview`,
`GET /api/v1/admin/support/cases/{id}`, `POST /api/v1/notifications/read-all`.

## Schema change (M017)

- `profiles.TeacherProfiles.IsPubliclyListed` (bit, default 1). This is the admin show/hide switch for approved teachers.
  Public class, discovery and demo queries now also require it.
- `xact.XactExams.OwnerStudentId` (nullable FK → StudentProfiles). This records who owns a student-generated practice or mock exam.

## Providers (ADR-002: vendors not procured)

| Port | Development | Other environments |
|---|---|---|
| `IPaymentGateway` | `SandboxPaymentGateway` (HMAC-signed webhooks) | `UnavailablePaymentGateway` → 503 |
| `ILiveVideoProvider` | `SandboxLiveVideoProvider` (signed join tokens/webhooks) | `UnavailableLiveVideoProvider` → 503 |
| `IXactQuestionSource` | `ExamMunnodiQuestionSource` if `ExamMunnodi:BaseUrl` is set, else `SandboxXactQuestionSource` | Exam Munnodi if configured, else `Unavailable…` → 503 |

Sandbox webhooks are authenticated with `X-Payment-Signature` / `X-Live-Signature` = lowercase hex HMAC-SHA256 of the raw
body using `SandboxProviders:PaymentWebhookSecret` / `LiveSigningSecret`. `MvpTestKit.SignedPaymentWebhook` shows how to sign one.
The Exam Munnodi HTTP routes are **provisional placeholders** until official API docs and content rights are confirmed.

## Business rules implemented (values configurable / to be confirmed)

- **Pricing**: admins create the hourly rate, commission % and max capacity via `POST /api/v1/admin/pricing-policies`.
  Orders snapshot the rate and billable hours; existing orders never change.
- **Seats**: a checkout creates a 15-minute hold (`Checkout:SeatHoldMinutes`). Capacity counts active enrollments plus
  unexpired holds, and the batch row version serialises concurrent holds. Capacity is capped at 20 and can never go below occupied seats.
- **Webhook**: idempotent per (provider, event id). It rejects amount or currency mismatches. A verified payment for an
  expired or full order is flagged in the audit log for a manual refund and does not create an enrollment.
- **Ledger**: double-entry and append-only. Payment: Dr GATEWAY_CLEARING / Cr TEACHER_PAYABLE + PLATFORM_COMMISSION.
  Refund reverses proportionally. Payout: Dr TEACHER_PAYABLE / Cr BANK.
- **Earnings**: become payout-eligible once the batch is Completed or past its end date. Completed hours are clamped to
  the scheduled session windows. Payouts cannot exceed the eligible unpaid balance.
- **Live**: joins open 15 minutes before the start and close 15 minutes after the end. Students can join only after the
  host has started the session.
- **XACT**: answer keys are fetched server-side only, for scoring and post-submit review. Difficulty is rejected because
  the source does not expose it. Autosave and submit allow 30 seconds of grace past the server deadline. An attempt past
  its deadline is finalised as TimedOut.
- **Resources**: PDF only (MVP), with a magic-byte check and 20 MB limit. Downloads use 2-minute signed URLs. Withdrawn
  is terminal, and its metadata is kept.
- **Community**: external links are blocked, posting is rate-limited, three distinct reporters auto-flag content, and
  admin hide/delete resolves the pending reports.
- **Safeguarding**: cases start at High priority and cannot be downgraded to Low. Every admin view of a case is audited.

## Admin Students & Parents/Guardians (M018)

`Admin/AdminStudentEndpoints.cs`, `Admin/GuardianEndpoints.cs`:

- `GET /api/v1/admin/students` (search name, email, code, school or subject; filter by status, grade, medium, stream,
  subject or guardian-linked; sort; paging), `/stats`, `/export.csv` (formula-injection safe, audited), `/{id}` (profile,
  subjects, guardians, enrollments, orders, refunds, support, XACT summary, decision history).
- `POST /api/v1/admin/students` creates the account **without a password** and emails a set-password link. The link
  proves the student owns the email, and admins never handle passwords. `POST /{id}/invitation` re-sends the link.
  `POST /{id}/password-reset` (reason 10–500 characters) emails a reset link and, by default, signs the student out
  everywhere. `PATCH /{id}` edits the profile and requires a reason, which goes into the audit trail.
- `profiles.StudentProfiles.StudentCode` gives readable IDs (`ST-0001`…). The DbContext assigns the code on save, with
  retries if two saves collide. The migration backfills codes for existing rows.
- Guardians: `profiles.GuardianContacts` and `profiles.ConsentRecords` (from the ERD). Name, phone and email are
  encrypted with ASP.NET Data Protection (purpose `guardian-contact-v1`). **Production must persist the Data
  Protection key ring** (shared storage plus key protection); otherwise stored contacts become unreadable after a
  redeploy. Unlinking is a soft delete, and consent evidence is kept.
- Suspend/reactivate (`PATCH /admin/users/{id}/status`) now requires a reason of 10–500 characters, matching the admin UI.

### Admin Tutors (M019)

`Admin/AdminTutorEndpoints.cs`:

- `GET /api/v1/admin/tutors` (search; filter by status `Active`, `Hidden`, `Suspended`, `PendingVerification`,
  `InvitationPending` or `Rejected`; medium; subject; sort; paging), plus `/stats`, `/export.csv`, `/{id}`. The detail
  includes the NIC masked to its last 4 digits, the NIC check result and duplicate flag, classes, active students,
  demos, earnings or payout balance, and the decision history.
- `POST /api/v1/admin/tutors` (**decision A: no pre-approval**). It creates a *pending* tutor with a pre-filled Draft
  application (identity, contact, medium, subjects) and emails a set-password link. The tutor must still upload the
  NIC and face images and submit; the existing pre-check, interview and final review steps then decide approval.
  `PATCH /{id}` requires a reason, and NIC and date of birth are locked once the tutor is verified. Also added:
  `POST /{id}/invitation` and `POST /{id}/password-reset`. Show/hide from public search reuses
  `PATCH /admin/teachers/{id}/publication`.
- `profiles.TeacherProfiles.TeacherCode` gives readable IDs (`TE-0001`…), assigned on save like student codes, with a
  migration backfill.
- `GET /api/v1/admin/catalog/subjects` lists active A/L subjects with their streams for admin forms.
  `/curriculum/subjects` returns nothing until syllabus versions are loaded.

Invitations and resets now email a link to the set-password page (`IdentityEmail:PasswordLinkBaseUrl`), with the raw
token included as a fallback.

## Admin operations, communication and settings (M021)

Migration `M021_AdminOperations` adds columns only, plus four new tables: `classes.TrialBookings`,
`notifications.Announcements`, `notifications.TutorMessages` and `notifications.PlatformSettings`. Status values are
stored as text, so the new `RefundStatus.InformationRequested` needs no data change.

`Admin/AdminOperationsEndpoints.cs` (all under `/api/v1/admin`, AdminOnly, reasons 10–500 characters unless noted):

| Area | Routes | Rules |
|---|---|---|
| Live classes | `GET /live-sessions` (+`/stats`), `POST /live-sessions/{id}/cancel`, `/flag`, `/clear-flag` | Status filter: Upcoming, Today, Live, Completed, Cancelled or Flagged. Cancel works on Scheduled sessions only and notifies students, the tutor and any free-trial bookings (which are cancelled). A flag is an internal marker. |
| Enrollments | `GET /enrollments` (+`/stats`), `POST /enrollments/{id}/hold`, `/release` | A hold (`OnHoldAtUtc`) removes the enrollment from `EntitledEnrollments`, so live classes, materials and XACT access are paused. The student is notified on hold and on release. |
| Payments | `POST /payments/{id}/flag`, `/clear-flag`, `/reconcile` | Reconcile applies only to Completed or Refunded payments that are not flagged. The list accepts `status=Flagged` or `Unreconciled`. |
| Refunds | `POST /refunds/{id}/request-information` {message 10–400}; student: `POST /api/v1/refunds/{id}/information` {response 10–500} | Requested → InformationRequested → Requested. An admin can still decide while the refund is waiting. |
| Content | `POST /community/reports/{id}/escalate` {reason, safeguarding} | Creates an Escalated support case (Complaint High, or Safeguarding Critical), assigned to the admin, once per report. |
| Guardians | `POST /guardians/{id}/suspend`, `/reactivate` | The contact stays on record but is marked "do not contact". |
| Courses | `POST /classes/{id}/request-changes` {reason 10–1000} | Notifies the tutor and is shown in the class detail. It is cleared when the class is published. |
| Tutors | `POST /tutors/{id}/close` | Permanent. It is blocked while Scheduled or Ongoing batches have entitled students. It archives classes, cancels Draft and Scheduled batches, hides the profile, deactivates the user and revokes sessions. A closed tutor cannot be reactivated. The tutor list gets status `Closed`. |

`Admin/AdminCommunicationEndpoints.cs`:

- **Announcements:** `GET/POST /admin/announcements`, `PATCH /{id}` (drafts only), `POST /{id}/publish` (in-app
  notification to active users in the audience: All, Students or Tutors) and `POST /{id}/archive`. Users read them
  with `GET /api/v1/announcements`.
- **Tutor messages:** one thread per tutor. Admins use `GET /admin/tutor-messages` (+`/stats`, `status=Unread`) and
  `GET/POST /admin/tutor-messages/{tutorId}`. Tutors use `GET/POST /api/v1/teacher/messages`. Opening a thread marks
  the other side's messages as read, and new messages notify the recipient.
- **Staff and roles:** `GET /admin/staff` (+`/stats`), `POST /admin/staff` (invite with Admin and/or HR),
  `PUT /admin/staff/{userId}/roles` (signs the person out; an admin cannot drop their own Admin role, and the last
  active admin is protected) and `GET /admin/roles`.
- **Settings:** `GET/PUT /admin/settings` (free trials per student 0–5, default 1; default language; maintenance
  notice up to 500 characters) and anonymous `GET /api/v1/platform/notice`.
- **Reports:** `GET /admin/reports/summary?days=1..366` returns revenue, refunds, enrollments, new students, sessions,
  attendance rate, trials, support cases, payouts, a daily series and the top classes.
- **Assessments (tutor XACT papers):** `GET /admin/assessments` (+`/stats`, `/{id}` with questions) and
  `POST /{id}/status`, which takes `Draft` (request corrections), `Archived` (withdraw; closes open assignments) or
  `Published`. Tutors can only assign Published papers.
- **Free trials:** students use `POST /api/v1/trials`, `GET /api/v1/trials/me` and `POST /{id}/cancel`. Admins use
  `GET /admin/trials` (+`/stats`), `POST /admin/trials` (confirmed immediately) and `PATCH /admin/trials/{id}`
  (Confirmed, Completed or Cancelled; a cancel needs a reason). The rules: one upcoming Scheduled session of a
  published class, the student is not already enrolled, the per-student allowance from settings, and at most 5 trial
  seats per session. A Confirmed trial lets the student join that one session. The background jobs cancel trials
  still unconfirmed when the session starts and complete confirmed trials when the session ends. Confirmed trial
  students also get the live-class reminder.

Materials now accept **PowerPoint (.pptx)** as well as PDF. A .pptx must be an OOXML package containing
`ppt/presentation.xml`; macro-enabled packages (with `vbaProject.bin`) are rejected.

## Not implemented / needs decisions

- Real gateway (PayHere?) signature scheme, live provider and Exam Munnodi API contracts.
- Background jobs (expiry, reminders, email retries, batch dates, trials) run inside the API every 5 minutes; move
  them to `URGuru.Worker` for multi-instance deployments.
- AI & Learning Quality screen: no backend (scope not defined).
