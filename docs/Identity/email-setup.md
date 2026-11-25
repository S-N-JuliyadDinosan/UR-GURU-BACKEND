# Identity email setup

The real SMTP adapter supports Resend with STARTTLS on port 587. It is disabled until a verified sender and API key are configured. Development defaults to a local mock mailbox; no message is sent to a provider in that mode. Set these keys using .NET user-secrets for src/URGuru.Api or environment variables (replace : with __). The app does not load .env automatically.

| Key | Value |
| --- | --- |
| IdentityEmail:Enabled | true |
| IdentityEmail:Host | smtp.resend.com |
| IdentityEmail:Port | 587 |
| IdentityEmail:EnableSsl | true |
| IdentityEmail:FromAddress | Provider-verified sender address |
| IdentityEmail:Username | resend |
| IdentityEmail:Password | Resend API key, stored only in user-secrets/environment |
| IdentityEmail:UseDevelopmentMailbox | false for real SMTP; true only in Development |
| IdentityEmail:TimeoutSeconds | 15 |

Do not commit credentials. STARTTLS is supported; implicit TLS port 465 and OAuth-only SMTP are not supported. Credentials may be omitted for a trusted relay. Unencrypted SMTP is permitted only on localhost/127.0.0.1/::1 in Development. A local SMTP capture server on port 1025 can be used for manual testing. Invalid enabled configuration fails startup.

The committed `noreply@your-verified-domain.com` value is a placeholder. Startup rejects it when real SMTP is enabled. Resend must have verified the sender's domain. SMTP success means the provider accepted the message, not that it reached the recipient's inbox. SMTP failure or timeout returns 503 and is never reported as delivery success.

## Local Development

`appsettings.Development.json` enables `UseDevelopmentMailbox` and disables real SMTP. With the mailbox selected, verification/reset messages are saved as `.eml` files under `src/URGuru.Api/artifacts/identity-email/`. Open the message and copy its token into the API request. These files contain sensitive development tokens: the artifacts directory is gitignored; do not share or deploy it. The mock sender refuses to run outside Development, and startup rejects an enabled mock mailbox in other environments.

In Development, `UseDevelopmentMailbox=true` explicitly selects the local mailbox, even if `Enabled=true` is inherited from another configuration source. SMTP settings are not used or validated in that mode. To test real Resend delivery, set `UseDevelopmentMailbox=false` and `Enabled=true`. For Production, `UseDevelopmentMailbox` must be false; enabling it fails startup. With SMTP disabled and no development mock, registration/recovery fail closed with 503.

## Resend environment configuration

```text
IdentityEmail__Enabled=true
IdentityEmail__UseDevelopmentMailbox=false
IdentityEmail__Host=smtp.resend.com
IdentityEmail__Port=587
IdentityEmail__EnableSsl=true
IdentityEmail__Username=resend
IdentityEmail__FromAddress=<your verified sender>
IdentityEmail__Password=<your Resend API key from your secret store>
```

For local user-secrets, use `dotnet user-secrets set "IdentityEmail:Password" "<your API key>" --project src/URGuru.Api` in your own terminal. Also set `IdentityEmail:Enabled` and `IdentityEmail:FromAddress`. Do not put the actual key in this document or source control.

Official provider configuration: https://resend.com/docs/send-with-smtp

## Backend flow

1. POST /api/v1/auth/register/student or /register/teacher with the existing DTO: 202, 6-digit verification OTP delivered by email (valid for 10 minutes).
2. Copy the 6-digit code into POST /api/v1/auth/verify-contact with `{ "email": "...", "code": "123456" }`: 204.
3. POST /api/v1/auth/login with email/password: access and refresh tokens. Unverified accounts cannot log in.
4. POST /forgot-password sends a password-reset token; /reset-password accepts email, token and newPassword (separate from registration OTP).

Verification emails include both plain-text and HTML views showing the 6-digit code, 10-minute validity, and an ignore notice. Frontend verification/reset entry forms must be implemented separately; no nonexistent frontend links are sent. OTPs and tokens are not logged or returned by registration.

SMTP failures/timeouts return generic 503. If registration committed before delivery failed, use /resend-verification after restoring delivery. Request cancellation propagates. Delivery is synchronous; no outbox worker or automatic retries are claimed. Real SMTP delivery needs credentials, and real authentication needs SQL Server migrations applied.

Tests cover loopback SMTP messages, the development mailbox guard, and fake-email auth flows. SQL Server auth tests separately exercise real migrations, rotation concurrency, and password-reset session revocation. External Resend delivery still requires your verified sender and API key.

Transport reference: https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient.sendmailasync?view=net-10.0
