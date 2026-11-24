namespace URGuru.Api.Profiles;

public sealed class UpdateStudentProfileRequest
{
    public int? Grade { get; init; }
    public string? Medium { get; init; }
    public Guid? StreamId { get; init; }
    public string? School { get; init; }
    public string? District { get; init; }
}

public sealed record StudentProfileResponse(
    int Grade,
    string Medium,
    Guid StreamId,
    string School,
    string District,
    DateTimeOffset? UpdatedAtUtc
);
