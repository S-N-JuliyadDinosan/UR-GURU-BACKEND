using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Profiles;

public sealed record StudentSeedResult(
    int ExitCode,
    string Message,
    Guid? StudentUserId = null,
    Guid? StudentProfileId = null,
    Guid? BatchId = null,
    Guid? EnrollmentId = null);

public sealed class StudentDevSeeder
{
    public const string DefaultEmail = "student.swagger@urguru.lk";
    public const string DefaultPassword = "Student@123";
    public const string DefaultFullName = "Swagger Test Student";

    private static readonly Guid BioStreamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid DefaultStudentUserId = Guid.Parse("88881111-1111-1111-1111-111111111111");
    private static readonly Guid DefaultStudentProfileId = Guid.Parse("88882222-2222-2222-2222-222222222222");
    private static readonly Guid DefaultEnrollmentId = Guid.Parse("88883333-3333-3333-3333-333333333333");

    private readonly URGuruDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IHostEnvironment _environment;
    private readonly TeacherDevSeeder _teacherDevSeeder;

    public StudentDevSeeder(
        URGuruDbContext db,
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        IHostEnvironment environment,
        TeacherDevSeeder teacherDevSeeder)
    {
        _db = db;
        _userManager = userManager;
        _roleManager = roleManager;
        _environment = environment;
        _teacherDevSeeder = teacherDevSeeder;
    }

    /// <summary>
    /// Idempotently seeds a confirmed, active Student user, StudentProfile, curriculum subjects,
    /// and an active batch enrollment in Development only.
    /// </summary>
    public async Task<StudentSeedResult> SeedStudentAsync(
        string? email = null,
        string? fullName = null,
        string? password = null,
        Guid? batchId = null,
        bool resetPasswordIfExists = false,
        CancellationToken ct = default)
    {
        if (!_environment.IsDevelopment())
        {
            return new StudentSeedResult(
                1,
                "Student dev seeder can only run in the Development environment.");
        }

        if (!await _roleManager.RoleExistsAsync(UserRoles.Student))
        {
            return new StudentSeedResult(
                1,
                $"Required role '{UserRoles.Student}' does not exist. Apply migrations and seed roles first.");
        }

        var targetEmail = string.IsNullOrWhiteSpace(email) ? DefaultEmail : email.Trim();
        var targetName = string.IsNullOrWhiteSpace(fullName) ? DefaultFullName : fullName.Trim();
        var targetPassword = string.IsNullOrWhiteSpace(password) ? DefaultPassword : password;
        var isDefault = string.Equals(targetEmail, DefaultEmail, StringComparison.OrdinalIgnoreCase);
        var now = DateTimeOffset.UtcNow;

        var user = await EnsureStudentUserAsync(
            targetEmail,
            targetName,
            targetPassword,
            isDefault,
            resetPasswordIfExists,
            now);

        if (user.Error is not null)
        {
            return new StudentSeedResult(1, user.Error);
        }

        var studentUser = user.User!;
        var (profile, profileError) = await EnsureStudentProfileAsync(studentUser.Id, isDefault, now, ct);
        if (profileError is not null)
        {
            return new StudentSeedResult(1, profileError, studentUser.Id);
        }

        await EnsureStudentSubjectsAsync(profile!.Id, now, ct);
        await _db.SaveChangesAsync(ct);

        var batchResult = await ResolveActiveBatchAsync(batchId, ct);
        if (batchResult.Error is not null)
        {
            return new StudentSeedResult(1, batchResult.Error, studentUser.Id, profile.Id);
        }

        var targetBatch = batchResult.Batch!;
        var enrollment = await EnsureActiveEnrollmentAsync(profile.Id, targetBatch.Id, isDefault, now, ct);
        await _db.SaveChangesAsync(ct);

        var classTitle = targetBatch.ClassOffering?.Title ?? "Class Batch";
        return new StudentSeedResult(
            0,
            $"Development student '{targetEmail}' is ready and actively enrolled in '{classTitle}' batch ({targetBatch.Id}).",
            studentUser.Id,
            profile.Id,
            targetBatch.Id,
            enrollment.Id);
    }

