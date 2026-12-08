using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.ObjectStorage;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class TeacherDemoSeeder(
    URGuruDbContext db,
    UserManager<ApplicationUser> userManager,
    IPrivateStorageProvider storage)
{
    public async Task SeedAsync(DemoSeedContext ctx, bool resetPasswords = false)
    {
        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var primaryAdminId = ctx.Admins.FirstOrDefault()?.Id;
        var targetCount = Math.Clamp(ctx.Options.TeacherCount, 1, DemoSeedConstants.TeacherBlueprints.Count);

        for (var i = 0; i < targetCount; i++)
        {
            var bp = DemoSeedConstants.TeacherBlueprints[i];
            await SeedTeacherBlueprintAsync(ctx, bp, primaryAdminId, now, resetPasswords, ct);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<(ApplicationUser User, TeacherProfile Profile, IReadOnlyList<Guid> SubjectIds)> SeedSingleTeacherAsync(
        DemoSeedContext ctx,
        string email,
        string fullName,
        string password,
        bool resetPasswordIfExists = false)
    {
        var existing = DemoSeedConstants.TeacherBlueprints
            .FirstOrDefault(b => string.Equals(b.Email, email, StringComparison.OrdinalIgnoreCase));

        var blueprint = existing ?? new DemoSeedConstants.TeacherSeedBlueprint(
            Index: 99,
            Email: email.Trim(),
            FullName: string.IsNullOrWhiteSpace(fullName) ? "Dr. Aravindan Sivagnanam" : fullName.Trim(),
            Headline: "Senior A/L Biology & Chemistry Lecturer",
            Bio: "Development teacher account seeded for local API and Swagger verification.",
            Occupation: "Senior Lecturer",
            ExperienceMonths: 120,
            Medium: "Tamil",
            DistrictCity: "Colombo",
            NicNumber: "198855509999",
            Phone: "+94771009999",
            Stage: "Approved",
            SubjectIds: [DemoSeedConstants.BioSubjectId, DemoSeedConstants.ChemSubjectId]);

        var result = await SeedTeacherBlueprintAsync(
            ctx,
            blueprint,
            ctx.Admins.FirstOrDefault()?.Id,
            ctx.ReferenceNowUtc,
            resetPasswordIfExists,
            ctx.CancellationToken,
            overridePassword: password);

        await db.SaveChangesAsync(ctx.CancellationToken);
        return result;
    }

    private async Task<(ApplicationUser User, TeacherProfile Profile, IReadOnlyList<Guid> SubjectIds)> SeedTeacherBlueprintAsync(
        DemoSeedContext ctx,
        DemoSeedConstants.TeacherSeedBlueprint bp,
        Guid? adminUserId,
        DateTimeOffset now,
        bool resetPassword,
        CancellationToken ct,
        string? overridePassword = null)
    {
        var createdOffset = now.AddDays(-(90 - bp.Index * 5));
        var password = overridePassword ?? ctx.Options.TeacherDemoPassword;

        var user = await userManager.FindByEmailAsync(bp.Email);
        var userCreated = false;
        if (user is null)
        {
            var userId = DemoSeedConstants.GuidFor($"user:teacher:{bp.Email}");
            if (await db.Users.AnyAsync(u => u.Id == userId, ct))
            {
                userId = Guid.NewGuid();
            }

            user = new ApplicationUser
            {
                Id = userId,
                Email = bp.Email,
                UserName = bp.Email,
                FullName = bp.FullName,
                EmailConfirmed = true,
                PhoneNumber = bp.Phone,
                PhoneNumberConfirmed = true,
                IsActive = true,
                CreatedAtUtc = createdOffset
            };

            var res = await userManager.CreateAsync(user, password);
            if (!res.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Failed to create demo teacher '{bp.Email}': {string.Join("; ", res.Errors.Select(e => e.Description))}");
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

        if (!await userManager.IsInRoleAsync(user, UserRoles.Teacher))
        {
            await userManager.AddToRoleAsync(user, UserRoles.Teacher);
        }

        ctx.Track("TeacherUsers", user.Id, userCreated);

        var (verificationStatus, isPublished, appStage, infoRequest) = bp.Stage switch
        {
            "Approved" => (VerificationStatus.Approved, true, "Approved", (string?)null),
            "Rejected" => (VerificationStatus.Rejected, false, "Rejected", "Submitted mock qualification transcript could not be authenticated."),
            "InterviewScheduled" => (VerificationStatus.Pending, false, "InterviewScheduled", (string?)null),
            _ => (VerificationStatus.Pending, false, "Submitted", (string?)null)
        };

        var profile = await db.TeacherProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        var profileCreated = false;
        if (profile is null)
        {
            var profileId = DemoSeedConstants.GuidFor($"profile:teacher:{bp.Email}");
            if (await db.TeacherProfiles.AnyAsync(p => p.Id == profileId, ct))
            {
                profileId = Guid.NewGuid();
            }

            profile = new TeacherProfile
            {
                Id = profileId,
                UserId = user.Id,
                Headline = bp.Headline,
                Bio = bp.Bio,
                NicNumber = bp.NicNumber,
                DateOfBirth = new DateOnly(1985 + (bp.Index % 10), (bp.Index % 12) + 1, 10 + bp.Index),
                ContactNumber = bp.Phone,
                DistrictCity = bp.DistrictCity,
                NicCheckStatus = "Matched",
                PossibleNicDuplicate = false,
                ApplicationStage = appStage,
                CurrentOccupation = bp.Occupation,
                ExperienceMonths = bp.ExperienceMonths,
                TeachingMedium = bp.Medium,
                ApplicationVersion = 1,
                ApplicationSubmittedAtUtc = createdOffset.AddDays(1),
                InformationRequest = infoRequest,
                VerificationStatus = verificationStatus,
                VerifiedAtUtc = verificationStatus == VerificationStatus.Approved ? createdOffset.AddDays(5) : null,
                VerifiedByAdminId = verificationStatus == VerificationStatus.Approved ? adminUserId : null,
                IsPublished = isPublished,
                PublishedAtUtc = isPublished ? createdOffset.AddDays(6) : null,
                CreatedAtUtc = createdOffset,
                UpdatedAtUtc = now.AddDays(-2)
            };

            db.TeacherProfiles.Add(profile);
            profileCreated = true;
        }

        ctx.Track("TeacherProfiles", profile.Id, profileCreated);

        // Link eligible A/L subjects
        var existingSubjectIds = await db.TeacherApplicationSubjects
            .Where(s => s.TeacherProfileId == profile.Id)
            .Select(s => s.SubjectId)
            .ToListAsync(ct);

        var eligibleSubjectIds = bp.SubjectIds.Where(ctx.SubjectsById.ContainsKey).ToList();
        foreach (var subjectId in eligibleSubjectIds.Where(id => !existingSubjectIds.Contains(id)))
        {
            db.TeacherApplicationSubjects.Add(new TeacherApplicationSubject
            {
                TeacherProfileId = profile.Id,
                SubjectId = subjectId
            });
        }

        // Seed synthetic verification image slots cleanly via PrivateStorage when available
        await EnsureVerificationDocumentsAsync(ctx, profile.Id, createdOffset, ct);

        // Seed onboarding review / interview / final review trail if admin is available
        if (adminUserId.HasValue)
        {
            await EnsureOnboardingAuditTrailAsync(ctx, profile, adminUserId.Value, createdOffset, ct);
        }

        var tuple = (user, profile, (IReadOnlyList<Guid>)eligibleSubjectIds);
        ctx.Teachers.Add(tuple);
        return tuple;
    }

    private async Task EnsureVerificationDocumentsAsync(
        DemoSeedContext ctx,
        Guid teacherProfileId,
        DateTimeOffset uploadedAt,
        CancellationToken ct)
    {
        var slots = new[] { "Application_NIC_Front", "Application_NIC_Back", "Application_Face" };
        var existingDocs = await db.TeacherIdentityDocuments
            .Where(d => d.TeacherProfileId == teacherProfileId)
            .Select(d => d.DocumentType)
            .ToListAsync(ct);

        foreach (var slot in slots.Where(s => !existingDocs.Contains(s)))
        {
            var docId = DemoSeedConstants.GuidFor($"teacher-doc:{teacherProfileId:N}:{slot}");
            var storageKey = $"demo-seed/teachers/{teacherProfileId:N}/{slot.ToLowerInvariant()}.png";

            if (storage.IsAvailable)
            {
                try
                {
                    await using var ms = new MemoryStream(DemoSeedConstants.MinimalValidPngBytes);
                    await storage.SaveAsync(ms, storageKey, ".png", "image/png", ct);
                }
                catch (StorageObjectAlreadyExistsException)
                {
                    // Existing synthetic asset already saved
                }
            }

            ctx.TrackStorageKey(storageKey);

            var doc = new TeacherIdentityDocument
            {
                Id = docId,
                TeacherProfileId = teacherProfileId,
                DocumentType = slot,
                SecureStorageKey = storageKey,
                ContentType = "image/png",
                FileSizeBytes = DemoSeedConstants.MinimalValidPngBytes.Length,
                UploadedAtUtc = uploadedAt.AddHours(2)
            };
            db.TeacherIdentityDocuments.Add(doc);
            ctx.Track("TeacherIdentityDocuments", doc.Id, true);
        }
    }

    private async Task EnsureOnboardingAuditTrailAsync(
        DemoSeedContext ctx,
        TeacherProfile profile,
        Guid adminUserId,
        DateTimeOffset baseTime,
        CancellationToken ct)
    {
        if (profile.ApplicationStage is "Approved" or "InterviewScheduled" or "Rejected")
        {
            var reviewId = DemoSeedConstants.GuidFor($"teacher-app-review:{profile.Id:N}");
            if (!await db.TeacherApplicationReviews.AnyAsync(r => r.Id == reviewId, ct))
            {
                db.TeacherApplicationReviews.Add(new TeacherApplicationReview
                {
                    Id = reviewId,
                    TeacherProfileId = profile.Id,
                    ReviewedByAdminId = adminUserId,
                    Decision = profile.ApplicationStage == "Rejected" ? "Rejected" : "Prechecked",
                    Reason = profile.ApplicationStage == "Rejected"
                        ? "Teaching proof document mismatch during precheck review."
                        : "All identity documents and A/L subject credentials verified during precheck.",
                    ReviewedAtUtc = baseTime.AddDays(2)
                });
                ctx.Track("TeacherApplicationReviews", reviewId, true);
            }
        }

        if (profile.ApplicationStage is "Approved" or "InterviewScheduled")
        {
            var interviewId = DemoSeedConstants.GuidFor($"teacher-interview:{profile.Id:N}");
            if (!await db.TeacherInterviews.AnyAsync(i => i.Id == interviewId, ct))
            {
                var isScheduledOnly = profile.ApplicationStage == "InterviewScheduled";
                db.TeacherInterviews.Add(new TeacherInterview
                {
                    Id = interviewId,
                    TeacherProfileId = profile.Id,
                    ScheduledByHrId = adminUserId,
                    ScheduledAtUtc = isScheduledOnly ? ctx.ReferenceNowUtc.AddDays(2) : baseTime.AddDays(3),
                    MeetLink = "https://meet.example.com/urguru-demo-interview",
                    Result = isScheduledOnly ? "Scheduled" : "Passed",
                    Reason = isScheduledOnly
                        ? "Technical subject demonstration scheduled with HR panel."
                        : "Demonstrated strong syllabus command and clarity in medium-specific teaching.",
                    ResultByHrId = isScheduledOnly ? null : adminUserId,
                    ResultAtUtc = isScheduledOnly ? null : baseTime.AddDays(3).AddHours(1),
                    CreatedAtUtc = baseTime.AddDays(2).AddHours(4),
                    NotificationStatus = "Sent"
                });
                ctx.Track("TeacherInterviews", interviewId, true);
            }
        }

        if (profile.ApplicationStage is "Approved" or "Rejected")
        {
            var finalId = DemoSeedConstants.GuidFor($"teacher-final-review:{profile.Id:N}");
            if (!await db.TeacherFinalReviews.AnyAsync(f => f.Id == finalId, ct))
            {
                db.TeacherFinalReviews.Add(new TeacherFinalReview
                {
                    Id = finalId,
                    TeacherProfileId = profile.Id,
                    ReviewedByAdminId = adminUserId,
                    Decision = profile.ApplicationStage == "Approved" ? "Approved" : "Rejected",
                    Reason = profile.ApplicationStage == "Approved"
                        ? "Final review approved; teacher unlocked for published classes."
                        : "Application declined after review.",
                    ReviewedAtUtc = baseTime.AddDays(5),
                    NotificationStatus = "Sent"
                });
                ctx.Track("TeacherFinalReviews", finalId, true);
            }

            var verId = DemoSeedConstants.GuidFor($"teacher-verification-review:{profile.Id:N}");
            if (!await db.TeacherVerificationReviews.AnyAsync(v => v.Id == verId, ct))
            {
                db.TeacherVerificationReviews.Add(new TeacherVerificationReview
                {
                    Id = verId,
                    TeacherProfileId = profile.Id,
                    ReviewedByAdminId = adminUserId,
                    Status = profile.VerificationStatus,
                    ReviewNotes = profile.VerificationStatus == VerificationStatus.Approved
                        ? "Approved and published for demo marketplace."
                        : "Rejected during verification audit.",
                    ReviewedAtUtc = baseTime.AddDays(5)
                });
                ctx.Track("TeacherVerificationReviews", verId, true);
            }
        }
    }
}
