# Identity and authentication implementation status

## Implemented

- API routes: `POST /api/v1/auth/register/student`, `/register/teacher`, `/login`, `/refresh`, `/logout`, `/logout-all`, `/change-password`, `/verify-contact`, `/resend-verification`, `/forgot-password`, `/reset-password`; `GET /api/v1/auth/me`. See [auth-api.md](auth-api.md) for the implementation contract.
- Student registration validates Grade 12/13, Tamil/Sinhala/English medium, and an active Bio/Maths stream. It does not request student NIC. Teacher registration validates Sri Lankan NIC format and creates a pending teacher profile; format is not government verification.
- New accounts must confirm email before login. Resend SMTP is configured through environment/user-secrets. Development explicitly selects a local mock `.eml` mailbox with `UseDevelopmentMailbox=true`, taking precedence over an inherited `Enabled=true`. The mock is prohibited outside Development. Production without configured delivery returns 503 before creating an account. SMTP rejection/timeout is not reported as success. A failed delivery after account creation can leave a pending account; resend supports recovery. See [email-setup.md](email-setup.md).
- Password checking uses ASP.NET Core Identity. Failed attempts trigger the configured lockout. Login and JWT validation reject inactive, suspended, locked, or unconfirmed users.
- JWTs include subject, session ID, roles, security stamp and teacher-verification state. Each protected request rechecks the user, security stamp, current roles and active session; a previously verified teacher is rechecked against the current profile. Logout/rotation revoke the current session; logout-all, password change and reset revoke all sessions. Access and refresh both reject a changed security stamp. Password updates and session revocation are transactional on SQL Server.
- Refresh tokens are random, returned once, and stored only as SHA-256 hashes. Rotation uses a serializable SQL transaction, an update lock before reading the token, and conditional revocation; replay revokes the user's active sessions. SQL tests verify concurrent requests produce one successful rotation and one rejection, with the replacement revoked after replay.
- Verification rejects an already confirmed account; reset tokens become invalid after successful use. Auth responses disable caching. JWT validation restricts signing to HS256. Email, password, token and NIC inputs are validated.
- Auth endpoints are rate-limited per remote IP. Registration duplicate and recovery responses avoid announcing account existence. There is no public admin registration.

## Provisional contract decisions

The Second Brain lists route names, but request/response DTOs and status codes are drafts awaiting review. This implementation uses JSON request bodies, `202` for registration/recovery requests, `200` for token responses, and `204` for completed logout/verification/reset. Email verification is public with a one-time Identity token because unconfirmed users cannot log in; the draft metadata marks it authenticated. Product and security review must confirm this choice. Token delivery must use a trusted email implementation and must never log tokens.

## Verification and blockers

Integration tests cover registration, confirmation, login, refresh, replay, logout, logout-all, password change, lockout, suspension, expired sessions, password reset/reuse, teacher pending status/NIC validation, role removal, security-stamp changes including refresh, tampered JWTs, anonymous access, response caching and enumeration-safe success responses. SMTP tests decode MIME payloads and exercise real loopback SMTP; development mailbox tests verify file creation and the production guard.

The real SQL Server test applies every migration to a generated disposable database, checks model/migration alignment, exercises rotation/concurrency and password reset, and removes that database. It passed locally against `localhost` on 2026-11-24. Set `URGURU_TEST_SQLSERVER` to run it; otherwise it is explicitly skipped. CI now supplies a SQL Server service.

Final local validation on 2026-11-24: 11 unit tests and 22 integration tests passed, with no skipped SQL tests. All eight migrations were applied to `URGuru_Development`. An actual HTTP smoke test using SQL Server and the Development mailbox returned register 202, verify 204, login 200, me 200 and logout 204.

M008 adds `identity.UserSessions.SecurityStampHash`. Existing sessions with an empty hash become invalid and require login. The development connection now targets the locally available default SQL Server instance instead of the nonexistent SQLEXPRESS instance.

The user selected Resend SMTP and deferred the verified sender/API key. Local registration and recovery work through the Development mock. External Resend delivery cannot be verified until those secrets are configured; this is not a production delivery claim. Account-state/guardian-consent details and controlled API-baseline approval remain product decisions in the Second Brain. No controlled Second Brain baseline was modified. Production deployment still requires real provider confirmation, production secrets/HTTPS and a protected persistent Data Protection key ring.
