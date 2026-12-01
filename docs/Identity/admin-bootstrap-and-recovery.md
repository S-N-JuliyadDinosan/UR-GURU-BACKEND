# UR GURU — First-Admin Setup, Recovery & Account Repair Guide

This guide covers initial Admin account provisioning, startup behavior, password resets, locked/suspended/inactive account repair, and missing-Admin CLI recovery.

> **Security rules**
> - Never commit Admin credentials in `appsettings*.json`, migrations, tests, or source code.
> - Public registration (`/api/v1/auth/register/student`, `/api/v1/auth/register/teacher`) does not allow Admin registration.
> - Development **Admin preview** on `http://localhost:4201/login` has no backend JWT and cannot call protected Admin APIs.

---

## 1. Configure First-Run Admin Credentials Securely

### Local Development (PowerShell session)
```powershell
cd "UR-GURU-BACKEND"
$env:AdminBootstrap__Email = Read-Host "Admin email"
$env:AdminBootstrap__FullName = Read-Host "Admin full name"
$initialAdminPassword = Read-Host "Initial Admin password" -AsSecureString
$env:AdminBootstrap__Password = [System.Net.NetworkCredential]::new("", $initialAdminPassword).Password
```

Run the backend from this same PowerShell session after applying migrations. The password is not typed into a command or stored in PowerShell history. After the first successful startup, stop the backend with Ctrl+C and clear the temporary values:

```powershell
Remove-Item Env:AdminBootstrap__Email, Env:AdminBootstrap__FullName, Env:AdminBootstrap__Password
Remove-Variable initialAdminPassword
```

Then restart the backend normally. If you prefer User Secrets for development, avoid supplying the password as a literal command argument, because command arguments can be retained in shell history or process listings.

### Non-Development / Containers

Inject `AdminBootstrap__Email`, `AdminBootstrap__FullName`, and `AdminBootstrap__Password` through the deployment platform's secret manager. Do not put the initial password in a checked-in configuration file, deployment script, or literal shell command.

Password policy requirements (ASP.NET Identity):
- At least 8 characters
- At least 1 uppercase letter, 1 lowercase letter, 1 digit, and 1 non-alphanumeric character

---

## 2. Apply Migrations and Start the Backend

```powershell
cd "UR-GURU-BACKEND"
dotnet ef database update --project src\URGuru.Api\URGuru.Api.csproj --startup-project src\URGuru.Api\URGuru.Api.csproj
dotnet run --project src\URGuru.Api\URGuru.Api.csproj
```

### Startup Behavior Summary
- **First startup** (after schema and `Admin` role exist, `identity.AdminBootstrapStates` row `Id = 1` not yet completed):
  - Acquires an exclusive lock (`sp_getapplock` on SQL Server).
  - If an `Admin` account already exists, marks setup completed (`ExistingAdminDetected`) without modifying it.
  - Otherwise, creates the single initial `Admin` user (`EmailConfirmed = true`, `IsActive = true`), assigns `Admin`, records `AdminBootstrapStates` (`InitialSeed`), and writes an audit log (without secrets).
  - If credentials are missing or invalid, startup fails with `AdminBootstrapException` (never generates a default password).
- **Later startups** (`IsCompleted = true`):
  - If at least one `Admin` account exists, leaves accounts and passwords untouched.
  - If **no** `Admin` account exists (e.g., deleted), startup refuses to auto-recreate and throws `AdminRecoveryRequiredException`.

---

## 3. Sign In at `http://localhost:4201/login`

Start the Admin portal:
```powershell
cd "UR-GURU-FRONTEND"
npm run start:admin
```
Open `http://localhost:4201/login` and sign in with your configured Admin email and password (`POST /api/v1/auth/login`).

---

## 4. Reset a Forgotten Password

### Option A: Email Reset Flow (when SMTP / `IdentityEmail` is enabled)
1. On `http://localhost:4201/login`, click **Forgot password?** (`/forgot-password`).
2. Enter your email (`POST /api/v1/auth/forgot-password` returns `202 Accepted` without revealing whether the email holds an Admin role).
3. Enter the reset token from your email and your new password (`POST /api/v1/auth/reset-password`, which revokes all prior active sessions).

### Option B: Server-Side CLI Password Reset (when SMTP is disabled/unavailable)
Reads the new password interactively (masked, never in shell history or logs) and revokes all active sessions:
```powershell
cd "UR-GURU-BACKEND"
dotnet run --project src\URGuru.Api\URGuru.Api.csproj -- admin reset-password --email "<your-admin-email>"
```

---

## 5. Diagnose and Repair Locked, Suspended, Inactive, or Unverified Admin Accounts

Inspect bootstrap state and all `Admin` role members:
```powershell
cd "UR-GURU-BACKEND"
dotnet run --project src\URGuru.Api\URGuru.Api.csproj -- admin diagnose
dotnet run --project src\URGuru.Api\URGuru.Api.csproj -- admin diagnose --email "<your-admin-email>"
```

Repair an existing Admin account (only targets users holding the `Admin` role; never touches Student or Teacher accounts; revokes prior sessions and writes an audit log):
```powershell
cd "UR-GURU-BACKEND"
dotnet run --project src\URGuru.Api\URGuru.Api.csproj -- admin repair --email "<your-admin-email>" --unlock --reactivate --confirm-email
```
Add `--reset-password` to prompt interactively for a new password at the same time:
```powershell
dotnet run --project src\URGuru.Api\URGuru.Api.csproj -- admin repair --email "<your-admin-email>" --unlock --reactivate --confirm-email --reset-password
```

---

## 6. Manual Recovery (Only When No Admin Account Exists)

If initial setup was completed previously and all `Admin` accounts were removed, normal API startup refuses to run. Recover manually with:
```powershell
cd "UR-GURU-BACKEND"
dotnet run --project src\URGuru.Api\URGuru.Api.csproj -- admin recover --email "<new-admin-email>" --name "<Display Name>"
```
- Prompts interactively for the new password without echoing or saving it in shell history.
- Refuses with exit code `2` if **any** `Admin` user still exists (including locked, suspended, inactive, or unverified accounts).
- Passing `--password` as a CLI argument is blocked.
- Creates the recovered Admin (`EmailConfirmed = true`, `IsActive = true`), updates `identity.AdminBootstrapStates` (`CliRecovery`), and writes an audit log without secrets.
