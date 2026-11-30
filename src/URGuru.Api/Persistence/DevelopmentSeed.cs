using Microsoft.AspNetCore.Identity;
using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Identity;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Persistence;

/// <summary>
/// Demo data for the Development in-memory database (Database:UseInMemory=true) only.
/// Credentials below are local-only and never created against SQL Server.
/// </summary>
public static class DevelopmentSeed
{
    public const string Password = "Dev!Pass123";

    public static async Task RunAsync(IServiceProvider services, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        await db.Database.EnsureCreatedAsync();
        if (await db.Users.AnyAsync()) return;
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        async Task<ApplicationUser> User(string email, string name, string role)
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(), UserName = email, Email = email, FullName = name, EmailConfirmed = true,
                IsActive = true, SecurityStamp = Guid.NewGuid().ToString()
            };
            var created = await users.CreateAsync(user, Password);
            if (!created.Succeeded) throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(user, role);
            return user;
        }

        var admin = await User("admin@urguru.local", "Dev Admin", UserRoles.Admin);
        // Dev only: the admin can also run the HR interview step so the whole verification flow is testable.
        await users.AddToRoleAsync(admin, UserRoles.Hr);
        var teacherUser = await User("teacher@urguru.local", "Dev Teacher", UserRoles.Teacher);
        var studentUser = await User("student@urguru.local", "Dev Student", UserRoles.Student);
        var now = DateTimeOffset.UtcNow;

        var teacher = new TeacherProfile
        {
            Id = Guid.NewGuid(), UserId = teacherUser.Id, Headline = "A/L Chemistry teacher",
            Bio = "Development seed teacher.", NicNumber = "911111111V", TeachingMedium = "Tamil",
            ApplicationStage = "Approved", VerificationStatus = VerificationStatus.Approved, VerifiedAtUtc = now,
            VerifiedByAdminId = admin.Id, ApplicationSubmittedAtUtc = now
        };
        db.TeacherProfiles.Add(teacher);
        db.StudentProfiles.Add(new StudentProfile
        {
            Id = Guid.NewGuid(), UserId = studentUser.Id, Grade = 12, Medium = "Tamil",
            StreamId = Guid.Parse("44444444-4444-4444-4444-444444444444"), School = "Dev School", District = "Jaffna"
        });
        db.PricingPolicies.Add(new PricingPolicy
        {
            Id = Guid.NewGuid(), HourlyRate = 1500m, CommissionPercentage = 20m, MaximumBatchCapacity = 20,
            EffectiveFromUtc = now.AddDays(-1), IsActive = true, CreatedByAdminId = admin.Id
        });

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var cls = new ClassOffering
        {
            Id = Guid.NewGuid(), TeacherProfileId = teacher.Id, Title = "Organic Chemistry Revision", Grade = 12,
            Medium = "Tamil", Description = "Development seed class.", Status = ClassStatus.Published
        };
        cls.ClassSubjects.Add(new ClassSubject { ClassOfferingId = cls.Id,
            SubjectId = Guid.Parse("66666666-6666-6666-6666-666666666662") });
        var batch = new ClassBatch
        {
            Id = Guid.NewGuid(), ClassOfferingId = cls.Id, BatchName = "Weekend Batch", Capacity = 20,
            Status = BatchStatus.Scheduled, StartsOn = today.AddDays(1), EndsOn = today.AddDays(60)
        };
        batch.BatchSchedules.Add(new BatchSchedule
        {
            Id = Guid.NewGuid(), BatchId = batch.Id, DayOfWeek = DayOfWeek.Saturday,
            StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(11, 0), EffectiveFrom = today.AddDays(1)
        });
        cls.ClassBatches.Add(batch);
        db.ClassOfferings.Add(cls);
        await db.SaveChangesAsync();
        await SeedApplicantsAsync(scope.ServiceProvider, db, User, admin.Id);

        logger.LogWarning("In-memory DEVELOPMENT database seeded. Logins (password {Password}): " +
            "admin@urguru.local (Admin + HR), teacher@urguru.local, student@urguru.local, " +
            "applicant1@urguru.local (awaiting pre-check), applicant2@urguru.local (awaiting final review)", Password);
    }

    /// <summary>
    /// Idempotent development top-up run on every start: subjects without a current syllabus get a placeholder
    /// version, because class creation and /curriculum/subjects require one and no syllabus data is loaded yet.
    /// </summary>
    public static async Task EnsureReferenceDataAsync(IServiceProvider services, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var missing = await db.Subjects.Where(s => s.IsActive && !s.SyllabusVersions.Any(v => v.IsCurrent))
            .Select(s => s.Id).ToListAsync();
        foreach (var subjectId in missing)
            db.SyllabusVersions.Add(new URGuru.Modules.Catalog.Domain.SyllabusVersion
            {
                Id = Guid.NewGuid(), SubjectId = subjectId, VersionName = "2019 Revised Curriculum (dev placeholder)",
                EffectiveYear = 2019, IsCurrent = true
            });
        if (missing.Count == 0) return;
        await db.SaveChangesAsync();
        logger.LogWarning("Added placeholder current syllabus versions for {Count} subjects (development only).", missing.Count);
    }

    /// <summary>Two tutor applicants with placeholder NIC/face images: one awaiting pre-check, one awaiting final review.</summary>
    private static async Task SeedApplicantsAsync(IServiceProvider services, URGuruDbContext db,
        Func<string, string, string, Task<ApplicationUser>> user, Guid adminId)
    {
        var storage = services.GetRequiredService<IPrivateStorageProvider>();
        if (!storage.IsAvailable) return;
        var chemistry = Guid.Parse("66666666-6666-6666-6666-666666666662");
        var physics = Guid.Parse("66666666-6666-6666-6666-666666666663");
        var now = DateTimeOffset.UtcNow;
        async Task<TeacherProfile> Applicant(string email, string name, string nic, DateOnly dob, string stage,
            Guid subject, DateTimeOffset submitted)
        {
            var account = await user(email, name, UserRoles.Teacher);
            var profile = new TeacherProfile
            {
                Id = Guid.NewGuid(), UserId = account.Id, NicNumber = nic, DateOfBirth = dob,
                NicCheckStatus = NicCheck.Evaluate(nic, dob), ContactNumber = "+94 77 123 4567", DistrictCity = "Jaffna",
                CurrentOccupation = "School teacher", ExperienceMonths = 72, TeachingMedium = "Tamil",
                Headline = "A/L teacher", ApplicationStage = stage, ApplicationSubmittedAtUtc = submitted,
                ApplicationVersion = 1, VerificationStatus = VerificationStatus.Pending, CreatedAtUtc = submitted.AddHours(-1)
            };
            db.TeacherProfiles.Add(profile);
            db.TeacherApplicationSubjects.Add(new TeacherApplicationSubject { TeacherProfileId = profile.Id, SubjectId = subject });
            var colours = new (string Slot, byte R, byte G, byte B)[] { ("NIC_Front", 70, 120, 200), ("NIC_Back", 90, 160, 120), ("Face", 200, 150, 90) };
            foreach (var (slot, r, g, b) in colours)
            {
                var key = $"teachers/{profile.Id:N}/application/{Guid.NewGuid():N}.png";
                var png = PlaceholderPng(240, 150, r, g, b);
                await storage.SaveAsync(new MemoryStream(png), key, ".png", "image/png", CancellationToken.None);
                db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument
                {
                    Id = Guid.NewGuid(), TeacherProfileId = profile.Id, DocumentType = "Application_" + slot,
                    SecureStorageKey = key, ContentType = "image/png", FileSizeBytes = png.Length, UploadedAtUtc = submitted
                });
            }
            return profile;
        }

        await Applicant("applicant1@urguru.local", "Nisha Perera", "199012300123", new DateOnly(1990, 5, 3), "Submitted",
            chemistry, now.AddDays(-2));
        var passed = await Applicant("applicant2@urguru.local", "Ravindu Silva", "198820100456", new DateOnly(1988, 7, 19),
            "InterviewPassed", physics, now.AddDays(-5));
        // Consistent history so the final-review rules (pre-check then passed interview) are satisfied.
        db.TeacherApplicationReviews.Add(new TeacherApplicationReview
        {
            Id = Guid.NewGuid(), TeacherProfileId = passed.Id, ReviewedByAdminId = adminId, Decision = "Prechecked",
            Reason = "NIC evidence matches application.", ReviewedAtUtc = now.AddDays(-4)
        });
        db.TeacherInterviews.Add(new TeacherInterview
        {
            Id = Guid.NewGuid(), TeacherProfileId = passed.Id, ScheduledByHrId = adminId, ScheduledAtUtc = now.AddDays(-2),
            MeetLink = "https://meet.google.com/abc-defg-hij", Result = "Passed", Reason = "Strong subject knowledge.",
            ResultByHrId = adminId, CreatedAtUtc = now.AddDays(-3), ResultAtUtc = now.AddDays(-2), NotificationStatus = "Sent"
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Minimal valid solid-colour PNG (RGB, zlib) used as a stand-in for uploaded identity images.</summary>
    private static byte[] PlaceholderPng(int width, int height, byte r, byte g, byte b)
    {
        var raw = new byte[height * (width * 3 + 1)];
        for (var y = 0; y < height; y++)
        {
            var row = y * (width * 3 + 1);
            for (var x = 0; x < width; x++) { raw[row + 1 + x * 3] = r; raw[row + 2 + x * 3] = g; raw[row + 3 + x * 3] = b; }
        }
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw);
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        void Chunk(string type, byte[] data)
        {
            var len = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(len, data.Length); png.Write(len);
            var body = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray(); png.Write(body);
            var crc = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(body)); png.Write(crc);
        }
        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; header[9] = 2;
        Chunk("IHDR", header);
        Chunk("IDAT", compressed.ToArray());
        Chunk("IEND", []);
        return png.ToArray();
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var d in data)
        {
            crc ^= d;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }
}
