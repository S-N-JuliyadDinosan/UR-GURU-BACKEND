using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Community.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Community;

public sealed record CreatePostRequest(Guid SubjectId, string Title, string Content);
public sealed record CreateCommentRequest(string Content, Guid? ParentCommentId);
public sealed record ReportContentRequest(Guid? PostId, Guid? CommentId, string Reason);
public sealed record ModerateContentRequest(string ContentType, string Status, string Reason);
public sealed record ForumAuthorDto(Guid UserId, string Name, bool IsVerifiedTeacher);
public sealed record ForumPostDto(Guid Id, Guid SubjectId, string Title, string Content, ForumAuthorDto Author,
    string Status, int CommentCount, DateTimeOffset CreatedAtUtc);
public sealed record ForumCommentDto(Guid Id, Guid PostId, Guid? ParentCommentId, string Content, ForumAuthorDto Author,
    bool IsTeacherAnswer, string Status, DateTimeOffset CreatedAtUtc);
public sealed record ForumReportDto(Guid Id, Guid? PostId, Guid? CommentId, string Reason, string Status,
    DateTimeOffset CreatedAtUtc);
public sealed record AdminForumReportRow(Guid Id, Guid? PostId, Guid? CommentId, string ContentPreview,
    string ContentStatus, string Reason, string ReportedBy, string Status, DateTimeOffset CreatedAtUtc);
public sealed record ReportStatsResponse(int Total, int Pending, int Actioned, int Dismissed, int FlaggedContent);
public sealed record ModerationResult(Guid ContentId, string ContentType, string Status, int ReportsResolved);

public static partial class CommunityEndpoints
{
    private const int PostsPerHour = 5;
    private const int CommentsPerHour = 20;
    private const int AutoFlagReportThreshold = 3;

    [GeneratedRegex(@"(https?://|www\.)", RegexOptions.IgnoreCase)]
    private static partial Regex LinkPattern();

    public static IEndpointRouteBuilder MapCommunityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/community").WithTags("Community").NoStore()
            .RequireAuthorization(AuthorizationPolicies.ActiveUser);
        group.MapGet("/posts", Posts).Produces<PagedResult<ForumPostDto>>(200).ProducesProblem(400)
            .WithSummary("List subject discussion posts");
        group.MapPost("/posts", CreatePost).RequireAuthorization(p => p.RequireRole("Student", "Teacher"))
            .Produces<ForumPostDto>(201).ProducesProblem(400).ProducesProblem(429).WithSummary("Create post / question");
        group.MapGet("/posts/{postId:guid}/comments", Comments).Produces<IReadOnlyList<ForumCommentDto>>(200)
            .ProducesProblem(404).WithSummary("List comments");
        group.MapPost("/posts/{postId:guid}/comments", CreateComment)
            .RequireAuthorization(p => p.RequireRole("Student", "Teacher"))
            .Produces<ForumCommentDto>(201).ProducesProblem(400).ProducesProblem(404).ProducesProblem(429)
            .WithSummary("Add comment / teacher answer");
        group.MapPost("/reports", Report).Produces<ForumReportDto>(201).ProducesProblem(400).ProducesProblem(404)
            .ProducesProblem(409).WithSummary("Report content");

