using System.Data;
using System.Net.Mail;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Identity.Domain;

namespace URGuru.Api.Identity;

public sealed class AdminBootstrapException(string message) : InvalidOperationException(message);

public sealed class AdminRecoveryRequiredException(string message) : InvalidOperationException(message);

public sealed record AdminCliResult(int ExitCode, string Message);

public sealed record AdminDiagnosticInfo(
    Guid UserId,
    string Email,
    string FullName,
    bool IsActive,
    bool EmailConfirmed,
    bool IsSuspended,
    bool IsLockedOut,
    DateTimeOffset? LockoutEndUtc,
    int AccessFailedCount,
    int ActiveSessionCount);

public sealed class AdminBootstrapService(
    URGuruDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<ApplicationRole> roles,
    AdminBootstrapOptions options,
    IClock clock,
    ILogger<AdminBootstrapService> logger)
{
    private static readonly SemaphoreSlim ProcessLock = new(1, 1);

    public async Task EnsureInitialAdminOnStartupAsync(CancellationToken ct = default)
    {
        if (options.SkipStartupBootstrap)
            return;

        if (!await HasBootstrapSchemaAndAdminRoleAsync(ct))
        {
            logger.LogWarning(
                "Skipping initial Admin bootstrap check because database schema or Admin role is not yet available.");
            return;
        }

        await ExecuteWithBootstrapLockAsync(async () =>
        {
            var state = await db.AdminBootstrapStates.SingleOrDefaultAsync(x => x.Id == 1, ct);
            var existingAdmins = await users.GetUsersInRoleAsync(UserRoles.Admin);

            if (state is not null && state.IsCompleted)
            {
                if (existingAdmins.Count == 0)
                {
                    logger.LogCritical(
                        "Initial Admin setup was completed previously, but no Admin account exists. Manual CLI recovery is required.");
                    throw new AdminRecoveryRequiredException(
                        "Initial Admin setup was already completed, but no Admin account currently exists. " +
                        "Automatic recreation is disabled. Recover manually with: " +
                        "dotnet run --project UR-GURU-BACKEND/src/URGuru.Api -- admin recover --email <email> --name \"<Display Name>\"");
                }

                WarnIfAllAdminsUnusable(existingAdmins);
                return;
            }

            if (existingAdmins.Count > 0)
            {
                var firstAdmin = existingAdmins.OrderBy(a => a.CreatedAtUtc).ThenBy(a => a.Id).First();
                await SaveCompletedStateAsync(
                    state,
                    firstAdmin.Id,
                    "ExistingAdminDetected",
                    "AdminBootstrap:ExistingDetected",
                    $"Recorded initial Admin bootstrap completion from existing Admin account {firstAdmin.Email}.",
                    ct);
                WarnIfAllAdminsUnusable(existingAdmins);
                return;
            }

            var (email, fullName, password) = ValidateInitialCredentials();
            var existingByEmail = await users.FindByEmailAsync(email);
            if (existingByEmail is not null)
            {
                throw new AdminBootstrapException(
                    $"Initial Admin setup failed: an account with email '{email}' already exists without the Admin role. " +
                    "Provide a dedicated Admin email in AdminBootstrap:Email.");
            }

            var adminUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                Email = email,
                UserName = email,
                FullName = fullName,
                EmailConfirmed = true,
                IsActive = true,
                CreatedAtUtc = clock.UtcNow,
            };

            await ValidatePasswordAsync(adminUser, password);

            var createResult = await users.CreateAsync(adminUser, password);
            if (!createResult.Succeeded)
            {
                var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
                throw new AdminBootstrapException($"Initial Admin creation failed: {errors}");
            }

            var roleResult = await users.AddToRoleAsync(adminUser, UserRoles.Admin);
            if (!roleResult.Succeeded)
            {
                var errors = string.Join("; ", roleResult.Errors.Select(e => e.Description));
                throw new AdminBootstrapException($"Initial Admin role assignment failed: {errors}");
            }

            await SaveCompletedStateAsync(
                state,
                adminUser.Id,
                "InitialSeed",
                "AdminBootstrap:InitialCreated",
                $"Created initial Admin account '{adminUser.Email}' during startup bootstrap.",
                ct);

            logger.LogInformation("Initial Admin bootstrap completed for {Email}.", adminUser.Email);
        }, ct);
    }

    public async Task<AdminCliResult> RecoverMissingAdminAsync(
        string emailInput,
        string fullNameInput,
        string password,
        CancellationToken ct = default)
    {
        if (!await HasBootstrapSchemaAndAdminRoleAsync(ct))
        {
            return new AdminCliResult(1, "Database schema or Admin role is not available. Apply EF Core migrations first.");
        }

        var email = emailInput.Trim();
        var fullName = fullNameInput.Trim();
        if (!IsValidEmail(email))
            return new AdminCliResult(1, "A valid --email address is required.");
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 200)
            return new AdminCliResult(1, "A valid --name display name (1-200 characters) is required.");
        if (string.IsNullOrWhiteSpace(password))
            return new AdminCliResult(1, "A non-empty password is required.");

        return await ExecuteWithBootstrapLockAsync(async () =>
        {
            var existingAdmins = await users.GetUsersInRoleAsync(UserRoles.Admin);
            if (existingAdmins.Count > 0)
            {
                var summary = string.Join(Environment.NewLine, existingAdmins.Select(FormatAdminStatusLine));
                return new AdminCliResult(
                    2,
                    "Refusing recovery: at least one Admin account still exists. Do not create a duplicate Admin." +
                    Environment.NewLine + summary + Environment.NewLine +
                    "Use 'admin diagnose --email <email>', 'admin repair --email <email> [--unlock] [--reactivate] [--confirm-email]', " +
                    "or 'admin reset-password --email <email>' (or POST /api/v1/auth/forgot-password if SMTP is enabled).");
            }

            if (await users.FindByEmailAsync(email) is not null)
            {
                return new AdminCliResult(
                    1,
                    $"An existing non-Admin account already uses '{email}'. Recovery will not modify Student or Teacher accounts; use a dedicated Admin email.");
            }

            var candidate = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                Email = email,
                UserName = email,
                FullName = fullName,
                EmailConfirmed = true,
                IsActive = true,
                CreatedAtUtc = clock.UtcNow,
            };

            foreach (var validator in users.PasswordValidators)
            {
                var vr = await validator.ValidateAsync(users, candidate, password);
                if (!vr.Succeeded)
                {
                    return new AdminCliResult(1, "Password does not meet security policy: " +
                        string.Join("; ", vr.Errors.Select(e => e.Description)));
                }
            }

            var createResult = await users.CreateAsync(candidate, password);
            if (!createResult.Succeeded)
            {
                return new AdminCliResult(1, "Failed to create recovered Admin: " +
                    string.Join("; ", createResult.Errors.Select(e => e.Description)));
            }

            var roleResult = await users.AddToRoleAsync(candidate, UserRoles.Admin);
            if (!roleResult.Succeeded)
            {
                return new AdminCliResult(1, "Failed to assign Admin role: " +
                    string.Join("; ", roleResult.Errors.Select(e => e.Description)));
            }

            var state = await db.AdminBootstrapStates.SingleOrDefaultAsync(x => x.Id == 1, ct);
            await SaveCompletedStateAsync(
                state,
                candidate.Id,
                "CliRecovery",
                "AdminCli:RecoveryCreated",
                $"Recovered missing Admin account '{candidate.Email}' via server-side CLI.",
                ct);

            return new AdminCliResult(0, $"Recovered Admin account created and activated for '{candidate.Email}' (UserId: {candidate.Id}).");
        }, ct);
    }

    public async Task<(AdminBootstrapState? State, IReadOnlyList<AdminDiagnosticInfo> Admins)> DiagnoseAdminsAsync(
        string? emailFilter,
        CancellationToken ct = default)
    {
        var state = await db.AdminBootstrapStates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1, ct);
        var admins = await users.GetUsersInRoleAsync(UserRoles.Admin);

        IEnumerable<ApplicationUser> filtered = admins;
        if (!string.IsNullOrWhiteSpace(emailFilter))
        {
            var normalized = emailFilter.Trim();
            filtered = admins.Where(a => string.Equals(a.Email, normalized, StringComparison.OrdinalIgnoreCase));
        }

        var now = clock.UtcNow;
        var list = new List<AdminDiagnosticInfo>();
        foreach (var admin in filtered.OrderBy(a => a.Email))
        {
            var activeSessions = await db.UserSessions.AsNoTracking()
                .CountAsync(s => s.UserId == admin.Id && s.RevokedAtUtc == null && s.ExpiresAtUtc > now, ct);
            list.Add(new AdminDiagnosticInfo(
                admin.Id,
                admin.Email ?? "",
                admin.FullName,
                admin.IsActive,
                admin.EmailConfirmed,
                admin.SuspendedAtUtc is not null,
                admin.LockoutEnd is not null && admin.LockoutEnd > now,
                admin.LockoutEnd,
                admin.AccessFailedCount,
                activeSessions));
        }

        return (state, list);
    }

    public async Task<AdminCliResult> RepairAdminAsync(
        string emailInput,
        bool unlock,
        bool reactivate,
        bool confirmEmail,
        string? newPassword,
        CancellationToken ct = default)
    {
        var email = emailInput.Trim();
        if (!IsValidEmail(email))
            return new AdminCliResult(1, "A valid --email address is required.");

        if (!unlock && !reactivate && !confirmEmail && newPassword is null)
            return new AdminCliResult(1, "Specify at least one repair action (--unlock, --reactivate, --confirm-email, or --reset-password).");

        return await ExecuteWithBootstrapLockAsync(async () =>
        {
            var user = await users.FindByEmailAsync(email);
            if (user is null)
                return new AdminCliResult(1, $"No user account found for '{email}'.");

            if (!await users.IsInRoleAsync(user, UserRoles.Admin))
                return new AdminCliResult(2, $"Account '{email}' does not hold the Admin role. Refusing to modify non-Admin account.");

            var actions = new List<string>();
            var before = new
            {
                user.IsActive,
                user.EmailConfirmed,
                Suspended = user.SuspendedAtUtc is not null,
                user.LockoutEnd,
                user.AccessFailedCount
            };

            if (unlock)
            {
                await users.SetLockoutEndDateAsync(user, null);
                await users.ResetAccessFailedCountAsync(user);
                actions.Add("unlocked");
            }

            if (reactivate)
            {
                user.IsActive = true;
                user.SuspendedAtUtc = null;
                user.SuspensionReason = null;
                var updateRes = await users.UpdateAsync(user);
                if (!updateRes.Succeeded)
                {
                    return new AdminCliResult(1, "Failed to reactivate account: " +
                        string.Join("; ", updateRes.Errors.Select(e => e.Description)));
                }
                actions.Add("reactivated");
            }

            if (confirmEmail && !user.EmailConfirmed)
            {
                user.EmailConfirmed = true;
                var confirmRes = await users.UpdateAsync(user);
                if (!confirmRes.Succeeded)
                {
                    return new AdminCliResult(1, "Failed to confirm email: " +
                        string.Join("; ", confirmRes.Errors.Select(e => e.Description)));
                }
                actions.Add("email-confirmed");
            }

            var revokedSessions = 0;
            if (newPassword is not null)
            {
                foreach (var validator in users.PasswordValidators)
                {
                    var vr = await validator.ValidateAsync(users, user, newPassword);
                    if (!vr.Succeeded)
                    {
                        return new AdminCliResult(1, "New password does not meet security policy: " +
                            string.Join("; ", vr.Errors.Select(e => e.Description)));
                    }
                }

                var resetToken = await users.GeneratePasswordResetTokenAsync(user);
                var resetRes = await users.ResetPasswordAsync(user, resetToken, newPassword);
                if (!resetRes.Succeeded)
                {
                    return new AdminCliResult(1, "Failed to reset password: " +
                        string.Join("; ", resetRes.Errors.Select(e => e.Description)));
                }

                await users.UpdateSecurityStampAsync(user);
                revokedSessions = await RevokeAllSessionsAsync(user.Id, ct);
                actions.Add("password-reset");
            }
            else if (unlock || reactivate)
            {
                await users.UpdateSecurityStampAsync(user);
                revokedSessions = await RevokeAllSessionsAsync(user.Id, ct);
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = null,
                ActionType = newPassword is not null ? "AdminCli:PasswordReset" : "AdminCli:AccountRepaired",
                EntityType = "ApplicationUser",
                EntityId = user.Id.ToString(),
                Description = $"Server-side CLI repair on Admin '{user.Email}': {string.Join(", ", actions)}. Revoked {revokedSessions} session(s).",
                BeforeData = JsonSerializer.Serialize(before),
                AfterData = JsonSerializer.Serialize(new
                {
                    user.IsActive,
                    user.EmailConfirmed,
                    Suspended = user.SuspendedAtUtc is not null,
                    user.LockoutEnd,
                    user.AccessFailedCount,
                    RevokedSessions = revokedSessions
                }),
                CreatedAtUtc = clock.UtcNow,
            });
            await db.SaveChangesAsync(ct);

            return new AdminCliResult(
                0,
                $"Admin '{user.Email}' updated ({string.Join(", ", actions)}). Revoked {revokedSessions} active session(s).");
        }, ct);
    }

    private async Task<bool> HasBootstrapSchemaAndAdminRoleAsync(CancellationToken ct)
    {
        try
        {
            if (!await db.Database.CanConnectAsync(ct))
                return false;
            if (!await roles.RoleExistsAsync(UserRoles.Admin))
                return false;
            if (db.Database.IsRelational())
                _ = await db.AdminBootstrapStates.AsNoTracking().AnyAsync(ct);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private (string Email, string FullName, string Password) ValidateInitialCredentials()
    {
        var email = options.Email.Trim();
        var fullName = options.FullName.Trim();
        var password = options.Password;

        if (!IsValidEmail(email) || string.IsNullOrWhiteSpace(fullName) || fullName.Length > 200 || string.IsNullOrWhiteSpace(password))
        {
            throw new AdminBootstrapException(
                "Initial Admin setup requires valid AdminBootstrap:Email, AdminBootstrap:FullName, and AdminBootstrap:Password. " +
                "Configure them via user secrets or environment variables (ADMINBOOTSTRAP__EMAIL, ADMINBOOTSTRAP__FULLNAME, ADMINBOOTSTRAP__PASSWORD). " +
                "Do not commit credentials or generate default passwords.");
        }

        return (email, fullName, password);
    }

    private async Task ValidatePasswordAsync(ApplicationUser candidate, string password)
    {
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, candidate, password);
            if (!result.Succeeded)
            {
                var errors = string.Join("; ", result.Errors.Select(e => e.Description));
                throw new AdminBootstrapException(
                    $"Initial Admin password does not meet security policy: {errors}");
            }
        }
    }

    private async Task SaveCompletedStateAsync(
        AdminBootstrapState? existingState,
        Guid adminUserId,
        string source,
        string auditAction,
        string auditDescription,
        CancellationToken ct)
    {
        var now = clock.UtcNow;
        if (existingState is null)
        {
            db.AdminBootstrapStates.Add(new AdminBootstrapState
            {
                Id = 1,
                IsCompleted = true,
                CompletedAtUtc = now,
                InitialAdminUserId = adminUserId,
                CompletionSource = source,
            });
        }
        else
        {
            existingState.IsCompleted = true;
            existingState.CompletedAtUtc = now;
            existingState.InitialAdminUserId = adminUserId;
            existingState.CompletionSource = source;
        }

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = null,
            ActionType = auditAction,
            EntityType = "ApplicationUser",
            EntityId = adminUserId.ToString(),
            Description = auditDescription,
            AfterData = JsonSerializer.Serialize(new { CompletionSource = source, InitialAdminUserId = adminUserId }),
            CreatedAtUtc = now,
        });

        await db.SaveChangesAsync(ct);
    }

    private async Task<int> RevokeAllSessionsAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var active = await db.UserSessions
            .Where(s => s.UserId == userId && s.RevokedAtUtc == null)
            .ToListAsync(ct);
        foreach (var session in active)
            session.RevokedAtUtc = now;
        return active.Count;
    }

    private void WarnIfAllAdminsUnusable(IList<ApplicationUser> admins)
    {
        var now = clock.UtcNow;
        var anyUsable = admins.Any(a =>
            a.IsActive &&
            a.EmailConfirmed &&
            a.SuspendedAtUtc is null &&
            (a.LockoutEnd is null || a.LockoutEnd <= now));

        if (!anyUsable)
        {
            logger.LogWarning(
                "All existing Admin accounts are currently locked, suspended, inactive, or unverified. " +
                "No replacement Admin will be created automatically. Use 'admin diagnose' and 'admin repair' or password reset.");
        }
    }

    private string FormatAdminStatusLine(ApplicationUser a)
    {
        var now = clock.UtcNow;
        var flags = new List<string>();
        if (!a.IsActive) flags.Add("Inactive");
        if (a.SuspendedAtUtc is not null) flags.Add("Suspended");
        if (!a.EmailConfirmed) flags.Add("EmailUnconfirmed");
        if (a.LockoutEnd is not null && a.LockoutEnd > now) flags.Add($"LockedOutUntil({a.LockoutEnd:O})");
        if (flags.Count == 0) flags.Add("Active");
        return $" - {a.Email} [{string.Join(", ", flags)}]";
    }

    private static bool IsValidEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) &&
        email.Length <= 256 &&
        MailAddress.TryCreate(email.Trim(), out _);

    private async Task ExecuteWithBootstrapLockAsync(Func<Task> action, CancellationToken ct)
    {
        await ExecuteWithBootstrapLockAsync(async () =>
        {
            await action();
            return 0;
        }, ct);
    }

    private async Task<T> ExecuteWithBootstrapLockAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        await ProcessLock.WaitAsync(ct);
        try
        {
            IDbContextTransaction? tx = null;
            if (db.Database.IsRelational())
            {
                tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                if (db.Database.IsSqlServer())
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "DECLARE @r int; EXEC @r = sp_getapplock @Resource = 'urguru_admin_bootstrap', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000; IF @r < 0 THROW 51000, 'Could not acquire admin bootstrap lock.', 1;",
                        ct);
                }
            }

            try
            {
                var result = await action();
                if (tx is not null)
                    await tx.CommitAsync(ct);
                return result;
            }
            catch
            {
                if (tx is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
            finally
            {
                if (tx is not null)
                    await tx.DisposeAsync();
            }
        }
        finally
        {
            ProcessLock.Release();
        }
    }
}
