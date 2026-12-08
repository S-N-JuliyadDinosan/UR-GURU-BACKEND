using System.Security.Cryptography;
using System.Text;

namespace URGuru.Api.DemoSeeders;

public static class DemoSeedConstants
{
    public const string ManifestEntityType = "DemoSeederManifest";
    public const string ManifestEntityId = "urguru-demo-v1";
    public const string DemoSourceProviderCode = "URGURU_DEMO_BANK";

    // Seeded Catalogue IDs from M001_IdentityAndCurriculum
    public static readonly Guid BioStreamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid MathsStreamId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    public static readonly Guid BioSubjectId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    public static readonly Guid ChemSubjectId = Guid.Parse("66666666-6666-6666-6666-666666666662");
    public static readonly Guid PhysSubjectId = Guid.Parse("66666666-6666-6666-6666-666666666663");
    public static readonly Guid CmathSubjectId = Guid.Parse("66666666-6666-6666-6666-666666666664");

    // Primary Demo Accounts (Requirement 21)
    public const string AdminDemoEmail = "admin.demo@example.com";
    public const string AdminOpsEmail = "admin.ops@example.com";
    public const string TeacherDemoEmail = "teacher.demo@example.com";
    public const string TeacherPendingEmail = "teacher.pending@example.com";
    public const string StudentDemoEmail = "student.demo@example.com";
    public const string StudentNewEmail = "student.new@example.com";
    public const string StudentXactEmail = "student.xact@example.com";

    public static readonly IReadOnlyList<string> SupportedMediums = ["Tamil", "Sinhala", "English"];

    public static readonly IReadOnlyList<string> SriLankanDistricts =
    [
        "Colombo", "Jaffna", "Kandy", "Galle", "Gampaha", "Kurunegala",
        "Batticaloa", "Trincomalee", "Matara", "Vavuniya", "Badulla", "Ratnapura"
    ];

