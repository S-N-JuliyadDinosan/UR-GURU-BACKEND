namespace URGuru.Api.Users;

public sealed record CurrentUserResponse(
    Guid UserId,
    string Email,
    string FullName,
    IReadOnlyList<string> Roles,
    bool EmailConfirmed,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    StudentProfileDetails? StudentProfile,
    TeacherProfileDetails? TeacherProfile
);

public sealed record StudentProfileDetails(
    int Grade,
    string Medium,
    Guid StreamId,
    string School,
    string District
);

public sealed record TeacherProfileDetails(
    string Headline,
    string Bio,
    string VerificationStatus
);
