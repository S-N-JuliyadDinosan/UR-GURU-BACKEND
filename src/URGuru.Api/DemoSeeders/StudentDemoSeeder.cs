using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class StudentDemoSeeder(
    URGuruDbContext db,
    UserManager<ApplicationUser> userManager)
{
    public async Task SeedAsync(DemoSeedContext ctx, bool resetPasswords = false)
    {
        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var totalStudents = Math.Clamp(ctx.Options.StudentCount, 3, 200);

        for (var i = 1; i <= totalStudents; i++)
        {
            var (email, fullName, grade, medium, streamId, district, school, createdDaysAgo) = BuildStudentSpec(i);
            await SeedStudentRecordAsync(
                ctx,
                email,
                fullName,
                ctx.Options.StudentDemoPassword,
                grade,
                medium,
                streamId,
                district,
                school,
                now.AddDays(-createdDaysAgo),
                resetPasswords,
                ct);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<(ApplicationUser User, StudentProfile Profile, IReadOnlyList<Guid> SubjectIds)> SeedSingleStudentAsync(
        DemoSeedContext ctx,
        string email,
        string fullName,
        string password,
        bool resetPasswordIfExists = false)
    {
        var record = await SeedStudentRecordAsync(
            ctx,
            email.Trim(),
            string.IsNullOrWhiteSpace(fullName) ? "Tharshan Rajendran" : fullName.Trim(),
            password,
            grade: 12,
            medium: "Tamil",
            streamId: DemoSeedConstants.BioStreamId,
            district: "Jaffna",
            school: "Jaffna Hindu College",
            createdAtUtc: ctx.ReferenceNowUtc.AddDays(-14),
            resetPassword: resetPasswordIfExists,
            ctx.CancellationToken);

        await db.SaveChangesAsync(ctx.CancellationToken);
        return record;
    }

    private async Task<(ApplicationUser User, StudentProfile Profile, IReadOnlyList<Guid> SubjectIds)> SeedStudentRecordAsync(
        DemoSeedContext ctx,
        string email,
        string fullName,
        string password,
        int grade,
        string medium,
        Guid streamId,
        string district,
        string school,
        DateTimeOffset createdAtUtc,
        bool resetPassword,
        CancellationToken ct)
    {
        var user = await userManager.FindByEmailAsync(email);
        var userCreated = false;
        if (user is null)
        {
            var userId = DemoSeedConstants.GuidFor($"user:student:{email}");
            if (await db.Users.AnyAsync(u => u.Id == userId, ct))
            {
                userId = Guid.NewGuid();
            }

            user = new ApplicationUser
            {
                Id = userId,
                UserName = email,
                Email = email,
                FullName = fullName,
                EmailConfirmed = true,
                PhoneNumber = $"+9476{Math.Abs(email.GetHashCode()) % 10000000:D7}",
                PhoneNumberConfirmed = true,
                IsActive = true,
                CreatedAtUtc = createdAtUtc
            };

            var createRes = await userManager.CreateAsync(user, password);
            if (!createRes.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Failed to create demo student '{email}': {string.Join("; ", createRes.Errors.Select(e => e.Description))}");
            }

            userCreated = true;
        }
        else
        {
            var dirty = false;
            if (!user.EmailConfirmed) { user.EmailConfirmed = true; dirty = true; }
            if (!user.IsActive) { user.IsActive = true; dirty = true; }
            if (user.SuspendedAtUtc is not null) { user.SuspendedAtUtc = null; user.SuspensionReason = null; dirty = true; }
            if (dirty)
            {
                await userManager.UpdateAsync(user);
            }

            if (resetPassword)
            {
                if (await userManager.HasPasswordAsync(user))
                {
                    await userManager.RemovePasswordAsync(user);
                }

                await userManager.AddPasswordAsync(user, password);
            }
        }

        if (!await userManager.IsInRoleAsync(user, UserRoles.Student))
        {
            await userManager.AddToRoleAsync(user, UserRoles.Student);
        }

        ctx.Track("StudentUsers", user.Id, userCreated);

        var profile = await db.StudentProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        var profileCreated = false;
        if (profile is null)
        {
            var profileId = DemoSeedConstants.GuidFor($"profile:student:{email}");
            if (await db.StudentProfiles.AnyAsync(p => p.Id == profileId, ct))
            {
                profileId = Guid.NewGuid();
            }

            profile = new StudentProfile
            {
                Id = profileId,
                UserId = user.Id,
                Grade = grade,
                Medium = medium,
                StreamId = streamId,
                School = school,
                District = district,
                CreatedAtUtc = createdAtUtc,
                UpdatedAtUtc = createdAtUtc.AddMinutes(10)
            };
            db.StudentProfiles.Add(profile);
            profileCreated = true;
        }

        ctx.Track("StudentProfiles", profile.Id, profileCreated);

        var streamSubjects = streamId == DemoSeedConstants.BioStreamId
            ? new[] { DemoSeedConstants.BioSubjectId, DemoSeedConstants.ChemSubjectId, DemoSeedConstants.PhysSubjectId }
            : new[] { DemoSeedConstants.CmathSubjectId, DemoSeedConstants.ChemSubjectId, DemoSeedConstants.PhysSubjectId };

        var existingSubjectIds = await db.StudentSubjects
            .Where(ss => ss.StudentProfileId == profile.Id)
            .Select(ss => ss.SubjectId)
            .ToListAsync(ct);

        foreach (var subjectId in streamSubjects.Where(id => ctx.SubjectsById.ContainsKey(id) && !existingSubjectIds.Contains(id)))
        {
            var ss = new StudentSubject
            {
                Id = DemoSeedConstants.GuidFor($"student-subject:{profile.Id:N}:{subjectId:N}"),
                StudentProfileId = profile.Id,
                SubjectId = subjectId,
                EnrolledAtUtc = createdAtUtc.AddMinutes(5)
            };
            db.StudentSubjects.Add(ss);
            ctx.Track("StudentSubjects", ss.Id, true);
        }

        var tuple = (user, profile, (IReadOnlyList<Guid>)streamSubjects);
        ctx.Students.Add(tuple);
        return tuple;
    }

    private static (string Email, string FullName, int Grade, string Medium, Guid StreamId, string District, string School, int CreatedDaysAgo)
        BuildStudentSpec(int index)
    {
        if (index == 1)
        {
            return (DemoSeedConstants.StudentDemoEmail, "Tharshan Rajendran", 12, "Tamil",
                DemoSeedConstants.BioStreamId, "Jaffna", "Jaffna Hindu College", 60);
        }

        if (index == 2)
        {
            return (DemoSeedConstants.StudentNewEmail, "Senuri Wickramasinghe", 12, "Sinhala",
                DemoSeedConstants.MathsStreamId, "Colombo", "Visakha Vidyalaya Colombo", 1);
        }

        if (index == 3)
        {
            return (DemoSeedConstants.StudentXactEmail, "Aadhil Farook", 13, "English",
                DemoSeedConstants.BioStreamId, "Colombo", "St. Thomas' College Mount Lavinia", 75);
        }

        var medium = DemoSeedConstants.SupportedMediums[(index - 1) % 3];
        var grade = index % 2 == 0 ? 13 : 12;
        var streamId = index % 2 == 0 ? DemoSeedConstants.MathsStreamId : DemoSeedConstants.BioStreamId;
        var district = DemoSeedConstants.SriLankanDistricts[(index - 1) % DemoSeedConstants.SriLankanDistricts.Count];
        var schools = DemoSeedConstants.SchoolsByMedium[medium];
        var school = schools[(index - 1) % schools.Length];

        var (first, last) = medium switch
        {
            "Tamil" => (
                DemoSeedConstants.StudentFirstNamesTamil[(index - 1) % DemoSeedConstants.StudentFirstNamesTamil.Length],
                DemoSeedConstants.StudentLastNamesTamil[(index / 3) % DemoSeedConstants.StudentLastNamesTamil.Length]),
            "Sinhala" => (
                DemoSeedConstants.StudentFirstNamesSinhala[(index - 1) % DemoSeedConstants.StudentFirstNamesSinhala.Length],
                DemoSeedConstants.StudentLastNamesSinhala[(index / 3) % DemoSeedConstants.StudentLastNamesSinhala.Length]),
            _ => (
                DemoSeedConstants.StudentFirstNamesEnglish[(index - 1) % DemoSeedConstants.StudentFirstNamesEnglish.Length],
                DemoSeedConstants.StudentLastNamesEnglish[(index / 3) % DemoSeedConstants.StudentLastNamesEnglish.Length])
        };

        var email = $"student{index:D2}.demo@example.com";
        return (email, $"{first} {last}", grade, medium, streamId, district, school, 5 + (index % 55));
    }
}