        var admin = app.MapGroup("/api/v1/admin/community").WithTags("Community").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        admin.MapGet("/reports/stats", ReportStats).Produces<ReportStatsResponse>(200).WithSummary("Content report counters");
        admin.MapGet("/reports", AdminReports).Produces<PagedResult<AdminForumReportRow>>(200)
            .WithSummary("List content reports (admin)");
        admin.MapPatch("/content/{contentId:guid}/status", Moderate).Produces<ModerationResult>(200)
            .ProducesProblem(400).ProducesProblem(404).WithSummary("Hide or remove forum content");
        return app;
    }

    private static readonly ForumStatus[] Visible = [ForumStatus.Active, ForumStatus.Flagged];

    private static async Task<Dictionary<Guid, ForumAuthorDto>> AuthorsAsync(URGuruDbContext db, IEnumerable<Guid> ids,
        CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        var rows = await db.Users.AsNoTracking().Where(u => list.Contains(u.Id))
            .Select(u => new
            {
                u.Id, u.FullName,
                Teacher = db.TeacherProfiles.Any(t => t.UserId == u.Id && t.VerificationStatus == VerificationStatus.Approved)
            }).ToListAsync(ct);
        return rows.ToDictionary(r => r.Id, r => new ForumAuthorDto(r.Id, r.FullName, r.Teacher));
    }

    private static string? ValidateText(string? value, int max, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return $"{field} is required.";
        if (value.Trim().Length > max) return $"{field} must be at most {max} characters.";
        if (LinkPattern().IsMatch(value)) return "External links are not allowed in the community forum.";
        return null;
    }

    private static async Task<IResult> Posts(Guid? subjectId, string? search, int? page, int? pageSize,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var query = db.ForumPosts.AsNoTracking().Where(x => Visible.Contains(x.Status));
        if (subjectId is not null) query = query.Where(x => x.SubjectId == subjectId);
        if (ApiCommon.Clean(search) is { } s)
        {
            if (s.Length > 100) return ApiCommon.Problem(400, "Search too long");
            query = query.Where(x => x.Title.Contains(s) || x.Content.Contains(s));
        }
        var paged = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.SubjectId, x.Title, x.Content, x.AuthorUserId, x.Status, x.CreatedAtUtc,
                Comments = x.Comments.Count(c => c.Status == ForumStatus.Active || c.Status == ForumStatus.Flagged) })
            .ToPagedAsync(p, size, ct);
        var authors = await AuthorsAsync(db, paged.Items.Select(x => x.AuthorUserId), ct);
        return Results.Ok(new PagedResult<ForumPostDto>(paged.Items.Select(x => new ForumPostDto(x.Id, x.SubjectId,
            x.Title, x.Content, authors[x.AuthorUserId], x.Status.ToString(), x.Comments, x.CreatedAtUtc)).ToList(),
            paged.Page, paged.PageSize, paged.TotalCount, paged.TotalPages));
    }

    private static async Task<IResult> CreatePost(CreatePostRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        if ((ValidateText(request.Title, 200, "Title") ?? ValidateText(request.Content, 5000, "Content")) is { } invalid)
            return ApiCommon.Problem(400, "Invalid post", invalid);
        if (!await db.Subjects.AnyAsync(s => s.Id == request.SubjectId && s.IsActive, ct))
            return ApiCommon.Problem(400, "Unknown subject");
        var now = time.GetUtcNow();
        if (await db.ForumPosts.CountAsync(x => x.AuthorUserId == userId && x.CreatedAtUtc > now.AddHours(-1), ct) >= PostsPerHour)
            return ApiCommon.Problem(429, "Slow down", $"You can create up to {PostsPerHour} posts per hour.");
        var post = new ForumPost
        {
            Id = Guid.NewGuid(), SubjectId = request.SubjectId, AuthorUserId = userId, Title = request.Title.Trim(),
            Content = request.Content.Trim(), Status = ForumStatus.Active, CreatedAtUtc = now
        };
        db.ForumPosts.Add(post);
        await db.SaveChangesAsync(ct);
        var author = (await AuthorsAsync(db, [userId], ct))[userId];
        return Results.Created($"/api/v1/community/posts/{post.Id}", new ForumPostDto(post.Id, post.SubjectId,
            post.Title, post.Content, author, post.Status.ToString(), 0, post.CreatedAtUtc));
    }

    private static async Task<IResult> Comments(Guid postId, URGuruDbContext db, CancellationToken ct)
    {
        if (!await db.ForumPosts.AnyAsync(x => x.Id == postId && Visible.Contains(x.Status), ct))
            return ApiCommon.NotFound("Post");
        var rows = await db.ForumComments.AsNoTracking()
            .Where(c => c.ForumPostId == postId && Visible.Contains(c.Status))
            .OrderBy(c => c.CreatedAtUtc).ThenBy(c => c.Id).Take(500).ToListAsync(ct);
        var authors = await AuthorsAsync(db, rows.Select(r => r.AuthorUserId), ct);
        return Results.Ok(rows.Select(c => new ForumCommentDto(c.Id, c.ForumPostId, c.ParentCommentId, c.Content,
            authors[c.AuthorUserId], authors[c.AuthorUserId].IsVerifiedTeacher, c.Status.ToString(),
            c.CreatedAtUtc)).ToList());
    }

    private static async Task<IResult> CreateComment(Guid postId, CreateCommentRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        if (ValidateText(request.Content, 3000, "Content") is { } invalid)
            return ApiCommon.Problem(400, "Invalid comment", invalid);
        var post = await db.ForumPosts.SingleOrDefaultAsync(x => x.Id == postId && Visible.Contains(x.Status), ct);
        if (post is null) return ApiCommon.NotFound("Post");
        if (request.ParentCommentId is { } parent && !await db.ForumComments.AnyAsync(c => c.Id == parent &&
                c.ForumPostId == postId && Visible.Contains(c.Status), ct))
            return ApiCommon.Problem(400, "Invalid parent comment");
        var now = time.GetUtcNow();
        if (await db.ForumComments.CountAsync(c => c.AuthorUserId == userId && c.CreatedAtUtc > now.AddHours(-1), ct)
            >= CommentsPerHour)
            return ApiCommon.Problem(429, "Slow down", $"You can post up to {CommentsPerHour} comments per hour.");
        var comment = new ForumComment
        {
            Id = Guid.NewGuid(), ForumPostId = postId, AuthorUserId = userId, ParentCommentId = request.ParentCommentId,
            Content = request.Content.Trim(), Status = ForumStatus.Active, CreatedAtUtc = now
        };
        db.ForumComments.Add(comment);
        var author = (await AuthorsAsync(db, [userId], ct))[userId];
        if (post.AuthorUserId != userId)
            db.Notify(post.AuthorUserId, author.IsVerifiedTeacher ? "ForumTeacherAnswer" : "ForumReply",
                author.IsVerifiedTeacher ? "A teacher answered your question" : "New reply to your post",
                $"New reply on '{post.Title}'.", "ForumPost", post.Id, now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/community/posts/{postId}/comments", new ForumCommentDto(comment.Id, postId,
            comment.ParentCommentId, comment.Content, author, author.IsVerifiedTeacher, comment.Status.ToString(),
            comment.CreatedAtUtc));
    }

    private static async Task<IResult> Report(ReportContentRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        if ((request.PostId is null) == (request.CommentId is null))
            return ApiCommon.Problem(400, "Invalid target", "Report exactly one of postId or commentId.");
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length > 1000) return ApiCommon.Problem(400, "Reason required (max 1000).");
        ForumPost? post = null;
        ForumComment? comment = null;
        if (request.PostId is { } pid)
            post = await db.ForumPosts.SingleOrDefaultAsync(x => x.Id == pid && Visible.Contains(x.Status), ct);
        else
            comment = await db.ForumComments.SingleOrDefaultAsync(x => x.Id == request.CommentId && Visible.Contains(x.Status), ct);
        if (post is null && comment is null) return ApiCommon.NotFound("Content");
        if (await db.ForumReports.AnyAsync(r => r.ReportedByUserId == userId && r.Status == ForumReportStatus.Pending &&
                r.ForumPostId == request.PostId && r.ForumCommentId == request.CommentId, ct))
            return ApiCommon.Problem(409, "Already reported", "You already reported this content.");
        var now = time.GetUtcNow();
        var report = new ForumReport
        {
            Id = Guid.NewGuid(), ReportedByUserId = userId, ForumPostId = request.PostId,
            ForumCommentId = request.CommentId, Reason = reason, Status = ForumReportStatus.Pending, CreatedAtUtc = now
        };
        db.ForumReports.Add(report);
        var pending = await db.ForumReports.Where(r => r.Status == ForumReportStatus.Pending &&
            r.ForumPostId == request.PostId && r.ForumCommentId == request.CommentId)
            .Select(r => r.ReportedByUserId).Distinct().CountAsync(ct) + 1;
        if (pending >= AutoFlagReportThreshold)
        {
            if (post is not null && post.Status == ForumStatus.Active) post.Status = ForumStatus.Flagged;
            if (comment is not null && comment.Status == ForumStatus.Active) comment.Status = ForumStatus.Flagged;
        }
        await db.SaveChangesAsync(ct);
        return Results.Created("/api/v1/community/reports", new ForumReportDto(report.Id, report.ForumPostId,
            report.ForumCommentId, report.Reason, report.Status.ToString(), report.CreatedAtUtc));
    }

    private static async Task<IResult> ReportStats(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.ForumReports.AsNoTracking().Select(r => r.Status).ToListAsync(ct);
        var flagged = await db.ForumPosts.CountAsync(p => p.Status == ForumStatus.Flagged, ct) +
                      await db.ForumComments.CountAsync(c => c.Status == ForumStatus.Flagged, ct);
        return Results.Ok(new ReportStatsResponse(rows.Count, rows.Count(r => r == ForumReportStatus.Pending),
            rows.Count(r => r == ForumReportStatus.Actioned), rows.Count(r => r == ForumReportStatus.Dismissed), flagged));
    }

    private static async Task<IResult> AdminReports(int? page, int? pageSize, string? status, string? search, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if (!ApiCommon.TryParseEnum<ForumReportStatus>(status, out var filter)) return ApiCommon.Problem(400, "Invalid status");
        var term = ApiCommon.Clean(search);
        var query = from r in db.ForumReports.AsNoTracking()
                    join u in db.Users.AsNoTracking() on r.ReportedByUserId equals u.Id
                    where (filter == null || r.Status == filter) && (term == null || r.Reason.Contains(term) ||
                          u.FullName.Contains(term) || (r.ForumPost != null && r.ForumPost.Title.Contains(term)) ||
                          (r.ForumComment != null && r.ForumComment.Content.Contains(term)))
                    orderby r.CreatedAtUtc descending, r.Id
                    select new AdminForumReportRow(r.Id, r.ForumPostId, r.ForumCommentId,
                        r.ForumPost != null ? r.ForumPost.Title : r.ForumComment!.Content,
                        r.ForumPost != null ? r.ForumPost.Status.ToString() : r.ForumComment!.Status.ToString(),
                        r.Reason, u.FullName, r.Status.ToString(), r.CreatedAtUtc);
        var paged = await query.ToPagedAsync(p, size, ct);
        return Results.Ok(paged with
        {
            Items = paged.Items.Select(x => x with { ContentPreview = ApiCommon.Truncate(x.ContentPreview, 200) }).ToList()
        });
    }

    private static async Task<IResult> Moderate(Guid contentId, ModerateContentRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (request.ContentType is not ("Post" or "Comment") || reason is null || reason.Length > 1000 ||
            request.Status is not ("Active" or "Hidden" or "Deleted"))
            return ApiCommon.Problem(400, "Invalid moderation",
                "contentType Post|Comment, status Active|Hidden|Deleted and a reason (max 1000) are required.");
        var target = Enum.Parse<ForumStatus>(request.Status);
        var now = time.GetUtcNow();
        ForumStatus before;
        Guid authorId;
        if (request.ContentType == "Post")
        {
            var post = await db.ForumPosts.SingleOrDefaultAsync(x => x.Id == contentId, ct);
            if (post is null) return ApiCommon.NotFound("Post");
            before = post.Status;
            authorId = post.AuthorUserId;
            post.Status = target;
            post.UpdatedAtUtc = now;
        }
        else
        {
            var comment = await db.ForumComments.SingleOrDefaultAsync(x => x.Id == contentId, ct);
            if (comment is null) return ApiCommon.NotFound("Comment");
            before = comment.Status;
            authorId = comment.AuthorUserId;
            comment.Status = target;
            comment.UpdatedAtUtc = now;
        }
        var reports = await db.ForumReports.Where(r => r.Status == ForumReportStatus.Pending &&
            (request.ContentType == "Post" ? r.ForumPostId == contentId : r.ForumCommentId == contentId)).ToListAsync(ct);
        foreach (var r in reports)
        {
            r.Status = target == ForumStatus.Active ? ForumReportStatus.Dismissed : ForumReportStatus.Actioned;
            r.ReviewedByAdminId = principal.UserId();
            r.ReviewedAtUtc = now;
        }
        if (target != ForumStatus.Active && before != target)
            db.Notify(authorId, "ForumContentModerated", "Your forum content was moderated",
                $"Your {request.ContentType.ToLowerInvariant()} was {target.ToString().ToLowerInvariant()}. Reason: {reason}",
                request.ContentType == "Post" ? "ForumPost" : "ForumComment", contentId, now);
        db.Audit(principal.UserId(), $"Forum{request.ContentType}{target}", $"Forum{request.ContentType}", contentId,
            reason, new { Status = before.ToString() }, new { Status = target.ToString() }, now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new ModerationResult(contentId, request.ContentType, target.ToString(), reports.Count));
    }
}
