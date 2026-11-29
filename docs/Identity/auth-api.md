# Authentication API

Base path: `/api/v1/auth`. JSON property names are camelCase. Protected calls require `Authorization: Bearer <accessToken>`. Auth responses set `Cache-Control: no-store`; do not persist passwords or tokens in logs.

| Method / route | Request JSON | Success | Access |
| --- | --- | --- | --- |
| POST /register/student | email, password, fullName, grade (12/13), medium (Tamil/Sinhala/English), streamId, school?, district? | 202 | Public |
| POST /register/teacher | email, password, fullName, nicNumber, dateOfBirth, contactNumber, districtCity, headline? | 202 | Public |
| POST /verify-contact | email, code (6 ASCII digits) | 204 | Public |
| POST /resend-verification | email | 202 | Public |
| POST /login | email, password | 200 tokens | Public |
| POST /refresh | refreshToken | 200 tokens | Public |
| POST /logout | none | 204 | Authenticated |
| POST /logout-all | none | 204 | Authenticated |
| POST /forgot-password | email | 202 | Public |
| POST /reset-password | email, token, newPassword | 204 | Public |
| POST /change-password | currentPassword, newPassword | 204 | Authenticated |
| GET /me | none | 200: userId, roles | Authenticated |

Token response: `{ "accessToken": "...", "refreshToken": "...", "expiresAtUtc": "..." }`.

Passwords require at least 8 characters, uppercase, lowercase, a digit and a symbol; inputs are capped at 256 characters. Teacher registration requires `email`, `password`, `fullName`, `nicNumber`, `dateOfBirth`, `contactNumber` (pattern: `\A\+?[0-9 ()-]{7,25}\z`), `districtCity`, and optional `headline`. Teacher NIC accepts 12 digits or older 9 digits followed by V/X. The system performs an automated NIC consistency check comparing the number structure and its encoded birth date against the entered `dateOfBirth` (including leap years); mismatch sets a non-blocking `nicWarning: "Invalid NIC number"` (response: `{ "nicCheckStatus": "...", "nicWarning": "..." }`). The system also flags potential duplicate NICs (including equivalences between old and new formats) on `TeacherProfile.PossibleNicDuplicate` for administrative review without auto-rejecting. Format and consistency checks are automated internal screening tools and must **never** be called or described as official "DRP verified". Students never supply NIC. Phone number is collected without SMS OTP in current scope. Teachers start in `Pending` verification status. There is no public admin registration and no MFA in this MVP.

Registration does not log in automatically. Confirm the 6-digit email OTP first (`{ "email": "student@example.com", "code": "123456" }`); then log in. Each OTP expires after 10 minutes (UTC), allows at most 5 failed attempts before invalidation, and is single-use. Resending (`POST /resend-verification`) enforces a 60-second cooldown and a per-account hourly send limit (default 5/hour) while always returning a generic 202 response to prevent account enumeration. Issuing a new OTP invalidates any previous active OTP. Password reset (`POST /forgot-password` and `POST /reset-password`) continues to use its separate token flow. Duplicate registration and successful recovery requests use generic 202 responses. Unknown/unconfirmed/inactive/suspended/locked users cannot log in. Five failed passwords lock the account for 15 minutes. Bad input returns 400; invalid credentials/OTPs/tokens return 401; unauthorized role access returns 403; auth rate limit returns 429; unavailable email returns 503. A mail delivery failure can leave a pending account; use resend after restoring delivery.

Configure a dedicated `Otp:Secret` (minimum 32 characters, distinct from `Jwt:Key`) in user-secrets or environment variables for non-Development environments.

Refresh replaces both tokens and invalidates the old access session. Clients must serialize refresh calls and atomically store the replacement pair. Reusing a revoked refresh token revokes all sessions, including any winning replacement. Logout revokes the current session; logout-all, password reset and password change revoke every session. Password changes require signing in again. Security-stamp changes invalidate both access and refresh tokens. Migration M008 invalidates existing sessions whose stored stamp is empty; users sign in again.

## SQL verification

Set `URGURU_TEST_SQLSERVER` to a SQL Server connection with database-create permissions, then run `dotnet test URGuru.sln`. The SQL test replaces the connection's database name with a generated `URGuru_AuthTests_<guid>`, applies all migrations and deletes only that disposable database afterward. Without this variable, the SQL test is explicitly skipped. CI supplies a disposable SQL Server service.

Apply the development schema with `dotnet ef database update --project src/URGuru.Api --startup-project src/URGuru.Api -- --environment Development`. Production deployments must use their own signing key, SQL connection and Resend secrets, HTTPS, and a persistent protected ASP.NET Data Protection key ring for email/reset tokens across restarts or replicas.

This is the backend implementation contract. It does not rewrite controlled Second Brain baselines or resolve pending product/guardian-consent policy decisions.
