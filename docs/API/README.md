# IDE and PRO API setup

The requested IDE-001–030 and PRO-001–035 slice contains 65 routes. The API implements all 35 `PRO` routes and 28 of the 30 `IDE` routes. `IDE-011` and `IDE-012` (phone verification send/confirm) are deferred until an SMS provider is selected, as requested. Route names in `/openapi/v1.json` match tracker IDs; the Swagger UI is at `https://localhost:7080/swagger` in Development.

## Run locally

Use .NET SDK 10 and SQL Server Express. The Development connection string points to `(local)\SQLEXPRESS`, database `URGuru_Development`, with Windows Authentication. Apply migrations if the database is new or behind:

```powershell
./scripts/Apply-DevelopmentMigrations.ps1
```

Configure SMTP without committing credentials:

```powershell
dotnet user-secrets set 'Email:Smtp:Host' 'smtp.example.com' --project src/URGuru.Api
dotnet user-secrets set 'Email:Smtp:Port' '587' --project src/URGuru.Api
dotnet user-secrets set 'Email:Smtp:From' 'no-reply@example.com' --project src/URGuru.Api
dotnet user-secrets set 'Email:Smtp:User' 'smtp-user' --project src/URGuru.Api
dotnet user-secrets set 'Email:Smtp:Password' 'your-smtp-password' --project src/URGuru.Api
```

Set `Email:Smtp:EnableSsl` if the provider requires a different TLS setting. Email verification and password reset return HTTP 503 until `Host` and `From` are configured. Registration stores an account as pending; call `IDE-009` to email a code, then `IDE-010` to activate it. Passwords are hashed. Development uses a temporary JWT signing key and challenge key if none are configured; tokens and outstanding codes then stop working after a restart. For stable local sessions, set `Authentication:LocalSigningKey` and `Authentication:ChallengeKey` with separate random values at least 32 bytes long. Production requires both keys.

Run the API:

```powershell
dotnet run --project src/URGuru.Api
```

Open `https://localhost:7080/swagger`. To inspect tables in SSMS, connect to `(local)\SQLEXPRESS`, expand `Databases > URGuru_Development > Tables`, and refresh. The module schemas contain 78 business tables; migration histories are separate.

## Admin and private documents

The database seeds the Admin role but no administrator account or known password. For **local development only**, register and verify a trusted account, enable MFA using IDE-017/018, then assign its Admin role in SSMS with the account email:

```sql
USE URGuru_Development;
DECLARE @UserId uniqueidentifier = (SELECT UserId FROM [identity].UserAccount WHERE Email = 'trusted-admin@example.com');
DECLARE @RoleId uniqueidentifier = (SELECT RoleId FROM [identity].Role WHERE Code = 'Admin');
IF @UserId IS NULL OR @RoleId IS NULL THROW 50000, 'Account or role not found', 1;
INSERT INTO [identity].UserRole (UserRoleId, UserId, RoleId, AssignedAt)
VALUES (NEWID(), @UserId, @RoleId, SYSUTCDATETIME());
```

Sign in again after role assignment to receive an Admin token. Admin decisions require an MFA verified token. Teacher and identity check evidence uploads use the ticket returned by their `upload-init` route; send bytes to its `uploadUrl` with `X-Upload-Ticket` and `X-Upload-Purpose`. Accepted types are PDF, JPEG and PNG, up to 10 MB. Files are encrypted in the private local folder configured by `PrivateEvidence:Root` (default is the process user's LocalApplicationData). Keep this folder outside web roots and back it up together with data protection keys.

## Verify

```powershell
dotnet test tests/URGuru.UnitTests/URGuru.UnitTests.csproj
```

Tests cover route presence in OpenAPI, Swagger availability, local auth, MFA setup, student and teacher profile flows, discovery, verification, private evidence ownership, and admin decisions. SMTP is exercised with a capture test adapter; delivery to a real mailbox requires your provider credentials. SMS routes have no tests until implemented.
