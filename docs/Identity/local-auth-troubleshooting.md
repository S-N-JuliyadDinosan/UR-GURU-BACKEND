# Local authentication verification — 2026-11-24

Branch: `jochim`. Existing uncommitted changes were preserved. No branch switch, commit, push, existing-user deletion, database reset or manual EmailConfirmed update was performed.

## Findings

The earlier 503 came from selecting SMTP instead of the local development mailbox. Earlier runtime inspection found user-secrets overrides `IdentityEmail:Enabled=true` and `IdentityEmail:UseDevelopmentMailbox=false`. User-secrets override appsettings.Development.json. SMTP delivery then failed and the service returned its generic 503. Older code also preferred SMTP when both flags were true. The existing fix now gives an explicitly enabled Development mailbox precedence.

The historical SMTP exception's precise provider reason was not retained in the old generic response/logs, so invalid API keys, provider rejection or network failure cannot be distinguished retrospectively. This change adds safe SMTP status/timeout diagnostics without logging exception bodies, credentials, addresses or tokens.

Current inspected configuration:

| Source | Enabled | UseDevelopmentMailbox |
| --- | --- | --- |
| appsettings.json | false | false |
| appsettings.Development.json | false | true |
| local user-secrets | false | true |

No matching email-mode or environment overrides were found in the inspected process/user/machine environment variables. The restarted API runs in Development. Runtime logs explicitly report `Identity email transport resolved: DevelopmentEmailSender` and the exact mailbox path. The real sender remains available when the mailbox flag is false and SMTP is enabled. The mock is still rejected outside Development.

Configuration precedence, from lower to higher: appsettings.json → appsettings.Development.json → Development user-secrets → environment variables → command-line arguments. The running process must be restarted to reselect its singleton sender after changing modes. launchSettings.json applies its environment setting when its launch profile is used; starting an executable directly does not load that profile.

The existing account reported in the screenshots was inspected read-only: IsActive=1, EmailConfirmed=0, SuspendedAtUtc=NULL, LockoutEnd=NULL, AccessFailedCount=0. Login returns 401 at the email-confirmation check before checking its password. A correct password cannot bypass that check. The existing password was not supplied or tested, and the existing account was not confirmed on the user's behalf.

Registration 202 is expected, not a login success. Duplicate registration also returns 202 without replacing the password or automatically resending a token; use resend-verification for an existing unconfirmed account.

## Changes in this audit

| File | Change |
| --- | --- |
| src/URGuru.Api/Program.cs | Log the resolved transport and local mailbox path; never log tokens or SMTP credentials. Existing DI selection/security guards retained. |
| src/URGuru.Api/Identity/AuthService.cs | Add safe SMTP-status/timeout/storage-failure diagnostics. Storage permission/I/O failures return the existing generic 503 and can be retried. Caller cancellation still propagates. Login and confirmation security remain unchanged. |
| src/URGuru.Api/appsettings.Development.json | Set Enabled=false explicitly, keeping UseDevelopmentMailbox=true. No real SMTP is needed locally. |
| tests/URGuru.IntegrationTests/AuthFlowTests.cs | Add permission-denied and I/O-failure regression cases covering resend returning 503 and then recovering. |
| docs/Identity/local-auth-troubleshooting.md | Record findings, checks and testing instructions. |

IdentityModule.cs registers module metadata; it does not replace the email sender registered by the API host. No module boundaries or database schema were changed in this audit. IdentityEmailOptions is defined in SmtpIdentityEmailSender.cs and binds to the IdentityEmail section.

## Mailbox and logs

Mailbox:

```text
D:\Unicom\UR_GURU_finalProject\UR-GURU-BACKEND\src\URGuru.Api\artifacts\identity-email\
```

Each verification/reset email is an `.eml` message. It is not sent to Gmail. Open it in a mail reader and copy the full token from the decoded message body. In a plain text editor, the MIME body may be Base64 or quoted-printable encoded: do not use the encoded MIME body as the token.

New Development messages now use ASCII/7bit so the token is readable directly in the `.eml` body. Older messages still require decoding. Copy only the token, not the DEVELOPMENT ONLY notice or the entire MIME body. Raw line breaks inside a JSON string are invalid; malformed JSON now returns 400 rather than passing through the generic 500 exception handler.

For the current development message format, PowerShell can retrieve a token without printing it. Replace the recipient, run from the backend repository root, then paste the clipboard into Swagger's token field:

```powershell
$recipient = 'your-registered-email@example.com'
$mailbox = Join-Path $PWD 'src/URGuru.Api/artifacts/identity-email'
$file = Get-ChildItem -LiteralPath $mailbox -Filter '*.eml' |
    Sort-Object LastWriteTime -Descending |
    Where-Object { (Get-Content -LiteralPath $_.FullName -Raw).Contains($recipient) } |
    Select-Object -First 1
if (!$file) { throw 'No local message found for this recipient. Resend first.' }
$parts = (Get-Content -LiteralPath $file.FullName -Raw) -split "`r`n`r`n", 2
$body = $parts[1]
if ($parts[0] -match 'Content-Transfer-Encoding: base64') {
    $body = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($body))
} elseif ($parts[0] -match 'Content-Transfer-Encoding: quoted-printable') {
    $body = [regex]::Replace($body.Replace("=`r`n", ''), '=([0-9A-Fa-f]{2})', {
        param($match)
        ([char][Convert]::ToByte($match.Groups[1].Value, 16)).ToString()
    })
}
$token = ($body -split "`n`n")[-1].Trim()
Set-Clipboard -Value $token
```

