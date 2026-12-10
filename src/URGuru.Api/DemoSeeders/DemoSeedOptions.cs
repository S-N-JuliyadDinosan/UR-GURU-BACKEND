namespace URGuru.Api.DemoSeeders;

public sealed class DemoSeedOptions
{
    public const string SectionName = "DemoSeeder";

    public bool Enabled { get; set; } = true;
    public string DemoDatabaseName { get; set; } = "URGuru_Demo";
    public string[] AllowedResetDatabaseNames { get; set; } = ["URGuru_Demo"];
    public DateTimeOffset? ReferenceDateUtc { get; set; }

    public int AdminCount { get; set; } = 2;
    public int TeacherCount { get; set; } = 10;
    public int StudentCount { get; set; } = 50;
    public int ClassCount { get; set; } = 20;
    public int BatchCount { get; set; } = 30;
    public int DemoLessonCount { get; set; } = 10;
    public int EnrollmentCount { get; set; } = 100;
    public int LiveSessionCount { get; set; } = 50;
    public int AttendanceCount { get; set; } = 200;
    public int ResourceCount { get; set; } = 30;
    public int AssignmentCount { get; set; } = 20;
    public int AssignmentStudentCount { get; set; } = 50;
    public int PaymentCount { get; set; } = 100;
    public int RefundCount { get; set; } = 5;
    public int EarningCount { get; set; } = 50;
    public int PayoutCount { get; set; } = 10;
    public int XactPastPaperCount { get; set; } = 20;
    public int XactMcqCount { get; set; } = 300;
    public int XactExamCount { get; set; } = 15;
    public int XactAttemptCount { get; set; } = 100;
    public int NotificationCount { get; set; } = 150;
    public int AuditCount { get; set; } = 50;

    public bool EnableXactData { get; set; } = true;
    public bool EnablePaymentData { get; set; } = true;
    public bool EnableNotifications { get; set; } = true;
    public bool AllowExternalServices { get; set; } = false;

    public string AdminDemoPassword { get; set; } = "Admin@Demo123";
    public string TeacherDemoPassword { get; set; } = "Teacher@Demo123";
    public string StudentDemoPassword { get; set; } = "Student@Demo123";
}

public sealed record DemoSeedResult(
    int ExitCode,
    string Message,
    IReadOnlyDictionary<string, int> CreatedCounts,
    IReadOnlyDictionary<string, int> TotalDemoCounts,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> UnsupportedFeatures);

public sealed record DemoStatusReport(
    int ExitCode,
    string DatabaseName,
    bool HasManifest,
    DateTimeOffset? LastSeededAtUtc,
    IReadOnlyDictionary<string, int> TotalTableCounts,
    IReadOnlyDictionary<string, int> DemoOwnedCounts,
    string Message);
