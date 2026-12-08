using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Profiles.Domain;
using URGuru.Modules.QuestionBank.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class DemoManifestPayload
{
    public int Version { get; set; } = 1;
    public DateTimeOffset LastSeededAtUtc { get; set; }
    public Dictionary<string, List<Guid>> IdsByEntity { get; set; } = new(StringComparer.Ordinal);
    public List<string> StorageKeys { get; set; } = [];
}

public sealed class DemoSeedContext
{
    public required DemoSeedOptions Options { get; init; }
    public required DateTimeOffset ReferenceNowUtc { get; init; }
    public required CancellationToken CancellationToken { get; init; }

    public List<ApplicationUser> Admins { get; } = [];
    public PricingPolicy? ActivePricingPolicy { get; set; }

    public Dictionary<Guid, Subject> SubjectsById { get; } = [];
    public Dictionary<Guid, SyllabusVersion> CurrentSyllabusesBySubject { get; } = [];

    public List<(ApplicationUser User, TeacherProfile Profile, IReadOnlyList<Guid> SubjectIds)> Teachers { get; } = [];
    public List<(ApplicationUser User, StudentProfile Profile, IReadOnlyList<Guid> SubjectIds)> Students { get; } = [];

    public List<ClassOffering> Offerings { get; } = [];
    public List<ClassBatch> Batches { get; } = [];
    public List<Order> Orders { get; } = [];
    public List<Payment> Payments { get; } = [];
    public List<Enrollment> Enrollments { get; } = [];
    public List<Refund> Refunds { get; } = [];
    public List<LiveSession> LiveSessions { get; } = [];

    public ExternalQuestionSource? XactSource { get; set; }
    public List<XactPastPaper> PastPapers { get; } = [];
    public List<XactQuestionConcept> Concepts { get; } = [];
    public List<XactExam> XactExams { get; } = [];
    public List<XactAttempt> XactAttempts { get; } = [];
    public List<XactAssignment> Assignments { get; } = [];

    public Dictionary<string, int> CreatedCounts { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> TotalDemoCounts { get; } = new(StringComparer.Ordinal);
    public List<string> Warnings { get; } = [];
    public List<string> UnsupportedFeatures { get; } = [];

    public DemoManifestPayload Manifest { get; } = new();

    public void Track(string entityName, Guid id, bool created)
    {
        if (!Manifest.IdsByEntity.TryGetValue(entityName, out var list))
        {
            list = [];
            Manifest.IdsByEntity[entityName] = list;
        }

        if (!list.Contains(id))
        {
            list.Add(id);
        }

        TotalDemoCounts[entityName] = list.Count;
        if (created)
        {
            CreatedCounts[entityName] = CreatedCounts.GetValueOrDefault(entityName) + 1;
        }
    }

    public void TrackStorageKey(string storageKey)
    {
        if (!string.IsNullOrWhiteSpace(storageKey) && !Manifest.StorageKeys.Contains(storageKey))
        {
            Manifest.StorageKeys.Add(storageKey);
        }
    }
}