    public static readonly IReadOnlyDictionary<string, string[]> SchoolsByMedium =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Tamil"] =
            [
                "Jaffna Hindu College",
                "Vembadi Girls' High School",
                "Hartley College Point Pedro",
                "St. Michael's College Batticaloa",
                "St. John's College Jaffna",
                "Hindu Ladies' College Colombo"
            ],
            ["Sinhala"] =
            [
                "Royal College Colombo",
                "Visakha Vidyalaya Colombo",
                "Dharmaraja College Kandy",
                "Mahinda College Galle",
                "Maliyadeva College Kurunegala",
                "Ananda College Colombo"
            ],
            ["English"] =
            [
                "Ladies' College Colombo",
                "St. Thomas' College Mount Lavinia",
                "Trinity College Kandy",
                "Bishop's College Colombo",
                "Musaeus College Colombo",
                "St. Joseph's College Colombo"
            ]
        };

    public sealed record TeacherSeedBlueprint(
        int Index,
        string Email,
        string FullName,
        string Headline,
        string Bio,
        string Occupation,
        int ExperienceMonths,
        string Medium,
        string DistrictCity,
        string NicNumber,
        string Phone,
        string Stage,
        Guid[] SubjectIds);

    public static readonly IReadOnlyList<TeacherSeedBlueprint> TeacherBlueprints =
    [
        new(1, TeacherDemoEmail, "Dr. Aravindan Sivagnanam",
            "Senior A/L Biology Lecturer & Research Biologist",
            "14 years of GCE A/L Biology instruction across Jaffna and Colombo Tamil and English medium cohorts with unit-by-unit past paper mastery.",
            "Senior Lecturer", 168, "Tamil", "Jaffna", "198512400101", "+94771001001", "Approved",
            [BioSubjectId, ChemSubjectId]),
        new(2, "kamal.wickrama@example.com", "Prof. Kamal Wickramasinghe",
            "GCE A/L Combined Mathematics Specialist",
            "Pure and Applied Mathematics mentor guiding Physical Science stream students in Sinhala and English medium for national top-rank preparation.",
            "University Visiting Lecturer", 180, "Sinhala", "Colombo", "198234500202", "+94771001002", "Approved",
            [CmathSubjectId, PhysSubjectId]),
        new(3, "nethmi.ferdinand@example.com", "Eng. Nethmi Ferdinand",
            "A/L Physics & Practical Mechanics Educator",
            "Electrical engineer turned full-time A/L Physics teacher specializing in mechanics, waves, fields, and structured essay problem solving.",
            "Full-time A/L Physics Tutor", 120, "English", "Kandy", "198921100303", "+94771001003", "Approved",
            [PhysSubjectId]),
        new(4, "tharsini.mahendran@example.com", "Tharsini Mahendran",
            "A/L Organic & Physical Chemistry Mentor",
            "Specializes in energetics, chemical kinetics, and industrial inorganic chemistry for Grade 12 and 13 Biological and Physical Science students.",
            "Graduate Chemistry Teacher", 108, "Tamil", "Batticaloa", "199065400404", "+94771001004", "Approved",
            [ChemSubjectId]),
        new(5, "ruwan.jayasuriya@example.com", "Ruwan Jayasuriya",
            "A/L Chemistry & Equilibria Instructor",
            "Structured theory and rapid MCQ elimination coach for GCE A/L Chemistry in Sinhala medium.",
            "A/L Chemistry Lecturer", 132, "Sinhala", "Galle", "198712300505", "+94771001005", "Approved",
            [ChemSubjectId, BioSubjectId]),
        new(6, "sharmila.karunakaran@example.com", "Sharmila Karunakaran",
            "A/L Biology Genetics & Physiology Lecturer",
            "English medium Biology classes focused on molecular genetics, human physiology, and timed paper drills.",
            "Senior Biology Educator", 96, "English", "Colombo", "199155600606", "+94771001006", "Approved",
            [BioSubjectId]),
        new(7, "hasitha.bandara@example.com", "Hasitha Bandara",
            "A/L Physics Theory & Model Paper Coach",
            "Focused on electromagnetism, electronics, and radiation units with weekly timed quizzes.",
            "A/L Physics Teacher", 84, "Sinhala", "Kurunegala", "199210200707", "+94771001007", "Approved",
            [PhysSubjectId, CmathSubjectId]),
        new(8, TeacherPendingEmail, "Dilani Perera",
            "A/L Combined Mathematics & Applied Mechanics Tutor",
            "Applied applicant awaiting precheck verification for Combined Mathematics Grade 12 theory batches.",
            "Assistant Mathematics Lecturer", 60, "Sinhala", "Gampaha", "199412300808", "+94771001008", "Submitted",
            [CmathSubjectId]),
        new(9, "praveen.selvaraj@example.com", "Praveen Selvaraj",
            "A/L Physics & Calculus Tutor",
            "Applicant currently scheduled for HR technical teaching interview.",
            "Physics Instructor", 48, "Tamil", "Trincomalee", "199522400909", "+94771001009", "InterviewScheduled",
            [PhysSubjectId]),
        new(10, "malini.ranasinghe@example.com", "Malini Ranasinghe",
            "A/L Biology Revision Applicant",
            "Applicant asked for clearer teaching experience evidence / previously rejected demo sample.",
            "Junior Science Tutor", 24, "English", "Matara", "199733501010", "+94771001010", "Rejected",
            [BioSubjectId])
    ];

    public static readonly string[] StudentFirstNamesTamil =
        ["Tharshan", "Kajanthan", "Abirami", "Niroshan", "Pavithra", "Vithushan", "Mathumitha", "Logeshwaran", "Keerthana", "Sivapalan"];

    public static readonly string[] StudentLastNamesTamil =
        ["Rajendran", "Sivalingam", "Navaratnam", "Balasubramaniam", "Nadarajah", "Kuganesan", "Rajaratnam", "Shanmugam"];

    public static readonly string[] StudentFirstNamesSinhala =
        ["Senuri", "Kavindu", "Dinithi", "Pasindu", "Tharushi", "Kasun", "Nimasha", "Chathura", "Isuru", "Oshadi"];

    public static readonly string[] StudentLastNamesSinhala =
        ["Wickramasinghe", "Dissanayake", "Senanayake", "Herath", "Rathnayake", "Gunasekara", "Karunarathne", "Wijesekera"];

    public static readonly string[] StudentFirstNamesEnglish =
        ["Aadhil", "Shenali", "Rehan", "Devmini", "Zara", "Kieran", "Nadia", "Ashvin", "Tania", "Imran"];

    public static readonly string[] StudentLastNamesEnglish =
        ["Farook", "De Silva", "Fernando", "Peiris", "Cader", "Rodrigo", "Fonseka", "Mendis"];

    public static Guid GuidFor(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("URGuru.DemoSeeder.v1::" + key));
        Span<byte> bytes = stackalloc byte[16];
        hash.AsSpan(0, 16).CopyTo(bytes);
        // Set version 4 and RFC 4122 variant bits so generated GUIDs are standard
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    public static byte[] CreateMinimalValidPdfBytes(string title, string bodySummary)
    {
        static string Esc(string s) => s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        var content = $"BT /F1 14 Tf 50 750 Td ({Esc(title)}) Tj 0 -24 Td /F1 10 Tf ({Esc(bodySummary)}) Tj ET";
        var sb = new StringBuilder();
        sb.AppendLine("%PDF-1.4");
        sb.AppendLine("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj");
        sb.AppendLine("2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj");
        sb.AppendLine("3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >> endobj");
        sb.AppendLine($"4 0 obj << /Length {content.Length} >> stream\n{content}\nendstream endobj");
        sb.AppendLine("5 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> endobj");
        sb.AppendLine("trailer << /Root 1 0 R >>\n%%EOF");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    public static byte[] CreateMinimalValidMp4Bytes(string label)
    {
        // Minimal valid ISO Base Media File Format header ('ftypisom') accepted by DemoEndpoints upload checks
        var header = new byte[]
        {
            0x00, 0x00, 0x00, 0x18,
            (byte)'f', (byte)'t', (byte)'y', (byte)'p',
            (byte)'i', (byte)'s', (byte)'o', (byte)'m',
            0x00, 0x00, 0x02, 0x00,
            (byte)'i', (byte)'s', (byte)'o', (byte)'m',
            (byte)'m', (byte)'p', (byte)'4', (byte)'1'
        };
        var labelBytes = Encoding.UTF8.GetBytes($"UR-GURU Demo Lesson: {label}");
        var payload = new byte[header.Length + 8 + labelBytes.Length];
        Buffer.BlockCopy(header, 0, payload, 0, header.Length);
        var freeSize = 8 + labelBytes.Length;
        payload[header.Length] = (byte)(freeSize >> 24);
        payload[header.Length + 1] = (byte)(freeSize >> 16);
        payload[header.Length + 2] = (byte)(freeSize >> 8);
        payload[header.Length + 3] = (byte)freeSize;
        payload[header.Length + 4] = (byte)'f';
        payload[header.Length + 5] = (byte)'r';
        payload[header.Length + 6] = (byte)'e';
        payload[header.Length + 7] = (byte)'e';
        Buffer.BlockCopy(labelBytes, 0, payload, header.Length + 8, labelBytes.Length);
        return payload;
    }

    // Valid 1x1 transparent PNG bytes for synthetic verification image slots
    public static readonly byte[] MinimalValidPngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
}
