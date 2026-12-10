using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using URGuru.Api.Persistence;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Community.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Community;

public sealed class CommunityService(
    URGuruDbContext db,
    ILogger<CommunityService> logger,
    CommunityLiveUpdates liveUpdates)
{
    private const int MaxReplyDepth = 2;
    private const int MaxRepliesPerComment = 50;
    private const int MaxTotalRepliesPerPage = 250;

    private sealed record AuthorAttribution(string DisplayName, string Role, bool IsTeacherVerified);

    public async Task<IResult> GetFilterOptionsAsync(CancellationToken ct)
    {
        var streams = await db.Streams.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new ForumFilterStreamResponse(s.Id, s.Code, s.Name))
            .ToListAsync(ct);

        var activeStreamIds = streams.Select(s => s.Id).ToHashSet();

        var rawSubjects = await db.Subjects.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Name,
                StreamIds = s.StreamSubjects
                    .Where(ss => activeStreamIds.Contains(ss.StreamId))
                    .Select(ss => ss.StreamId)
                    .ToList()
            })
            .ToListAsync(ct);

        var subjects = rawSubjects
            .Select(s => new ForumFilterSubjectResponse(s.Id, s.Code, s.Name, s.StreamIds))
            .ToList();

        return Results.Ok(new ForumFilterOptionsResponse(streams, subjects));
    }

    public async Task<IResult> GetPostsAsync(
        Guid? streamId,
        Guid? subjectId,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        if (streamId.HasValue)
        {
            if (streamId.Value == Guid.Empty)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "StreamId must not be empty.");
            }

            var streamExists = await db.Streams.AsNoTracking()
                .AnyAsync(s => s.Id == streamId.Value && s.IsActive, ct);
            if (!streamExists)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not Found",
                    detail: "Stream not found or inactive.");
            }
        }

        if (subjectId.HasValue)
        {
            if (subjectId.Value == Guid.Empty)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "SubjectId must not be empty.");
            }

            var subjectExists = await db.Subjects.AsNoTracking()
                .AnyAsync(s => s.Id == subjectId.Value && s.IsActive, ct);
            if (!subjectExists)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not Found",
                    detail: "Subject not found or inactive.");
            }
        }

        int actualPage = page is null or < 1 ? 1 : page.Value;
        int actualPageSize = pageSize is null or < 1 ? 20 : Math.Min(pageSize.Value, 100);

        var query = db.ForumPosts.AsNoTracking()
            .Where(p => p.Status == ForumStatus.Active
                     && db.Subjects.Any(s => s.Id == p.SubjectId && s.IsActive));

        if (streamId.HasValue)
        {
            var targetStreamId = streamId.Value;
            query = query.Where(p =>
                db.StreamSubjects.Any(ss =>
                    ss.StreamId == targetStreamId &&
                    ss.SubjectId == p.SubjectId &&
                    ss.Stream.IsActive));
        }

        if (subjectId.HasValue)
        {
            var targetSubjectId = subjectId.Value;
            query = query.Where(p => p.SubjectId == targetSubjectId);
        }

        int totalCount = await query.CountAsync(ct);
        int totalPages = (int)Math.Ceiling(totalCount / (double)actualPageSize);

        var posts = await query
            .OrderByDescending(p => p.CreatedAtUtc)
            .ThenByDescending(p => p.Id)
            .Skip((actualPage - 1) * actualPageSize)
            .Take(actualPageSize)
            .ToListAsync(ct);

        if (posts.Count == 0)
        {
            return Results.Ok(new CommunityPagedResult<ForumPostSummaryResponse>(
                Items: [],
                Page: actualPage,
                PageSize: actualPageSize,
                TotalCount: totalCount,
                TotalPages: totalPages));
        }

        var postIds = posts.Select(p => p.Id).ToList();
        var postSubjectIds = posts.Select(p => p.SubjectId).Distinct().ToList();

        var subjectLookup = await db.Subjects.AsNoTracking()
            .Where(s => postSubjectIds.Contains(s.Id))
            .Select(s => new { s.Id, s.Name, s.Code })
            .ToDictionaryAsync(s => s.Id, ct);

        // Count active comments in one query
        var commentCounts = await db.ForumComments.AsNoTracking()
            .Where(c => postIds.Contains(c.ForumPostId) && c.Status == ForumStatus.Active)
            .GroupBy(c => c.ForumPostId)
            .Select(g => new { PostId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PostId, x => x.Count, ct);

        // Resolve author attributions in batch
        var authorAttributions = await ResolveAuthorAttributionsAsync(posts.Select(p => p.AuthorUserId), ct);

        var items = posts.Select(p =>
        {
            authorAttributions.TryGetValue(p.AuthorUserId, out var author);
            commentCounts.TryGetValue(p.Id, out var commentCount);
            subjectLookup.TryGetValue(p.SubjectId, out var subject);
            return new ForumPostSummaryResponse(
                Id: p.Id,
                SubjectId: p.SubjectId,
                Title: p.Title,
                Content: p.Content,
                AuthorDisplayName: author?.DisplayName ?? "User",
                AuthorRole: author?.Role ?? UserRoles.Student,
                IsTeacherVerified: author?.IsTeacherVerified ?? false,
                ActiveCommentCount: commentCount,
                CreatedAtUtc: p.CreatedAtUtc,
                UpdatedAtUtc: p.UpdatedAtUtc,
                SubjectName: subject?.Name ?? string.Empty,
                SubjectCode: subject?.Code ?? string.Empty);
        }).ToList();

        return Results.Ok(new CommunityPagedResult<ForumPostSummaryResponse>(
            Items: items,
            Page: actualPage,
            PageSize: actualPageSize,
            TotalCount: totalCount,
            TotalPages: totalPages));
    }

    public async Task<IResult> CreatePostAsync(
        ClaimsPrincipal principal,
        CreateForumPostRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (userId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        if (request.SubjectId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "SubjectId is required.");
        }

        var subject = await db.Subjects.AsNoTracking()
            .Where(s => s.Id == request.SubjectId && s.IsActive)
            .Select(s => new { s.Id, s.Name, s.Code })
            .FirstOrDefaultAsync(ct);
        if (subject is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Invalid or inactive subject.");
        }

        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 200)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Title is required and cannot exceed 200 characters.");
        }

        if (string.IsNullOrWhiteSpace(request.Content) || request.Content.Trim().Length > 4000)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Content is required and cannot exceed 4000 characters.");
        }

        var now = DateTimeOffset.UtcNow;
        var post = new ForumPost
        {
            Id = Guid.NewGuid(),
            SubjectId = request.SubjectId,
            AuthorUserId = userId,
            Title = request.Title.Trim(),
            Content = request.Content.Trim(),
            Status = ForumStatus.Active,
            CreatedAtUtc = now,
            UpdatedAtUtc = null
        };

        db.ForumPosts.Add(post);
        await db.SaveChangesAsync(ct);
        await liveUpdates.PublishAsync(new(post.SubjectId, post.Id, null, "PostCreated"));

        logger.LogInformation("Forum post {PostId} created by user {UserId} in subject {SubjectId}", post.Id, userId, request.SubjectId);

        var authorAttributions = await ResolveAuthorAttributionsAsync([userId], ct);
        authorAttributions.TryGetValue(userId, out var author);

        var response = new ForumPostSummaryResponse(
            Id: post.Id,
            SubjectId: post.SubjectId,
            Title: post.Title,
            Content: post.Content,
            AuthorDisplayName: author?.DisplayName ?? "User",
            AuthorRole: author?.Role ?? UserRoles.Student,
            IsTeacherVerified: author?.IsTeacherVerified ?? false,
            ActiveCommentCount: 0,
            CreatedAtUtc: post.CreatedAtUtc,
            UpdatedAtUtc: null,
            SubjectName: subject.Name,
            SubjectCode: subject.Code);

        return Results.Created($"/api/v1/community/posts/{post.Id}", response);
    }

    public async Task<IResult> GetCommentsAsync(
        Guid postId,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        var post = await db.ForumPosts.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == postId, ct);

        if (post == null || post.Status != ForumStatus.Active)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Post not found or inactive.");
        }

        int actualPage = page is null or < 1 ? 1 : page.Value;
        int actualPageSize = pageSize is null or < 1 ? 20 : Math.Min(pageSize.Value, 100);

        // Bounded database retrieval:
        // Top-level comments are active comments that have no parent, OR whose parent is not active (orphans promoted to top-level)
        var rootCommentsQuery = db.ForumComments.AsNoTracking()
            .Where(c => c.ForumPostId == postId && c.Status == ForumStatus.Active &&
                (!c.ParentCommentId.HasValue || !db.ForumComments.Any(p => p.Id == c.ParentCommentId.Value && p.Status == ForumStatus.Active)));

        int totalCount = await rootCommentsQuery.CountAsync(ct);
        int totalPages = (int)Math.Ceiling(totalCount / (double)actualPageSize);

        var pagedRoots = await rootCommentsQuery
            .OrderBy(c => c.CreatedAtUtc)
            .ThenBy(c => c.Id)
            .Skip((actualPage - 1) * actualPageSize)
            .Take(actualPageSize)
            .ToListAsync(ct);

        if (pagedRoots.Count == 0)
        {
            return Results.Ok(new CommunityPagedResult<ForumCommentResponse>(
                Items: [],
                Page: actualPage,
                PageSize: actualPageSize,
                TotalCount: totalCount,
                TotalPages: totalPages));
        }

        var rootIds = pagedRoots.Select(r => r.Id).ToList();

        // Level 1: Fetch active direct replies to the current page's root comments
        var level1Replies = await db.ForumComments.AsNoTracking()
            .Where(c => c.ForumPostId == postId && c.Status == ForumStatus.Active && c.ParentCommentId.HasValue && rootIds.Contains(c.ParentCommentId.Value))
            .OrderBy(c => c.CreatedAtUtc)
            .ThenBy(c => c.Id)
            .Take(MaxTotalRepliesPerPage)
            .ToListAsync(ct);

        var level1Ids = level1Replies.Select(r => r.Id).ToList();

        // Level 2: Fetch active replies to the Level 1 replies
        List<ForumComment> level2Replies = [];
        if (level1Ids.Count > 0)
        {
            level2Replies = await db.ForumComments.AsNoTracking()
                .Where(c => c.ForumPostId == postId && c.Status == ForumStatus.Active && c.ParentCommentId.HasValue && level1Ids.Contains(c.ParentCommentId.Value))
                .OrderBy(c => c.CreatedAtUtc)
                .ThenBy(c => c.Id)
                .Take(MaxTotalRepliesPerPage)
                .ToListAsync(ct);
        }

        var allAuthorIds = pagedRoots.Select(c => c.AuthorUserId)
            .Concat(level1Replies.Select(c => c.AuthorUserId))
            .Concat(level2Replies.Select(c => c.AuthorUserId));

        var authorAttributions = await ResolveAuthorAttributionsAsync(allAuthorIds, ct);

        var level2ByParent = level2Replies
            .GroupBy(c => c.ParentCommentId!.Value)
            .ToDictionary(g => g.Key, g => g.Take(MaxRepliesPerComment).ToList());

        var level1ByParent = level1Replies
            .GroupBy(c => c.ParentCommentId!.Value)
            .ToDictionary(g => g.Key, g => g.Take(MaxRepliesPerComment).ToList());

        ForumCommentResponse BuildLevel1Dto(ForumComment l1)
        {
            authorAttributions.TryGetValue(l1.AuthorUserId, out var l1Author);
            var replies = new List<ForumCommentResponse>();
            if (level2ByParent.TryGetValue(l1.Id, out var directL2s))
            {
                foreach (var l2 in directL2s)
                {
                    authorAttributions.TryGetValue(l2.AuthorUserId, out var l2Author);
                    replies.Add(new ForumCommentResponse(
                        Id: l2.Id,
                        ForumPostId: l2.ForumPostId,
                        ParentCommentId: l1.Id,
                        Content: l2.Content,
                        AuthorDisplayName: l2Author?.DisplayName ?? "User",
                        AuthorRole: l2Author?.Role ?? UserRoles.Student,
                        IsTeacherVerified: l2Author?.IsTeacherVerified ?? false,
                        CreatedAtUtc: l2.CreatedAtUtc,
                        UpdatedAtUtc: l2.UpdatedAtUtc,
                        Replies: []));
                }
            }

            return new ForumCommentResponse(
                Id: l1.Id,
                ForumPostId: l1.ForumPostId,
                ParentCommentId: l1.ParentCommentId,
                Content: l1.Content,
                AuthorDisplayName: l1Author?.DisplayName ?? "User",
                AuthorRole: l1Author?.Role ?? UserRoles.Student,
                IsTeacherVerified: l1Author?.IsTeacherVerified ?? false,
                CreatedAtUtc: l1.CreatedAtUtc,
                UpdatedAtUtc: l1.UpdatedAtUtc,
                Replies: replies);
        }

        var items = pagedRoots.Select(root =>
        {
            authorAttributions.TryGetValue(root.AuthorUserId, out var rootAuthor);
            var replies = new List<ForumCommentResponse>();
            if (level1ByParent.TryGetValue(root.Id, out var directL1s))
            {
                foreach (var l1 in directL1s)
                {
                    replies.Add(BuildLevel1Dto(l1));
                }
            }

            return new ForumCommentResponse(
                Id: root.Id,
                ForumPostId: root.ForumPostId,
                ParentCommentId: null, // Root comments and promoted orphans have ParentCommentId null in response
                Content: root.Content,
                AuthorDisplayName: rootAuthor?.DisplayName ?? "User",
                AuthorRole: rootAuthor?.Role ?? UserRoles.Student,
                IsTeacherVerified: rootAuthor?.IsTeacherVerified ?? false,
                CreatedAtUtc: root.CreatedAtUtc,
                UpdatedAtUtc: root.UpdatedAtUtc,
                Replies: replies);
        }).ToList();

        return Results.Ok(new CommunityPagedResult<ForumCommentResponse>(
            Items: items,
            Page: actualPage,
            PageSize: actualPageSize,
            TotalCount: totalCount,
            TotalPages: totalPages));
    }

    public async Task<IResult> CreateCommentAsync(
        Guid postId,
        ClaimsPrincipal principal,
        CreateForumCommentRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (userId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        var post = await db.ForumPosts.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == postId, ct);

        if (post == null || post.Status != ForumStatus.Active)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Post not found or inactive.");
        }

        if (string.IsNullOrWhiteSpace(request.Content) || request.Content.Trim().Length > 4000)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Content is required and cannot exceed 4000 characters.");
        }

        if (request.ParentCommentId.HasValue)
        {
            var parent = await db.ForumComments.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.ParentCommentId.Value, ct);

            if (parent == null)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Parent comment not found.");
            }

            if (parent.ForumPostId != postId)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Parent comment belongs to a different post.");
            }

            if (parent.Status != ForumStatus.Active)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Cannot reply to an inactive or moderated comment.");
            }

            // Reject replies exceeding max nesting depth
            int parentDepth = 0;
            var current = parent;
            while (current.ParentCommentId.HasValue)
            {
                parentDepth++;
                if (parentDepth >= MaxReplyDepth)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: $"Maximum reply nesting depth of {MaxReplyDepth} exceeded.");
                }

                current = await db.ForumComments.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == current.ParentCommentId.Value, ct);
                if (current == null)
                {
                    break;
                }
            }
        }

        var now = DateTimeOffset.UtcNow;
        var comment = new ForumComment
        {
            Id = Guid.NewGuid(),
            ForumPostId = postId,
            AuthorUserId = userId,
            ParentCommentId = request.ParentCommentId,
            Content = request.Content.Trim(),
            Status = ForumStatus.Active,
            CreatedAtUtc = now,
            UpdatedAtUtc = null
        };

        db.ForumComments.Add(comment);
        await db.SaveChangesAsync(ct);
        await liveUpdates.PublishAsync(new(post.SubjectId, postId, comment.Id, "CommentCreated"));

        logger.LogInformation("Forum comment {CommentId} created on post {PostId} by user {UserId}", comment.Id, postId, userId);

        var authorAttributions = await ResolveAuthorAttributionsAsync([userId], ct);
        authorAttributions.TryGetValue(userId, out var author);

        var response = new ForumCommentResponse(
            Id: comment.Id,
            ForumPostId: comment.ForumPostId,
            ParentCommentId: comment.ParentCommentId,
            Content: comment.Content,
            AuthorDisplayName: author?.DisplayName ?? "User",
            AuthorRole: author?.Role ?? UserRoles.Student,
            IsTeacherVerified: author?.IsTeacherVerified ?? false,
            CreatedAtUtc: comment.CreatedAtUtc,
            UpdatedAtUtc: null,
            Replies: []);

        return Results.Created($"/api/v1/community/posts/{postId}/comments/{comment.Id}", response);
    }

    public async Task<IResult> ReportContentAsync(
        ClaimsPrincipal principal,
        CreateForumReportRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (userId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        bool hasPost = request.PostId.HasValue && request.PostId.Value != Guid.Empty;
        bool hasComment = request.CommentId.HasValue && request.CommentId.Value != Guid.Empty;

        if ((hasPost && hasComment) || (!hasPost && !hasComment))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Exactly one of PostId or CommentId must be specified.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Reason is required and cannot exceed 1000 characters.");
        }

        if (hasPost)
        {
            var post = await db.ForumPosts.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.PostId!.Value, ct);
            if (post == null || post.Status == ForumStatus.Deleted)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not Found",
                    detail: "Target post not found.");
            }
        }
        else
        {
            var comment = await db.ForumComments.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.CommentId!.Value, ct);
            if (comment == null || comment.Status == ForumStatus.Deleted)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not Found",
                    detail: "Target comment not found.");
            }
        }

        var alreadyReported = await db.ForumReports.AsNoTracking()
            .AnyAsync(r => r.ReportedByUserId == userId &&
                ((hasPost && r.ForumPostId == request.PostId) ||
                 (hasComment && r.ForumCommentId == request.CommentId)), ct);

        if (alreadyReported)
        {
            return Results.Conflict(new { error = "You have already reported this content." });
        }

        var report = new ForumReport
        {
            Id = Guid.NewGuid(),
            ReportedByUserId = userId,
            ForumPostId = hasPost ? request.PostId : null,
            ForumCommentId = hasComment ? request.CommentId : null,
            Reason = request.Reason.Trim(),
            Status = ForumReportStatus.Pending,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        db.ForumReports.Add(report);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateReportIndexViolation(ex))
        {
            return Results.Conflict(new { error = "You have already reported this content." });
        }

        logger.LogInformation("Content reported by user {UserId}. Post: {PostId}, Comment: {CommentId}", userId, request.PostId, request.CommentId);

        return Results.Created(
            $"/api/v1/community/reports/{report.Id}",
            new ForumReportResponse(report.Id, report.Status.ToString(), "Report submitted successfully."));
    }

    public async Task<IResult> GetReportsAsync(
        string? status,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        int actualPage = page ?? 1;
        int actualPageSize = pageSize ?? 20;
        if (actualPage < 1 || actualPageSize < 1 || actualPageSize > 100 || (long)(actualPage - 1) * actualPageSize > int.MaxValue)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Invalid pagination; page starts at 1 and pageSize must be 1–100.");
        }

        var query = db.ForumReports.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ForumReportStatus>(status.Trim(), true, out var parsedStatus) ||
                !Enum.GetNames<ForumReportStatus>().Any(n => n.Equals(status.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Status must be Pending, Reviewed, Dismissed, or Actioned.");
            }
            query = query.Where(r => r.Status == parsedStatus);
        }

        var totalCount = await query.CountAsync(ct);
        var totalPages = (int)Math.Ceiling(totalCount / (double)actualPageSize);

        var reports = await query
            .Include(r => r.ForumPost)
            .Include(r => r.ForumComment)
                .ThenInclude(c => c!.ForumPost)
            .OrderBy(r => r.Status == ForumReportStatus.Pending ? 0 : 1)
            .ThenByDescending(r => r.CreatedAtUtc)
            .ThenBy(r => r.Id)
            .Skip((actualPage - 1) * actualPageSize)
            .Take(actualPageSize)
            .ToListAsync(ct);

        var items = reports.Select(r =>
        {
            var isPost = r.ForumPostId.HasValue && r.ForumPost is not null;
            var contentId = isPost ? r.ForumPostId!.Value : r.ForumCommentId ?? Guid.Empty;
            var postId = isPost ? r.ForumPost!.Id : r.ForumComment?.ForumPostId ?? Guid.Empty;
            var subjectId = isPost ? r.ForumPost!.SubjectId : r.ForumComment?.ForumPost?.SubjectId ?? Guid.Empty;
            var rawText = isPost ? r.ForumPost!.Content : r.ForumComment?.Content ?? string.Empty;
            var preview = rawText.Length > 240 ? rawText[..240] + "…" : rawText;
            var contentStatus = isPost ? r.ForumPost!.Status.ToString() : r.ForumComment?.Status.ToString() ?? "Unknown";

            return new AdminCommunityReportResponse(
                ReportId: r.Id,
                ContentType: isPost ? "Post" : "Comment",
                ContentId: contentId,
                PostId: postId,
                SubjectId: subjectId,
                ContentTitle: isPost ? r.ForumPost!.Title : null,
                ContentPreview: preview,
                ContentStatus: contentStatus,
                ReportReason: r.Reason,
                ReportStatus: r.Status.ToString(),
                ReportedByUserId: r.ReportedByUserId,
                ReviewedByAdminId: r.ReviewedByAdminId,
                ReviewedAtUtc: r.ReviewedAtUtc,
                CreatedAtUtc: r.CreatedAtUtc);
        }).ToList();

        return Results.Ok(new CommunityPagedResult<AdminCommunityReportResponse>(
            Items: items,
            Page: actualPage,
            PageSize: actualPageSize,
            TotalCount: totalCount,
            TotalPages: totalPages));
    }

    public async Task<IResult> ModerateContentStatusAsync(
        Guid contentId,
        string? contentType,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        UpdateContentStatusRequest request,
        CancellationToken ct)
    {
        var adminId = GetUserId(principal);
        if (adminId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        if (request.Status != ForumStatus.Hidden && request.Status != ForumStatus.Deleted)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Moderation status must be either Hidden or Deleted.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Audit reason is required and cannot exceed 1000 characters.");
        }

        bool isPost = false;
        ForumStatus oldStatus;

        if (string.Equals(contentType, "post", StringComparison.OrdinalIgnoreCase))
        {
            var post = await db.ForumPosts.FirstOrDefaultAsync(p => p.Id == contentId, ct);
            if (post == null)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not Found",
                    detail: "Forum post not found.");
            }

            isPost = true;
            oldStatus = post.Status;
            post.Status = request.Status;
            post.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }
        else if (string.Equals(contentType, "comment", StringComparison.OrdinalIgnoreCase))
        {
            var comment = await db.ForumComments.FirstOrDefaultAsync(c => c.Id == contentId, ct);
            if (comment == null)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not Found",
                    detail: "Forum comment not found.");
            }

            oldStatus = comment.Status;
            comment.Status = request.Status;
            comment.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }
        else
        {
            // Unspecified contentType: check post first, then comment
            var post = await db.ForumPosts.FirstOrDefaultAsync(p => p.Id == contentId, ct);
            if (post != null)
            {
                isPost = true;
                oldStatus = post.Status;
                post.Status = request.Status;
                post.UpdatedAtUtc = DateTimeOffset.UtcNow;
            }
            else
            {
                var comment = await db.ForumComments.FirstOrDefaultAsync(c => c.Id == contentId, ct);
                if (comment != null)
                {
                    oldStatus = comment.Status;
                    comment.Status = request.Status;
                    comment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                }
                else
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        title: "Not Found",
                        detail: "Content not found.");
                }
            }
        }

        var now = DateTimeOffset.UtcNow;

        // Atomically update matching pending reports to Actioned
        var matchingReports = isPost
            ? await db.ForumReports.Where(r => r.ForumPostId == contentId && r.Status == ForumReportStatus.Pending).ToListAsync(ct)
            : await db.ForumReports.Where(r => r.ForumCommentId == contentId && r.Status == ForumReportStatus.Pending).ToListAsync(ct);

        foreach (var report in matchingReports)
        {
            report.Status = ForumReportStatus.Actioned;
            report.ReviewedByAdminId = adminId;
            report.ReviewedAtUtc = now;
        }

        // Atomically record audit log
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = adminId,
            ActionType = "Community.ModerateContent",
            EntityType = isPost ? "ForumPost" : "ForumComment",
            EntityId = contentId.ToString(),
            Description = $"Admin moderated {(isPost ? "post" : "comment")} {contentId} to {request.Status}. Reason: {request.Reason.Trim()}",
            BeforeData = JsonSerializer.Serialize(new { Status = oldStatus.ToString() }),
            AfterData = JsonSerializer.Serialize(new { Status = request.Status.ToString(), Reason = request.Reason.Trim() }),
            CreatedAtUtc = now,
            CorrelationId = httpContext?.TraceIdentifier,
            IpAddress = httpContext?.Connection.RemoteIpAddress?.ToString()
        });

        var changedPostId = isPost ? contentId : await db.ForumComments.AsNoTracking()
            .Where(comment => comment.Id == contentId).Select(comment => comment.ForumPostId).SingleAsync(ct);
        var changedSubjectId = await db.ForumPosts.AsNoTracking()
            .Where(post => post.Id == changedPostId).Select(post => post.SubjectId).SingleAsync(ct);

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Content {ContentId} moderated to {Status} by admin {AdminId}", contentId, request.Status, adminId);
        await liveUpdates.PublishAsync(new(changedSubjectId, changedPostId,
            isPost ? null : contentId, "ContentModerated"));

        return Results.Ok(new ModerateContentResponse(
            ContentId: contentId,
            ContentType: isPost ? "Post" : "Comment",
            Status: request.Status.ToString(),
            ActionedReportsCount: matchingReports.Count,
            ModeratedAtUtc: now));
    }

    private static Guid GetUserId(ClaimsPrincipal principal)
    {
        var idClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(idClaim, out var id) ? id : Guid.Empty;
    }

    private async Task<Dictionary<Guid, AuthorAttribution>> ResolveAuthorAttributionsAsync(
        IEnumerable<Guid> authorUserIds,
        CancellationToken ct)
    {
        var distinctIds = authorUserIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinctIds.Count == 0) return [];

        var users = await db.Users.AsNoTracking()
            .Where(u => distinctIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName })
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var teacherProfiles = await db.TeacherProfiles.AsNoTracking()
            .Where(tp => distinctIds.Contains(tp.UserId))
            .Select(tp => new { tp.UserId, tp.VerificationStatus })
            .ToDictionaryAsync(tp => tp.UserId, ct);

        var result = new Dictionary<Guid, AuthorAttribution>();
        foreach (var userId in distinctIds)
        {
            users.TryGetValue(userId, out var fullName);
            teacherProfiles.TryGetValue(userId, out var teacher);

            if (teacher != null)
            {
                var displayName = !string.IsNullOrWhiteSpace(fullName) ? fullName.Trim() : "Teacher";
                var isVerified = teacher.VerificationStatus == VerificationStatus.Approved;
                result[userId] = new AuthorAttribution(displayName, UserRoles.Teacher, isVerified);
            }
            else
            {
                var displayName = DeriveSafeStudentDisplayName(fullName);
                result[userId] = new AuthorAttribution(displayName, UserRoles.Student, false);
            }
        }

        return result;
    }

    private static string DeriveSafeStudentDisplayName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return "Student";
        }

        var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var initials = parts
            .Where(p => !string.IsNullOrEmpty(p) && char.IsLetter(p[0]))
            .Select(p => $"{char.ToUpperInvariant(p[0])}.")
            .ToList();

        if (initials.Count == 0)
        {
            return "Student";
        }

        return string.Join(" ", initials);
    }

    private static bool IsDuplicateReportIndexViolation(DbUpdateException ex)
    {
        Exception? current = ex;
        while (current != null)
        {
            if (current is SqlException sqlEx)
            {
                if (sqlEx.Number is 2601 or 2627)
                {
                    var msg = sqlEx.Message;
                    if (msg.Contains("IX_ForumReports_ReportedByUserId_ForumPostId", StringComparison.OrdinalIgnoreCase) ||
                        msg.Contains("IX_ForumReports_ReportedByUserId_ForumCommentId", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            current = current.InnerException;
        }

        return false;
    }
}
