using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.ObjectStorage;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class ClassDemoSeeder(
    URGuruDbContext db,
    IPrivateStorageProvider storage)
{
    private sealed record OfferingBlueprint(
        int Index,
        string TeacherEmail,
        Guid SubjectId,
        int Grade,
        string Medium,
        string Title,
        string Description,
        ClassStatus Status);

    private static readonly IReadOnlyList<OfferingBlueprint> Blueprints =
    [
        new(1, DemoSeedConstants.TeacherDemoEmail, DemoSeedConstants.BioSubjectId, 12, "Tamil",
            "A/L Biology Theory - Grade 12 (Tamil)",
            "Comprehensive A/L Biology unit-by-unit theory covering cell biology, bioenergetics, and diversity with structured past paper drills.",
            ClassStatus.Published),
        new(2, DemoSeedConstants.TeacherDemoEmail, DemoSeedConstants.BioSubjectId, 13, "English",
            "A/L Biology Genetics & Revision - Grade 13 (English)",
            "Intensive Grade 13 revision focused on molecular genetics, applied physiology, and timed MCQ accuracy.",
            ClassStatus.Published),
        new(3, DemoSeedConstants.TeacherDemoEmail, DemoSeedConstants.ChemSubjectId, 12, "Tamil",
            "A/L Chemistry Physical & Energetics - Grade 12 (Tamil)",
            "Foundational A/L Chemistry covering atomic structure, chemical bonding, stoichiometry, and enthalpy cycles.",
            ClassStatus.Published),
        new(4, "kamal.wickrama@example.com", DemoSeedConstants.CmathSubjectId, 12, "Sinhala",
            "Combined Mathematics Pure & Calculus - Grade 12 (Sinhala)",
            "Step-by-step mastery of algebra, limits, differentiation, and coordinate geometry for Physical Science students.",
            ClassStatus.Published),
        new(5, "kamal.wickrama@example.com", DemoSeedConstants.CmathSubjectId, 13, "English",
            "Combined Mathematics Applied Mechanics & Revision - Grade 13 (English)",
            "Complete statics, vectors, projectiles, and past-paper structured problem solving for A/L Grade 13.",
            ClassStatus.Published),
        new(6, "kamal.wickrama@example.com", DemoSeedConstants.PhysSubjectId, 12, "Sinhala",
            "A/L Physics Mechanics & Waves - Grade 12 (Sinhala)",
            "Concept-driven A/L Physics batch emphasizing free-body diagrams, rotational motion, and oscillatory systems.",
            ClassStatus.Published),
        new(7, "nethmi.ferdinand@example.com", DemoSeedConstants.PhysSubjectId, 12, "English",
            "A/L Physics Paper & Structured Essay Class - Grade 12 (English)",
            "Practical-linked A/L Physics training for Grade 12 English medium students targeting Z-score excellence.",
            ClassStatus.Published),
        new(8, "nethmi.ferdinand@example.com", DemoSeedConstants.PhysSubjectId, 13, "English",
            "A/L Physics Electromagnetism & Electronics - Grade 13 (English)",
            "Deep dive into electric fields, magnetic induction, operational amplifiers, and nuclear physics.",
            ClassStatus.Published),
        new(9, "tharsini.mahendran@example.com", DemoSeedConstants.ChemSubjectId, 13, "Tamil",
            "A/L Chemistry Model Paper & Organic Synthesis - Grade 13 (Tamil)",
            "Targeted reaction-pathway maps, equilibrium calculations, and full timed MCQ + essay paper workshops.",
            ClassStatus.Published),
        new(10, "tharsini.mahendran@example.com", DemoSeedConstants.ChemSubjectId, 12, "Tamil",
            "A/L Chemistry Kinetics & Equilibrium - Grade 12 (Tamil)",
            "Master reaction rates, ionic equilibria, and volumetric analysis problem techniques.",
            ClassStatus.Published),
        new(11, "ruwan.jayasuriya@example.com", DemoSeedConstants.ChemSubjectId, 12, "Sinhala",
            "A/L Chemistry Theory & Inorganic - Grade 12 (Sinhala)",
            "Visual periodic trends, s/p/d block chemistry, and systematic qualitative analysis.",
            ClassStatus.Published),
        new(12, "ruwan.jayasuriya@example.com", DemoSeedConstants.ChemSubjectId, 13, "Sinhala",
            "A/L Chemistry Revision Sprint - Grade 13 (Sinhala)",
            "Rapid full-syllabus Chemistry revision with weekly 50-MCQ drills and marking scheme breakdowns.",
            ClassStatus.Published),
        new(13, "ruwan.jayasuriya@example.com", DemoSeedConstants.BioSubjectId, 12, "Sinhala",
            "A/L Biology Plant Physiology & Ecology - Grade 12 (Sinhala)",
            "Detailed walkthroughs of photosynthesis, transport in plants, and Sri Lankan ecosystems.",
            ClassStatus.Published),
        new(14, "sharmila.karunakaran@example.com", DemoSeedConstants.BioSubjectId, 12, "English",
            "A/L Biology Cell Biology & Enzymology - Grade 12 (English)",
            "Interactive microscopy concepts, membrane transport, and metabolic pathways for Grade 12.",
            ClassStatus.Published),
        new(15, "sharmila.karunakaran@example.com", DemoSeedConstants.BioSubjectId, 13, "English",
            "A/L Biology Past Paper Clinic - Grade 13 (English)",
            "Exam-hall strategy and precision marking-scheme alignment for GCE A/L Biology.",
            ClassStatus.Published),
        new(16, "hasitha.bandara@example.com", DemoSeedConstants.PhysSubjectId, 13, "Sinhala",
            "A/L Physics Paper Class & Revision - Grade 13 (Sinhala)",
            "Weekly timed Physics papers covering thermal physics, optics, and modern physics.",
            ClassStatus.Published),
        new(17, "hasitha.bandara@example.com", DemoSeedConstants.CmathSubjectId, 13, "Sinhala",
            "Combined Mathematics Final Model Papers - Grade 13 (Sinhala)",
            "Part A and Part B structured essay paper drills with step marking.",
            ClassStatus.Published),
        new(18, DemoSeedConstants.TeacherDemoEmail, DemoSeedConstants.ChemSubjectId, 13, "English",
            "A/L Chemistry Practical & Titration Workshop - Grade 13 (Draft)",
            "Upcoming Grade 13 practical laboratory revision series in draft preparation.",
            ClassStatus.Draft),
        new(19, "nethmi.ferdinand@example.com", DemoSeedConstants.PhysSubjectId, 12, "English",
            "A/L Physics Holiday Bootcamp - Grade 12 (Draft)",
            "Short intensive holiday bootcamp awaiting schedule publication.",
            ClassStatus.Draft),
        new(20, "sharmila.karunakaran@example.com", DemoSeedConstants.BioSubjectId, 13, "English",
            "A/L Biology 2025 Past Cohort (Archived)",
            "Archived previous-term Biology cohort preserved for historical reporting.",
            ClassStatus.Archived)
    ];

    public async Task SeedAsync(DemoSeedContext ctx)
    {
        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var primaryAdminId = ctx.Admins.FirstOrDefault()?.Id;

        var teachersByEmail = ctx.Teachers
            .Where(t => t.Profile.VerificationStatus == VerificationStatus.Approved && t.Profile.IsPublished)
            .ToDictionary(t => t.User.Email!, StringComparer.OrdinalIgnoreCase);

        if (teachersByEmail.Count == 0)
        {
            ctx.Warnings.Add("No approved/published teachers available; skipping ClassOfferings seeding.");
            return;
        }

        var count = Math.Clamp(ctx.Options.ClassCount, 1, Blueprints.Count);
        for (var i = 0; i < count; i++)
        {
            var bp = Blueprints[i];
            if (!teachersByEmail.TryGetValue(bp.TeacherEmail, out var teacherTuple))
            {
                teacherTuple = teachersByEmail.Values.First();
            }

            if (!ctx.SubjectsById.ContainsKey(bp.SubjectId))
            {
                throw new InvalidOperationException($"Missing required subject {bp.SubjectId} for class '{bp.Title}'.");
            }

            var offeringId = DemoSeedConstants.GuidFor($"class-offering:{bp.Index:D2}:{bp.Title}");
            var offering = await db.ClassOfferings
                .Include(c => c.ClassSubjects)
                .FirstOrDefaultAsync(c => c.Id == offeringId, ct);

            var created = false;
            if (offering is null)
            {
                offering = new ClassOffering
                {
                    Id = offeringId,
                    TeacherProfileId = teacherTuple.Profile.Id,
                    Title = bp.Title,
                    Description = bp.Description,
                    Grade = bp.Grade,
                    Medium = bp.Medium,
                    Status = bp.Status,
                    CreatedAtUtc = now.AddDays(-(65 - bp.Index * 2)),
                    UpdatedAtUtc = now.AddDays(-5)
                };
                offering.ClassSubjects.Add(new ClassSubject
                {
                    ClassOfferingId = offeringId,
                    SubjectId = bp.SubjectId
                });
                db.ClassOfferings.Add(offering);
                created = true;
            }

            ctx.Offerings.Add(offering);
            ctx.Track("ClassOfferings", offering.Id, created);
        }

        await db.SaveChangesAsync(ct);

        await SeedDemoLessonsAsync(ctx, primaryAdminId, now, ct);
    }

    private async Task SeedDemoLessonsAsync(
        DemoSeedContext ctx,
        Guid? adminUserId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var publishedOfferings = ctx.Offerings
            .Where(o => o.Status == ClassStatus.Published)
            .ToList();

        if (publishedOfferings.Count == 0)
        {
            return;
        }

        var demoCount = Math.Clamp(ctx.Options.DemoLessonCount, 0, publishedOfferings.Count);
        for (var i = 0; i < demoCount; i++)
        {
            var offering = publishedOfferings[i];
            var demoId = DemoSeedConstants.GuidFor($"demo-video:{offering.Id:N}");
            var existing = await db.DemoVideos.FirstOrDefaultAsync(d => d.Id == demoId, ct);
            if (existing is not null)
            {
                ctx.Track("DemoVideos", existing.Id, false);
                ctx.TrackStorageKey(existing.SecureStorageKey);
                continue;
            }

            var storageKey = $"demo-seed/demos/{demoId:N}.mp4";
            var mp4Bytes = DemoSeedConstants.CreateMinimalValidMp4Bytes(offering.Title);
            if (storage.IsAvailable)
            {
                try
                {
                    await using var ms = new MemoryStream(mp4Bytes);
                    await storage.SaveAsync(ms, storageKey, ".mp4", "video/mp4", ct);
                }
                catch (StorageObjectAlreadyExistsException)
                {
                    // Already persisted
                }
            }

            ctx.TrackStorageKey(storageKey);

            // Mix of Approved (published for discovery hasDemo=true), Pending (Admin moderation queue), and Rejected
            var (procStatus, modStatus, publishedAt, reviewedAt, rejectionReason) = i switch
            {
                7 or 8 => (DemoVideoProcessingStatus.Ready, DemoVideoModerationStatus.Pending, (DateTimeOffset?)null, (DateTimeOffset?)null, (string?)null),
                9 => (DemoVideoProcessingStatus.Ready, DemoVideoModerationStatus.Rejected, (DateTimeOffset?)null, now.AddDays(-6), "Audio clarity below minimum standard for free preview."),
                _ => (DemoVideoProcessingStatus.Ready, DemoVideoModerationStatus.Approved, now.AddDays(-(30 - i * 2)), now.AddDays(-(31 - i * 2)), (string?)null)
            };

            var demo = new DemoVideo
            {
                Id = demoId,
                TeacherProfileId = offering.TeacherProfileId,
                ClassOfferingId = offering.Id,
                Title = $"Free Demo Lesson: {offering.Title}",
                Description = $"Sample introductory A/L lesson demonstrating teaching methodology for {offering.Title}.",
                SecureStorageKey = storageKey,
                ContentType = "video/mp4",
                FileSizeBytes = mp4Bytes.Length,
                DurationSeconds = 420 + i * 35,
                ProcessingStatus = procStatus,
                ModerationStatus = modStatus,
                ReviewedByAdminId = reviewedAt.HasValue ? adminUserId : null,
                ReviewedAtUtc = reviewedAt,
                RejectionReason = rejectionReason,
                PublishedAtUtc = publishedAt,
                RightsDeclared = true,
                RightsEvidence = "Original lecture recorded by teacher for UR-GURU demonstration.",
                UploadedAtUtc = now.AddDays(-(35 - i * 2)),
                CreatedAtUtc = now.AddDays(-(35 - i * 2))
            };

            db.DemoVideos.Add(demo);
            ctx.Track("DemoVideos", demo.Id, true);
        }

        await db.SaveChangesAsync(ct);
    }
}
