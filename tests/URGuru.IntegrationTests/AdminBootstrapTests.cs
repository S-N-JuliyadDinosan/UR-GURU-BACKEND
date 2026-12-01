using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.Identity.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class AdminBootstrapTests
{
    private static AdminBootstrapService CreateBootstrapService(
        IServiceProvider sp,
        AdminBootstrapOptions options)
    {
        return new AdminBootstrapService(
            sp.GetRequiredService<URGuruDbContext>(),
            sp.GetRequiredService<UserManager<ApplicationUser>>(),
            sp.GetRequiredService<RoleManager<ApplicationRole>>(),
            options,
            sp.GetRequiredService<IClock>(),
            NullLogger<AdminBootstrapService>.Instance);
    }

    [Fact]
    public async Task Fresh_db_with_valid_config_creates_one_usable_admin_and_restart_is_idempotent()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var opts = new AdminBootstrapOptions
        {
            Email = "first.admin@example.test",
            FullName = "First Admin",
            Password = "Initial!AdminPass123",
        };

        using (var scope = host.Services.CreateScope())
        {
            var svc = CreateBootstrapService(scope.ServiceProvider, opts);
            await svc.EnsureInitialAdminOnStartupAsync();
        }

        // Restart with a different password in config must NOT create a second admin or change password
        var restartOpts = new AdminBootstrapOptions
        {
            Email = "second.admin@example.test",
            FullName = "Second Admin",
            Password = "Different!Pass999",
        };
        using (var scope = host.Services.CreateScope())
        {
            var svc = CreateBootstrapService(scope.ServiceProvider, restartOpts);
            await svc.EnsureInitialAdminOnStartupAsync();

            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admins = await users.GetUsersInRoleAsync(UserRoles.Admin);
            Assert.Single(admins);
            Assert.Equal("first.admin@example.test", admins[0].Email);

            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var state = await db.AdminBootstrapStates.SingleAsync(s => s.Id == 1);
            Assert.True(state.IsCompleted);
            Assert.Equal("InitialSeed", state.CompletionSource);

            var audit = await db.AuditLogs.SingleOrDefaultAsync(a => a.ActionType == "AdminBootstrap:InitialCreated");
            Assert.NotNull(audit);
            Assert.DoesNotContain("Initial!AdminPass123", audit!.Description);
        }

        // Created admin can log in and call an Admin-only endpoint
        var token = await AuthFlowTests.Login(client, "first.admin@example.test", "Initial!AdminPass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/teachers/pending")).StatusCode);
    }

    [Fact]
    public async Task Existing_admin_before_setup_is_respected_without_creating_another()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var existing = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                Email = "preexisting.admin@example.test",
                UserName = "preexisting.admin@example.test",
                FullName = "Preexisting Admin",
                EmailConfirmed = true,
                IsActive = true,
            };
            Assert.True((await users.CreateAsync(existing, "Pre!Exist123")).Succeeded);
            Assert.True((await users.AddToRoleAsync(existing, UserRoles.Admin)).Succeeded);

            var svc = CreateBootstrapService(scope.ServiceProvider, new AdminBootstrapOptions
            {
                Email = "ignored.new@example.test",
                FullName = "Ignored",
                Password = "Ignored!Pass123",
            });
            await svc.EnsureInitialAdminOnStartupAsync();

            var admins = await users.GetUsersInRoleAsync(UserRoles.Admin);
            Assert.Single(admins);
            Assert.Equal("preexisting.admin@example.test", admins[0].Email);

            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var state = await db.AdminBootstrapStates.SingleAsync(s => s.Id == 1);
            Assert.True(state.IsCompleted);
            Assert.Equal("ExistingAdminDetected", state.CompletionSource);
        }
    }

    [Fact]
    public async Task Missing_or_invalid_initial_credentials_fail_safely()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using var scope = host.Services.CreateScope();
        var missingSvc = CreateBootstrapService(scope.ServiceProvider, new AdminBootstrapOptions());
        await Assert.ThrowsAsync<AdminBootstrapException>(() => missingSvc.EnsureInitialAdminOnStartupAsync());

        var weakSvc = CreateBootstrapService(scope.ServiceProvider, new AdminBootstrapOptions
        {
            Email = "weak.admin@example.test",
            FullName = "Weak Admin",
            Password = "weak",
        });
        var ex = await Assert.ThrowsAsync<AdminBootstrapException>(() => weakSvc.EnsureInitialAdminOnStartupAsync());
        Assert.DoesNotContain("weak", ex.Message, StringComparison.OrdinalIgnoreCase);

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Empty(await users.GetUsersInRoleAsync(UserRoles.Admin));
    }

    [Fact]
    public async Task Deleted_admin_after_completed_setup_does_not_auto_recreate_and_cli_recovers_only_when_absent()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var opts = new AdminBootstrapOptions
        {
            Email = "initial.admin@example.test",
            FullName = "Initial Admin",
            Password = "Initial!Pass123",
        };

        using (var scope = host.Services.CreateScope())
        {
            await CreateBootstrapService(scope.ServiceProvider, opts).EnsureInitialAdminOnStartupAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = (await users.FindByEmailAsync("initial.admin@example.test"))!;
            Assert.True((await users.DeleteAsync(admin)).Succeeded);
        }

        // Startup refuses to auto-recreate
        using (var scope = host.Services.CreateScope())
        {
            var svc = CreateBootstrapService(scope.ServiceProvider, opts);
            await Assert.ThrowsAsync<AdminRecoveryRequiredException>(() => svc.EnsureInitialAdminOnStartupAsync());
        }

        // CLI rejects --password command-line flag
        var badOutput = new StringWriter();
        var badExit = await AdminCliRunner.RunAsync(
            host.Services,
            ["admin", "recover", "--email", "rec@example.test", "--name", "Rec", "--password", "Plain!123"],
            stdoutOverride: badOutput);
        Assert.Equal(1, badExit);

        // CLI recovery succeeds when no Admin exists
        var outWriter = new StringWriter();
        var exitCode = await AdminCliRunner.RunAsync(
            host.Services,
            ["admin", "recover", "--email", "recovered.admin@example.test", "--name", "Recovered Admin", "--password-stdin"],
            stdinOverride: new StringReader("Recovered!Pass123\n"),
            stdoutOverride: outWriter);
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Recovered!Pass123", outWriter.ToString());

        // Recovered Admin can log in & access Admin endpoint; Student/Teacher cannot
        var recToken = await AuthFlowTests.Login(client, "recovered.admin@example.test", "Recovered!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", recToken.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/teachers/pending")).StatusCode);

        await AuthFlowTests.RegisterAndVerify(client, host, "student-check@example.test");
        var stuToken = await AuthFlowTests.Login(client, "student-check@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", stuToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/teachers/pending")).StatusCode);

        // Refuses recovery while an Admin still exists (even if suspended/locked)
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = (await users.FindByEmailAsync("recovered.admin@example.test"))!;
            admin.SuspendedAtUtc = DateTimeOffset.UtcNow;
            await users.SetLockoutEndDateAsync(admin, DateTimeOffset.UtcNow.AddHours(1));
        }

        var refuseWriter = new StringWriter();
        var refuseExit = await AdminCliRunner.RunAsync(
            host.Services,
            ["admin", "recover", "--email", "dup.admin@example.test", "--name", "Dup Admin", "--password-stdin"],
            stdinOverride: new StringReader("Duplicate!Pass123\n"),
            stdoutOverride: refuseWriter);
        Assert.Equal(2, refuseExit);
        Assert.Contains("Refusing recovery", refuseWriter.ToString());

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var recAudit = await db.AuditLogs.SingleOrDefaultAsync(a => a.ActionType == "AdminCli:RecoveryCreated");
            Assert.NotNull(recAudit);
            Assert.DoesNotContain("Recovered!Pass123", recAudit!.Description);
        }
    }

    [Fact]
    public async Task Cli_repair_and_password_reset_restore_access_and_revoke_prior_sessions()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using (var scope = host.Services.CreateScope())
        {
            await CreateBootstrapService(scope.ServiceProvider, new AdminBootstrapOptions
            {
                Email = "repair.admin@example.test",
                FullName = "Repair Admin",
                Password = "Old!AdminPass123",
            }).EnsureInitialAdminOnStartupAsync();
        }

        var priorSession = await AuthFlowTests.Login(client, "repair.admin@example.test", "Old!AdminPass123");

        // Lock, suspend, and unconfirm email
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = (await users.FindByEmailAsync("repair.admin@example.test"))!;
            admin.IsActive = false;
            admin.SuspendedAtUtc = DateTimeOffset.UtcNow;
            admin.EmailConfirmed = false;
            await users.UpdateAsync(admin);
            await users.SetLockoutEndDateAsync(admin, DateTimeOffset.UtcNow.AddHours(1));
        }

        var repairOut = new StringWriter();
        var repairExit = await AdminCliRunner.RunAsync(
            host.Services,
            ["admin", "repair", "--email", "repair.admin@example.test", "--unlock", "--reactivate", "--confirm-email", "--reset-password", "--password-stdin"],
            stdinOverride: new StringReader("New!AdminPass456\n"),
            stdoutOverride: repairOut);
        Assert.Equal(0, repairExit);
        Assert.DoesNotContain("New!AdminPass456", repairOut.ToString());

        // Prior session is revoked
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", priorSession.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/teachers/pending")).StatusCode);

        // New password works
        var newSession = await AuthFlowTests.Login(client, "repair.admin@example.test", "New!AdminPass456");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newSession.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/teachers/pending")).StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var audit = await db.AuditLogs.SingleOrDefaultAsync(a => a.ActionType == "AdminCli:PasswordReset");
            Assert.NotNull(audit);
            Assert.DoesNotContain("New!AdminPass456", audit!.Description);
        }
    }

    [Fact]
    public async Task Concurrent_startup_bootstrap_creates_only_one_admin()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var opts = new AdminBootstrapOptions
        {
            Email = "concurrent.admin@example.test",
            FullName = "Concurrent Admin",
            Password = "Concurrent!Pass123",
        };

        await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var scope = host.Services.CreateScope();
            var svc = CreateBootstrapService(scope.ServiceProvider, opts);
            await svc.EnsureInitialAdminOnStartupAsync();
        }));

        using var verifyScope = host.Services.CreateScope();
        var users = verifyScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admins = await users.GetUsersInRoleAsync(UserRoles.Admin);
        Assert.Single(admins);
    }
}
