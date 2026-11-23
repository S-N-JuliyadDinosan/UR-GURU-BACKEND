namespace URGuru.Modules.Classes.Domain.Entities;

public sealed class ClassSchedule
{
    public Guid ScheduleId { get; set; }
    public Guid? BatchId { get; set; }
    public byte? Weekday { get; set; }
    public TimeOnly? LocalStart { get; set; }
    public string? Timezone { get; set; }
    public TimeOnly? LocalEnd { get; set; }
    public DateOnly? EffectiveFromDate { get; set; }
    public DateOnly? EffectiveToDate { get; set; }
    public bool? IsActive { get; set; }
}
