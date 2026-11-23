namespace URGuru.Modules.Profiles.Domain.Entities;

public sealed class StudentLearningPreference
{
    public Guid StudentId { get; set; }
    public string? PreferredMediumCode { get; set; }
    public bool NotificationEnabled { get; set; }
    public bool StudyReminderEnabled { get; set; }
    public DateTime UpdatedAt { get; set; }
}
