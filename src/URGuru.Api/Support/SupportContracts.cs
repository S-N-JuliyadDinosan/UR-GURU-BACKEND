namespace URGuru.Api.Support;

public sealed record CreateSupportCaseRequest(string? CaseType, string? Subject, string? Description);
public sealed record UpdateSupportCaseRequest(string? Status, string? Priority, Guid? AssignedAdminId, string? Notes);
public sealed record SupportCaseResponse(Guid Id, string CaseType, string Priority, string Subject,
    string Description, string Status, DateTimeOffset CreatedAtUtc, DateTimeOffset? UpdatedAtUtc,
    DateTimeOffset? ResolvedAtUtc);
public sealed record SupportActionResponse(Guid Id, Guid ActorUserId, string ActionType, string Notes, DateTimeOffset CreatedAtUtc);
public sealed record AdminSupportCaseResponse(SupportCaseResponse Case, Guid ReporterUserId,
    Guid? AssignedAdminId, IReadOnlyList<SupportActionResponse> Actions);
public sealed record SupportPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);
