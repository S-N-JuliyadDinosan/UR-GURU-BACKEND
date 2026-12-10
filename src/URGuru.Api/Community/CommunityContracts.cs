using System;
using System.Collections.Generic;
using URGuru.Modules.Community.Domain;

namespace URGuru.Api.Community;

public sealed record CreateForumPostRequest(
    Guid SubjectId,
    string Title,
    string Content
);

public sealed record CreateForumCommentRequest(
    string Content,
    Guid? ParentCommentId
);

public sealed record CreateForumReportRequest(
    Guid? PostId,
    Guid? CommentId,
    string Reason
);

public sealed record UpdateContentStatusRequest(
    ForumStatus Status,
    string Reason
);

public sealed record ForumPostSummaryResponse(
    Guid Id,
    Guid SubjectId,
    string Title,
    string Content,
    string AuthorDisplayName,
    string AuthorRole,
    bool IsTeacherVerified,
    int ActiveCommentCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    string SubjectName = "",
    string SubjectCode = ""
);

public sealed record ForumFilterStreamResponse(
    Guid Id,
    string Code,
    string Name
);

public sealed record ForumFilterSubjectResponse(
    Guid Id,
    string Code,
    string Name,
    IReadOnlyList<Guid> StreamIds
);

public sealed record ForumFilterOptionsResponse(
    IReadOnlyList<ForumFilterStreamResponse> Streams,
    IReadOnlyList<ForumFilterSubjectResponse> Subjects
);

public sealed record ForumCommentResponse(
    Guid Id,
    Guid ForumPostId,
    Guid? ParentCommentId,
    string Content,
    string AuthorDisplayName,
    string AuthorRole,
    bool IsTeacherVerified,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    IReadOnlyList<ForumCommentResponse> Replies
);

public sealed record ForumReportResponse(
    Guid ReportId,
    string Status,
    string Message
);

public sealed record ModerateContentResponse(
    Guid ContentId,
    string ContentType,
    string Status,
    int ActionedReportsCount,
    DateTimeOffset ModeratedAtUtc
);

public sealed record AdminCommunityReportResponse(
    Guid ReportId,
    string ContentType,
    Guid ContentId,
    Guid PostId,
    Guid SubjectId,
    string? ContentTitle,
    string ContentPreview,
    string ContentStatus,
    string ReportReason,
    string ReportStatus,
    Guid ReportedByUserId,
    Guid? ReviewedByAdminId,
    DateTimeOffset? ReviewedAtUtc,
    DateTimeOffset CreatedAtUtc
);

public sealed record CommunityPagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);