The mailbox is gitignored and contains sensitive development tokens. No plaintext verification token is returned in registration/resend responses or added to application logs. Identity validates it through its token provider; do not edit EmailConfirmed in SQL.

Runtime logs for the API started during this audit:

```text
src/URGuru.Api/artifacts/local-api.stdout.log
src/URGuru.Api/artifacts/local-api.stderr.log
```

## Swagger walkthrough

Open https://localhost:7080/swagger. Replace every angle-bracket placeholder; none is a real credential. For an existing account, start with step 2 and use its original password at step 4.

1. POST /api/v1/auth/register/student — expected 202.

```json
{
  "email": "your-registered-email@example.com",
  "password": "<choose-your-own-strong-password>",
  "fullName": "Development Student",
  "grade": 12,
  "medium": "Tamil",
  "streamId": "44444444-4444-4444-4444-444444444444",
  "school": "Development School",
  "district": "Colombo"
}
```

The stream ID above is the seeded BIO stream verified by the live registration check. Passwords require at least eight characters, uppercase, lowercase, a digit and a symbol. Login before confirmation is expected to return 401.

2. POST /api/v1/auth/resend-verification — expected 202.

```json
{ "email": "your-registered-email@example.com" }
```

Use the newest local message for this recipient. A generic 202 alone does not prove a message was generated: unknown/already-confirmed accounts intentionally receive the same response.

3. POST /api/v1/auth/verify-contact — expected 204.

```json
{
  "email": "your-registered-email@example.com",
  "token": "<complete-decoded-token-from-the-eml-message>"
}
```

4. POST /api/v1/auth/login — expected 200.

```json
{
  "email": "your-registered-email@example.com",
  "password": "<the-password-used-at-registration>"
}
```

The response contains accessToken, refreshToken and expiresAtUtc. Keep both tokens private.

5. Click Swagger Authorize. The scheme is HTTP bearer: paste the accessToken value only, without adding another `Bearer ` prefix. Authorize and close the dialog. GET /api/v1/auth/me should return 200 with userId and roles. Without authorization it should return 401.

6. POST /api/v1/auth/refresh — expected 200.

```json
{ "refreshToken": "<refreshToken-from-login>" }
```

Store the new pair and re-authorize Swagger with the NEW accessToken. The old access token now returns 401. Send only one refresh request at a time; replaying an old refresh token revokes sessions.

7. POST /api/v1/auth/logout using the new access token, with no JSON body — expected 204. GET /api/v1/auth/me and reuse of that session's refresh token should then return 401.

## Verified results

Commands executed: `dotnet build URGuru.sln --no-restore -m:1`, then `dotnet test URGuru.sln --no-build --no-restore -m:1` with URGURU_TEST_SQLSERVER configured for the isolated SQL fixture.

- Build: passed, 0 warnings and 0 errors.
- Unit tests: 11 passed.
- Integration tests: 28 passed; 0 failed and 0 skipped, including SQL Server migrations/concurrent refresh, SMTP loopback, DI selection, mailbox and Swagger metadata tests.
- SQL fixture creates/removes only its generated test database; URGuru_Development was not reset or migrated in this audit.
- Live HTTPS check used a new account and a cryptographically generated password kept in memory. That account was retained; its sessions were logged out. No password or bearer tokens were included in result logs.

| Live check | Observed HTTP |
| --- | --- |
| Student registration | 202 |
| Login before confirmation | 401 |
| Resend + one new writable mailbox message | 202 |
| Verify contact using decoded mailbox token | 204 |
| Login + HS256 JWT pair | 200 |
| me without bearer | 401 |
| me with bearer | 200 |
| Refresh | 200 |
| me with old access token after refresh | 401 |
| me with replacement access token | 200 |
| Logout | 204 |
| me / refresh after logout | 401 / 401 |
| Swagger HTML / OpenAPI JSON | 200 / 200 |

Evidence files are under the ignored `artifacts` folder: auth-build.log, auth-tests.log and auth-live-results.json. These contain no test password or raw tokens.

Actual browser Authorize-button interaction remains unverified: the browser tool's origin-approval check timed out before opening localhost. Swagger HTML, the bearer scheme, protected-operation security metadata and the equivalent HTTP Authorization header flow were verified. No browser security barrier was bypassed.

## Remaining manual steps

Confirm the existing account using its own newest development token, then log in with its actual password. Its password cannot be diagnosed without testing the correct supplied password after confirmation. Five wrong passwords can lock an account for 15 minutes; no lockout bypass was added.

Real external SMTP/Resend delivery was not tested by this audit. For that later, disable the Development mailbox, enable SMTP and configure the real verified sender and credentials in user-secrets/environment. Keep production HTTPS, signing secrets and a protected persistent Data Protection key ring. Production cannot use this mock mailbox.
