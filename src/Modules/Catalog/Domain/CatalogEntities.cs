namespace URGuru.Modules.Catalog.Domain;

public sealed class Stream
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty; // BIO, MATHS
    public string Name { get; set; } = string.Empty; // Biological Science, Physical Science / Maths
    public string Description { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public ICollection<StreamSubject> StreamSubjects { get; set; } = new List<StreamSubject>();
}

public sealed class Subject
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty; // e.g. BIO, CHEM, PHYS, CMATH
    public string Name { get; set; } = string.Empty; // Biology, Chemistry, Physics, Combined Mathematics
    public bool IsActive { get; set; } = true;

    public ICollection<StreamSubject> StreamSubjects { get; set; } = new List<StreamSubject>();
    public ICollection<SyllabusVersion> SyllabusVersions { get; set; } = new List<SyllabusVersion>();
    public ICollection<StudentSubject> StudentSubjects { get; set; } = new List<StudentSubject>();
}

public sealed class StreamSubject
{
    public Guid StreamId { get; set; }
    public Stream Stream { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
    public bool IsMandatory { get; set; } = true;
}

public sealed class SyllabusVersion
{
    public Guid Id { get; set; }
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
    public string VersionName { get; set; } = string.Empty; // e.g. "2019 Revised Curriculum"
    public int EffectiveYear { get; set; } = 2019;
    public bool IsCurrent { get; set; } = true;

    public ICollection<Topic> Topics { get; set; } = new List<Topic>();
}

public sealed class Topic
{
    public Guid Id { get; set; }
    public Guid SyllabusVersionId { get; set; }
    public SyllabusVersion SyllabusVersion { get; set; } = null!;
    public int UnitNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public int OrderIndex { get; set; }
}

public sealed class StudentSubject
{
    public Guid Id { get; set; }
    public Guid StudentProfileId { get; set; }
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
    public DateTimeOffset EnrolledAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
