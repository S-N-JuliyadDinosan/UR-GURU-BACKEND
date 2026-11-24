namespace URGuru.Api.Profiles;

public sealed class UpdateTeacherProfileRequest
{
    public string? Headline { get; init; }
    public string? Bio { get; init; }
}

public sealed record TeacherProfileResponse(
    string Headline,
    string Bio,
    DateTimeOffset? UpdatedAtUtc
);