    private async Task<(ApplicationUser? User, string? Error)> EnsureStudentUserAsync(
        string targetEmail,
        string targetName,
        string targetPassword,
        bool isDefault,
        bool resetPasswordIfExists,
        DateTimeOffset now)
    {
        var user = await _userManager.FindByEmailAsync(targetEmail);
        if (user is null)
        {
            var userId = isDefault && !await _db.Users.AnyAsync(u => u.Id == DefaultStudentUserId)
                ? DefaultStudentUserId
                : Guid.NewGuid();

            user = new ApplicationUser
            {
                Id = userId,
                UserName = targetEmail,
                Email = targetEmail,
                FullName = targetName,
                EmailConfirmed = true,
                PhoneNumberConfirmed = true,
                IsActive = true,
                CreatedAtUtc = now
            };

            var createResult = await _userManager.CreateAsync(user, targetPassword);
            if (!createResult.Succeeded)
            {
                return (null, $"Failed to create student user '{targetEmail}': {FormatErrors(createResult)}");
            }
        }
        else
        {
            user.EmailConfirmed = true;
            user.PhoneNumberConfirmed = true;
            user.IsActive = true;
            user.SuspendedAtUtc = null;
            user.SuspensionReason = null;
            if (string.IsNullOrWhiteSpace(user.FullName))
            {
                user.FullName = targetName;
            }

            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                return (null, $"Failed to update student user '{targetEmail}': {FormatErrors(updateResult)}");
            }

            if (resetPasswordIfExists)
            {
                if (await _userManager.HasPasswordAsync(user))
                {
                    var removeResult = await _userManager.RemovePasswordAsync(user);
                    if (!removeResult.Succeeded)
                    {
                        return (null, $"Failed to clear existing password for '{targetEmail}': {FormatErrors(removeResult)}");
                    }
                }

                var addResult = await _userManager.AddPasswordAsync(user, targetPassword);
                if (!addResult.Succeeded)
                {
                    return (null, $"Failed to set password for '{targetEmail}': {FormatErrors(addResult)}");
                }
            }
        }

        if (!await _userManager.IsInRoleAsync(user, UserRoles.Student))
        {
            var roleResult = await _userManager.AddToRoleAsync(user, UserRoles.Student);
            if (!roleResult.Succeeded)
            {
                return (null, $"Failed to assign '{UserRoles.Student}' role to '{targetEmail}': {FormatErrors(roleResult)}");
            }
        }

