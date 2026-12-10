using System.Text.Json.Serialization;

namespace URGuru.Api.Curriculum;

public sealed record StreamResponse(Guid Id, string Code, string Name, string Description);
public sealed record SubjectResponse(Guid Id, string Code, string Name, bool IsMandatory);
public sealed record SyllabusResponse(Guid Id, Guid SubjectId, string VersionName, int EffectiveYear, bool IsCurrent);
public sealed record TopicResponse(Guid Id, Guid SyllabusVersionId, int UnitNumber, string Name, int OrderIndex);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AcademicProfileRequest(int Grade, string? Medium, Guid StreamId, Guid[]? SubjectIds);
public sealed record AcademicProfileResponse(int Grade, string Medium, Guid StreamId, Guid[] SubjectIds,
    DateTimeOffset? UpdatedAtUtc);
