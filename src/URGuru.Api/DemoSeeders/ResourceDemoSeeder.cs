using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.ObjectStorage;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LearningResources.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class ResourceDemoSeeder(
    URGuruDbContext db,
    IPrivateStorageProvider storage)
{
    private static readonly (string Suffix, string Summary)[] ResourceTemplates =
    [
        ("Unit Notes PDF", "Structured Sri Lankan GCE A/L unit summary notes and diagrams."),
        ("Revision Worksheet PDF", "Guided revision problems with structured working steps."),
        ("Formula & Key Concepts Sheet", "Condensed exam-hall reference sheet covering key definitions and equations."),
        ("Model Paper Pack PDF", "Timed practice questions aligned to national A/L marking schemes."),
        ("Past Paper Discussion Guide", "Annotated step-by-step commentary on recent GCE A/L questions.")
    ];

    public async Task SeedAsync(DemoSeedContext ctx)
    {
        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var targetCount = Math.Clamp(ctx.Options.LearningResourceCountOrDefault(), 0, 100);
        if (targetCount == 0)
        {
            return;
        }

        var publishedOfferings = ctx.Offerings
            .Where(o => o.Status == ClassStatus.Published)
            .ToList();

        if (publishedOfferings.Count == 0)
        {
            return;
        }

        var batchesByOffering = ctx.Batches
            .Where(b => b.Status is BatchStatus.Ongoing or BatchStatus.Scheduled)
            .GroupBy(b => b.ClassOfferingId)
            .ToDictionary(g => g.Key, g => g.First().Id);

        for (var i = 1; i <= targetCount; i++)
        {
            var offering = publishedOfferings[(i - 1) % publishedOfferings.Count];
            var (suffix, summary) = ResourceTemplates[(i - 1) % ResourceTemplates.Length];
            var materialId = DemoSeedConstants.GuidFor($"learning-material:{i:D2}:{offering.Id:N}");

            var existing = await db.LearningMaterials.FirstOrDefaultAsync(m => m.Id == materialId, ct);
            if (existing is not null)
            {
                ctx.Track("LearningMaterials", existing.Id, false);
                ctx.TrackStorageKey(existing.SecureStorageKey);
                continue;
            }

            var shortTitle = offering.Title.Split('-')[0].Trim();
            var title = $"{shortTitle} - {suffix} #{i:D2}";
            var fileName = $"urguru-demo-material-{i:D2}.pdf";
            var storageKey = $"demo-seed/materials/{materialId:N}.pdf";
            var pdfBytes = DemoSeedConstants.CreateMinimalValidPdfBytes(title, summary);

            if (storage.IsAvailable)
            {
                try
                {
                    await using var ms = new MemoryStream(pdfBytes);
                    await storage.SaveAsync(ms, storageKey, ".pdf", "application/pdf", ct);
                }
                catch (StorageObjectAlreadyExistsException)
                {
                    // Already persisted
                }
            }

            ctx.TrackStorageKey(storageKey);

            var status = i <= targetCount - 3
                ? LearningMaterialStatus.Active
                : i == targetCount
                    ? LearningMaterialStatus.Withdrawn
                    : LearningMaterialStatus.Archived;

            batchesByOffering.TryGetValue(offering.Id, out var batchId);
            var material = new LearningMaterial
            {
                Id = materialId,
                ClassOfferingId = offering.Id,
                BatchId = i % 3 == 0 ? null : (batchId == Guid.Empty ? null : batchId),
                UploadedByTeacherId = offering.TeacherProfileId,
                Title = title,
                Description = $"{summary} Provided for students enrolled in {offering.Title}.",
                OriginalFileName = fileName,
                ContentType = "application/pdf",
                FileSizeBytes = pdfBytes.Length,
                SecureStorageKey = storageKey,
                Status = status,
                WithdrawnAtUtc = status == LearningMaterialStatus.Withdrawn ? now.AddDays(-2) : null,
                CreatedAtUtc = now.AddDays(-(32 - (i % 30)))
            };

            db.LearningMaterials.Add(material);
            ctx.Track("LearningMaterials", material.Id, true);
        }

        await db.SaveChangesAsync(ct);
    }
}

internal static class DemoSeedOptionsResourceExtensions
{
    public static int LearningResourceCountOrDefault(this DemoSeedOptions opts) => opts.ResourceCount;
}
