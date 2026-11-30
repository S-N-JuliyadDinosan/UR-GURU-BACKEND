namespace URGuru.Modules.Classes.Domain;

public enum ClassStatus
{
    Draft = 0,
    Published = 1,
    Archived = 2
}

public enum BatchStatus
{
    Draft = 0,
    Scheduled = 1,
    Ongoing = 2,
    Completed = 3,
    Cancelled = 4
}

public enum EnrollmentStatus
{
    Pending = 0,
    Active = 1,
    Completed = 2,
    Cancelled = 3,
    Refunded = 4
}

public enum SeatReservationStatus
{
    Pending = 0,
    Confirmed = 1,
    Expired = 2,
    Cancelled = 3
}

public sealed class ClassOffering
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    /// <summary>Human-readable reference shown to admins (e.g. CO-0001). Assigned on first save.</summary>
    public string ClassCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Grade { get; set; } // 12 or 13
    public string Medium { get; set; } = "Tamil"; // Tamil, Sinhala, English
    public ClassStatus Status { get; set; } = ClassStatus.Draft;
    /// <summary>Admin review feedback for the tutor; cleared when the course is published.</summary>
    public string? ChangesRequested { get; set; }
    public DateTimeOffset? ChangesRequestedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public ICollection<ClassSubject> ClassSubjects { get; set; } = new List<ClassSubject>();
    public ICollection<ClassBatch> ClassBatches { get; set; } = new List<ClassBatch>();
}

public sealed class ClassSubject
{
    public Guid ClassOfferingId { get; set; }
    public ClassOffering ClassOffering { get; set; } = null!;
    public Guid SubjectId { get; set; }
}

public sealed class ClassBatch
{
    public Guid Id { get; set; }
    public Guid ClassOfferingId { get; set; }
    public ClassOffering ClassOffering { get; set; } = null!;
    public string BatchName { get; set; } = string.Empty;
    public int Capacity { get; set; } = 20; // 1 to 20
    public BatchStatus Status { get; set; } = BatchStatus.Draft;
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    public byte[]? RowVersion { get; set; }

    public ICollection<BatchSchedule> BatchSchedules { get; set; } = new List<BatchSchedule>();
    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
    public ICollection<BatchSeatReservation> SeatReservations { get; set; } = new List<BatchSeatReservation>();
}

public sealed class BatchSchedule
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public ClassBatch Batch { get; set; } = null!;
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public string TimeZoneId { get; set; } = "Asia/Colombo";
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}

public enum TrialBookingStatus
{
    Booked = 0,
    Confirmed = 1,
    Completed = 2,
    Cancelled = 3
}

/// <summary>Free trial: one live session of a published batch, limited per student by the platform trial allowance.</summary>
public sealed class TrialBooking
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid BatchId { get; set; }
    public ClassBatch Batch { get; set; } = null!;
    public Guid LiveSessionId { get; set; }
    public TrialBookingStatus Status { get; set; } = TrialBookingStatus.Booked;
    public string? Note { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}

public sealed class BatchSeatReservation
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid BatchId { get; set; }
    public ClassBatch Batch { get; set; } = null!;
    public Guid? OrderId { get; set; }
    public SeatReservationStatus Status { get; set; } = SeatReservationStatus.Pending;
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Enrollment
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid BatchId { get; set; }
    public ClassBatch Batch { get; set; } = null!;
    public Guid? OrderId { get; set; }
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Active;
    public DateTimeOffset AccessStartsAtUtc { get; set; }
    public DateTimeOffset? AccessEndsAtUtc { get; set; }
    public DateTimeOffset EnrolledAtUtc { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>Admin hold: access to live classes and materials is paused until released.</summary>
    public DateTimeOffset? OnHoldAtUtc { get; set; }
    public string? HoldReason { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}
