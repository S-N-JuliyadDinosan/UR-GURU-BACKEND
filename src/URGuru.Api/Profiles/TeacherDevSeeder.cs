using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Profiles;

public sealed record TeacherSeedResult(
    int ExitCode,
    string Message,
    Guid? TeacherUserId = null,
    Guid? TeacherProfileId = null,
    Guid? ClassId = null,
    Guid? BatchId = null);

public sealed class TeacherDevSeeder(
    URGuruDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<ApplicationRole> roles,
    IHostEnvironment environment,
    IClock clock,
    ILogger<TeacherDevSeeder> logger)
{
    public const string DefaultEmail = "teacher.swagger@urguru.lk";
    public const string DefaultPassword = "Teacher@123";
    public const string DefaultFullName = "Swagger Test Teacher";

    private static readonly Guid BiologySubjectId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid ChemistrySubjectId = Guid.Parse("66666666-6666-6666-6666-666666666662");

    public async Task<TeacherSeedResult> SeedApprovedTeacherAsync(
        string? email = null,
        string? fullName = null,
        string? password = null,
        bool resetPasswordIfExists = false,
        CancellationToken ct = default)
    {
        if (!environment.IsDevelopment())
        {
            return new TeacherSeedResult(1, "Development teacher seeding is permitted only in the Development environment.");
        }

        if (!await roles.RoleExistsAsync(UserRoles.Teacher))
        {
            return new TeacherSeedResult(1, "Teacher identity role seed is missing. Apply database migrations first.");
        }

        var normalizedEmail = string.IsNullOrWhiteSpace(email) ? DefaultEmail : email.Trim();
        var displayName = string.IsNullOrWhiteSpace(fullName) ? DefaultFullName : fullName.Trim();
        var rawPassword = string.IsNullOrWhiteSpace(password) ? DefaultPassword : password;
        var now = clock.UtcNow;

        var user = await users.FindByEmailAsync(normalizedEmail);
        var createdUser = false;

        if (user is null)
        {
            user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                Email = normalizedEmail,
                UserName = normalizedEmail,
                FullName = displayName,
                EmailConfirmed = true,
                PhoneNumber = "+94770000001",
                PhoneNumberConfirmed = true,
                IsActive = true,
                CreatedAtUtc = now,
            };

            var createRes = await users.CreateAsync(user, rawPassword);
            if (!createRes.Succeeded)
            {
                var err = string.Join("; ", createRes.Errors.Select(e => e.Description));
                return new TeacherSeedResult(1, $"Failed to create teacher user '{normalizedEmail}': {err}");
            }

            createdUser = true;
        }
        else
        {
            var changed = false;
            if (!user.EmailConfirmed) { user.EmailConfirmed = true; changed = true; }
            if (!user.IsActive) { user.IsActive = true; changed = true; }
            if (user.SuspendedAtUtc is not null) { user.SuspendedAtUtc = null; user.SuspensionReason = null; changed = true; }
            if (changed)
            {
                await users.UpdateAsync(user);
            }

            if (resetPasswordIfExists)
            {
                var resetToken = await users.GeneratePasswordResetTokenAsync(user);
                var resetRes = await users.ResetPasswordAsync(user, resetToken, rawPassword);
                if (!resetRes.Succeeded)
                {
                    var err = string.Join("; ", resetRes.Errors.Select(e => e.Description));
                    return new TeacherSeedResult(1, $"Failed to reset password for '{normalizedEmail}': {err}");
                }
            }
        }

        if (!await users.IsInRoleAsync(user, UserRoles.Teacher))
        {
            var roleRes = await users.AddToRoleAsync(user, UserRoles.Teacher);
            if (!roleRes.Succeeded)
            {
                var err = string.Join("; ", roleRes.Errors.Select(e => e.Description));
                return new TeacherSeedResult(1, $"Failed to assign Teacher role: {err}");
            }
        }

        var profile = await db.TeacherProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        if (profile is null)
        {
            var adminUser = (await users.GetUsersInRoleAsync(UserRoles.Admin))
                .OrderBy(a => a.CreatedAtUtc)
                .FirstOrDefault();

            profile = new TeacherProfile
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Headline = "A/L Biology & Chemistry Lecturer",
                Bio = "Seeded development teacher account for local testing and Swagger verification.",
                NicNumber = "199012345678",
                ContactNumber = "+94770000001",
                DistrictCity = "Colombo",
                NicCheckStatus = "Passed",
                PossibleNicDuplicate = false,
                ApplicationStage = "Approved",
                CurrentOccupation = "Lecturer",
                TeachingMedium = "Tamil",
                ApplicationVersion = 1,
                VerificationStatus = VerificationStatus.Approved,
                VerifiedAtUtc = now,
                VerifiedByAdminId = adminUser?.Id,
                IsPublished = true,
                PublishedAtUtc = now,
                CreatedAtUtc = now,
            };
            db.TeacherProfiles.Add(profile);
            await db.SaveChangesAsync(ct);
        }
        else if (profile.VerificationStatus != VerificationStatus.Approved || !profile.IsPublished)
        {
            profile.VerificationStatus = VerificationStatus.Approved;
            profile.ApplicationStage = "Approved";
            profile.VerifiedAtUtc ??= now;
            profile.IsPublished = true;
            profile.PublishedAtUtc ??= now;
            profile.UpdatedAtUtc = now;
            await db.SaveChangesAsync(ct);
        }

        var activeSubjects = await db.Subjects
            .AsNoTracking()
            .Where(s => s.IsActive && (s.Id == BiologySubjectId || s.Id == ChemistrySubjectId))
            .Select(s => s.Id)
            .ToListAsync(ct);

        var existingSubjectIds = await db.TeacherApplicationSubjects
            .AsNoTracking()
            .Where(s => s.TeacherProfileId == profile.Id)
            .Select(s => s.SubjectId)
            .ToListAsync(ct);

        var addedSubjects = false;
        foreach (var subjectId in activeSubjects.Where(id => !existingSubjectIds.Contains(id)))
        {
            db.TeacherApplicationSubjects.Add(new TeacherApplicationSubject
            {
                TeacherProfileId = profile.Id,
                SubjectId = subjectId,
            });
            addedSubjects = true;
        }
        if (addedSubjects)
        {
            await db.SaveChangesAsync(ct);
        }

        var classOffering = await db.ClassOfferings
            .Include(c => c.ClassBatches)
            .FirstOrDefaultAsync(c => c.TeacherProfileId == profile.Id, ct);

        if (classOffering is null)
        {
            classOffering = new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = profile.Id,
                Title = "A/L Biology Live Batch (Dev Seed)",
                Description = "Seeded Biology theory and revision live class for local development.",
                Grade = 12,
                Medium = "Tamil",
                Status = ClassStatus.Published,
                CreatedAtUtc = now,
            };

            if (activeSubjects.Contains(BiologySubjectId))
            {
                classOffering.ClassSubjects.Add(new ClassSubject
                {
                    ClassOfferingId = classOffering.Id,
                    SubjectId = BiologySubjectId,
                });
            }
            else if (activeSubjects.Count > 0)
            {
                classOffering.ClassSubjects.Add(new ClassSubject
                {
                    ClassOfferingId = classOffering.Id,
                    SubjectId = activeSubjects[0],
                });
            }

            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var batch = new ClassBatch
            {
                Id = Guid.NewGuid(),
                ClassOfferingId = classOffering.Id,
                BatchName = "Dev Seed Batch 1",
                Capacity = 20,
                Status = BatchStatus.Ongoing,
                StartsOn = today.AddDays(-7),
                EndsOn = today.AddDays(60),
                CreatedAtUtc = now,
            };
            classOffering.ClassBatches.Add(batch);

            db.ClassOfferings.Add(classOffering);
            await db.SaveChangesAsync(ct);
        }

        var firstBatch = classOffering.ClassBatches.OrderBy(b => b.CreatedAtUtc).FirstOrDefault();
        logger.LogInformation(
            "Development teacher seed ready: Email={Email}, Created={Created}, TeacherProfileId={ProfileId}, BatchId={BatchId}",
            user.Email, createdUser, profile.Id, firstBatch?.Id);

        return new TeacherSeedResult(
            0,
            $"Teacher seed ready: Email={user.Email}, TeacherUserId={user.Id}, TeacherProfileId={profile.Id}, ClassId={classOffering.Id}, BatchId={firstBatch?.Id}",
            user.Id,
            profile.Id,
            classOffering.Id,
            firstBatch?.Id);
    }
}

public static class TeacherDevSeedCli
{
    public static bool IsSeedCommand(string[] args) =>
        args.Length > 0 && string.Equals(args[0], "seed-teacher", StringComparison.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(
        IServiceProvider services,
        string[] args,
        TextWriter? stdoutOverride = null,
        CancellationToken ct = default)
    {
        var stdout = stdoutOverride ?? Console.Out;
        var email = GetOption(args, "--email");
        var name = GetOption(args, "--name");
        var resetPassword = args.Any(a => string.Equals(a, "--reset-password", StringComparison.OrdinalIgnoreCase));

        using var scope = services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<TeacherDevSeeder>();
        var result = await seeder.SeedApprovedTeacherAsync(
            email: email,
            fullName: name,
            password: TeacherDevSeeder.DefaultPassword,
            resetPasswordIfExists: resetPassword,
            ct: ct);

        await stdout.WriteLineAsync(result.Message);
        return result.ExitCode;
    }

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                return args[i + 1];
            }

            if (args[i].StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
            {
                return args[i][(name.Length + 1)..];
            }
        }
        return null;
    }
}
