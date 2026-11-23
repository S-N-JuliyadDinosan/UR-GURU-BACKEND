# Identity and authentication implementation status

## Implemented

- Provisional API routes: `POST /api/v1/auth/register/student`, `/register/teacher`, `/login`, `/refresh`, `/logout`, `/verify-contact`, `/resend-verification`, `/forgot-password`, `/reset-password`; `GET /api/v1/auth/me`.
- Student registration validates Grade 12/13, Tamil/Sinhala/English medium, and an active Bio/Maths stream. It does not request student NIC. Teacher registration requires a NIC value and creates a pending teacher profile; the value is not treated as government verification.
- New accounts must confirm email before login. The default email adapter returns 503 before creating an account. Integrate a real `IEmailNotificationSender` before activating registration/recovery. A failed delivery after account creation can leave a pending account; resend verification supports recovery.
- Password checking uses ASP.NET Core Identity. Failed attempts trigger the configured lockout. Login and JWT validation reject inactive, suspended, locked, or unconfirmed users.
- JWTs include subject, session ID, roles, security stamp and teacher-verification state. Each protected request rechecks the user, security stamp, current roles and active session; a previously verified teacher is rechecked against the current profile. Logout, refresh rotation and password reset revoke sessions.
- Refresh tokens are random, returned once, and stored only as SHA-256 hashes. Rotation uses a serializable SQL transaction and conditional update; replay of a revoked token revokes the user's active sessions. In-memory tests exercise behavior but cannot prove SQL Server concurrency semantics.
- Auth endpoints are rate-limited per remote IP. Registration duplicate and recovery responses avoid announcing account existence. There is no public admin registration.

## Provisional contract decisions

The Second Brain lists route names, but request/response DTOs and status codes are drafts awaiting review. This implementation uses JSON request bodies, `202` for registration/recovery requests, `200` for token responses, and `204` for completed logout/verification/reset. Email verification is public with a one-time Identity token because unconfirmed users cannot log in; the draft metadata marks it authenticated. Product and security review must confirm this choice. Token delivery must use a trusted email implementation and must never log tokens.

## Verification and blockers

Integration tests use EF Core InMemory to cover registration, confirmation, login, refresh, replay, logout, lockout, suspension, expired sessions, password reset, teacher pending status, role removal, security stamp changes, role policy and enumeration-safe responses. A SQL Server provider test is still required for transaction, concurrency and migration behavior. A read-only `sqlcmd` check failed from this environment because the ODBC client cannot negotiate encryption; no migration was applied here. Existing migration history and the actual target schema remain unverified. No database model or migration file was changed for this module.

The email provider is not configured, so real registration and recovery are not operational. Account-state/guardian-consent details and the final DTO contract remain open in the read-only Second Brain. Do not claim full production readiness until these are resolved, the database is migrated, and SQL Server integration tests pass.