        return (user, null);
    }

    private async Task<(StudentProfile? Profile, string? Error)> EnsureStudentProfileAsync(
        Guid userId,
        bool isDefault,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var profile = await _db.StudentProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is not null)
        {
            return (profile, null);
        }

        var streamId = await _db.Streams
            .Where(s => s.Id == BioStreamId || s.Code == "BIO")
            .Select(s => s.Id)
            .FirstOrDefaultAsync(ct);

        if (streamId == Guid.Empty)
        {
            streamId = await _db.Streams
                .Where(s => s.IsActive)
                .Select(s => s.Id)
                .FirstOrDefaultAsync(ct);
        }

        if (streamId == Guid.Empty)
        {
            return (null, "No active academic stream found in catalog. Seed streams before running student dev seeder.");
        }

        var profileId = isDefault && !await _db.StudentProfiles.AnyAsync(p => p.Id == DefaultStudentProfileId, ct)
            ? DefaultStudentProfileId
            : Guid.NewGuid();

        profile = new StudentProfile
        {
            Id = profileId,
            UserId = userId,
            Grade = 12,
            Medium = "Tamil",
            StreamId = streamId,
            School = "Jaffna Hindu College",
            District = "Jaffna",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.StudentProfiles.Add(profile);
        return (profile, null);
    }

    private async Task EnsureStudentSubjectsAsync(Guid studentProfileId, DateTimeOffset now, CancellationToken ct)
    {
        if (await _db.StudentSubjects.AnyAsync(ss => ss.StudentProfileId == studentProfileId, ct))
        {
            return;
        }

        var subjectIds = await _db.Subjects
            .Where(s => s.IsActive && (s.Code == "BIO" || s.Code == "CHEM" || s.Code == "PHYS"))
            .OrderBy(s => s.Code)
            .Select(s => s.Id)
            .ToListAsync(ct);

        foreach (var subjectId in subjectIds)
        {
            _db.StudentSubjects.Add(new StudentSubject
            {
                Id = Guid.NewGuid(),
                StudentProfileId = studentProfileId,
                SubjectId = subjectId,
                EnrolledAtUtc = now
            });
        }
    }

    private async Task<(ClassBatch? Batch, string? Error)> ResolveActiveBatchAsync(Guid? batchId, CancellationToken ct)
    {
        if (batchId.HasValue)
        {
            var explicitBatch = await _db.ClassBatches
                .Include(b => b.ClassOffering)
                .FirstOrDefaultAsync(b => b.Id == batchId.Value, ct);

            if (explicitBatch is null)
            {
                return (null, $"Batch '{batchId.Value}' was not found.");
            }

            if (explicitBatch.ClassOffering.Status == ClassStatus.Archived ||
                explicitBatch.Status is BatchStatus.Cancelled or BatchStatus.Completed)
            {
                return (null, $"Batch '{batchId.Value}' is not active for student enrollment (Status: {explicitBatch.Status}, ClassStatus: {explicitBatch.ClassOffering.Status}).");
            }

            return (explicitBatch, null);
        }

        var activeBatch = await FindFirstActiveBatchAsync(ct);
        if (activeBatch is not null)
        {
            return (activeBatch, null);
        }

        var teacherSeed = await _teacherDevSeeder.SeedApprovedTeacherAsync();
        if (teacherSeed.ExitCode != 0)
        {
            return (null, $"No active batch exists and seeding the default teacher batch failed: {teacherSeed.Message}");
        }

        activeBatch = teacherSeed.BatchId.HasValue
            ? await _db.ClassBatches.Include(b => b.ClassOffering).FirstOrDefaultAsync(b => b.Id == teacherSeed.BatchId.Value, ct)
            : await FindFirstActiveBatchAsync(ct);

        return activeBatch is null
            ? (null, "Unable to locate or create an active batch for student enrollment.")
            : (activeBatch, null);
    }

    private Task<ClassBatch?> FindFirstActiveBatchAsync(CancellationToken ct)
    {
        return _db.ClassBatches
            .Include(b => b.ClassOffering)
            .Where(b =>
                b.ClassOffering.Status == ClassStatus.Published &&
                (b.Status == BatchStatus.Ongoing || b.Status == BatchStatus.Scheduled))
            .OrderByDescending(b => b.Status == BatchStatus.Ongoing)
            .ThenBy(b => b.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<Enrollment> EnsureActiveEnrollmentAsync(
        Guid studentProfileId,
        Guid batchId,
        bool isDefault,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var enrollment = await _db.Enrollments
            .FirstOrDefaultAsync(e => e.StudentId == studentProfileId && e.BatchId == batchId, ct);

        if (enrollment is null)
        {
            var enrollmentId = isDefault && !await _db.Enrollments.AnyAsync(e => e.Id == DefaultEnrollmentId, ct)
                ? DefaultEnrollmentId
                : Guid.NewGuid();

            enrollment = new Enrollment
            {
                Id = enrollmentId,
                StudentId = studentProfileId,
                BatchId = batchId,
                Status = EnrollmentStatus.Active,
                AccessStartsAtUtc = now.AddDays(-1),
                AccessEndsAtUtc = now.AddDays(60),
                EnrolledAtUtc = now,
                UpdatedAtUtc = now
            };

            _db.Enrollments.Add(enrollment);
            return enrollment;
        }

        if (enrollment.Status != EnrollmentStatus.Active ||
            enrollment.AccessStartsAtUtc > now ||
            (enrollment.AccessEndsAtUtc.HasValue && enrollment.AccessEndsAtUtc.Value <= now))
        {
            enrollment.Status = EnrollmentStatus.Active;
            enrollment.AccessStartsAtUtc = now.AddDays(-1);
            enrollment.AccessEndsAtUtc = now.AddDays(60);
            enrollment.UpdatedAtUtc = now;
        }

        return enrollment;
    }

    private static string FormatErrors(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(e => e.Description));
}

public static class StudentDevSeedCli
{
    public static bool IsSeedCommand(string[] args) =>
        args.Length > 0 && string.Equals(args[0], "seed-student", StringComparison.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        string? email = null;
        string? fullName = null;
        Guid? batchId = null;
        var resetPassword = false;

        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is "--help" or "-h")
            {
                PrintUsage();
                return 0;
            }

            if (arg == "--reset-password")
            {
                resetPassword = true;
                continue;
            }

            if (arg == "--email" && i + 1 < args.Length)
            {
                email = args[++i];
                continue;
            }

            if (arg == "--name" && i + 1 < args.Length)
            {
                fullName = args[++i];
                continue;
            }

            if (arg == "--batch-id" && i + 1 < args.Length)
            {
                if (!Guid.TryParse(args[++i], out var parsedBatchId))
                {
                    Console.Error.WriteLine($"Invalid --batch-id value '{args[i]}'. Expected a valid GUID.");
                    return 1;
                }

                batchId = parsedBatchId;
                continue;
            }

            Console.Error.WriteLine($"Unknown or incomplete argument '{arg}'.");
            PrintUsage();
            return 1;
        }

        await using var scope = services.CreateAsyncScope();
        var seeder = scope.ServiceProvider.GetRequiredService<StudentDevSeeder>();
        var result = await seeder.SeedStudentAsync(
            email: email,
            fullName: fullName,
            batchId: batchId,
            resetPasswordIfExists: resetPassword);

        if (result.ExitCode != 0)
        {
            Console.Error.WriteLine(result.Message);
            return result.ExitCode;
        }

        Console.WriteLine(result.Message);
        Console.WriteLine($"Email: {(string.IsNullOrWhiteSpace(email) ? StudentDevSeeder.DefaultEmail : email)}");
        Console.WriteLine($"StudentUserId: {result.StudentUserId}");
        Console.WriteLine($"StudentProfileId: {result.StudentProfileId}");
        Console.WriteLine($"BatchId: {result.BatchId}");
        Console.WriteLine($"EnrollmentId: {result.EnrollmentId}");
        return 0;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Usage: dotnet run --project src/URGuru.Api -- seed-student [options]");
        Console.WriteLine("Options:");
        Console.WriteLine($"  --email <email>       Student email (default: {StudentDevSeeder.DefaultEmail})");
        Console.WriteLine($"  --name <fullName>     Student full name (default: {StudentDevSeeder.DefaultFullName})");
        Console.WriteLine("  --batch-id <guid>     Optional active BatchId to enroll the student in");
        Console.WriteLine("  --reset-password      Reset existing student password back to the dev default");
    }
}
