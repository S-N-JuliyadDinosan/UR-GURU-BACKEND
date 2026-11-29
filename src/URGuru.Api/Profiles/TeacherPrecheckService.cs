using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Profiles;

public sealed record PrecheckDecisionRequest(string Decision, string Reason);
public sealed record PrecheckQueueItem(Guid TeacherProfileId, string FullName,
    DateTimeOffset SubmittedAtUtc, string NicCheckStatus, bool PossibleNicDuplicate);
public sealed record PrecheckImage(Guid DocumentId, string Slot, DateTimeOffset UploadedAtUtc);
public sealed record PrecheckHistory(string Decision, string Reason, Guid ReviewedByAdminId, DateTimeOffset ReviewedAtUtc);
public sealed record PrecheckDetail(Guid TeacherProfileId, string Stage, string FullName, string Email,
    string NicNumber, DateOnly? DateOfBirth, string ContactNumber, string DistrictCity,
    string NicCheckStatus, bool PossibleNicDuplicate, string CurrentOccupation, int? ExperienceMonths,
    string TeachingMedium, IReadOnlyList<Guid> SubjectIds, IReadOnlyList<PrecheckImage> Images,
    IReadOnlyList<PrecheckHistory> History, string? InformationRequest);

public sealed class TeacherPrecheckService(URGuruDbContext db, IPrivateStorageProvider storage)
{
    private static Guid? Actor(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out var id) ? id : null;

    public async Task<IResult> Queue(int? page, int? pageSize, CancellationToken ct)
    {
        if (page is < 1 or > 10000 || pageSize is < 1 or > 50) return Results.BadRequest();
        var p = page ?? 1;
        var size = pageSize ?? 20;
        var items = await db.TeacherProfiles.AsNoTracking()
            .Where(t => t.ApplicationStage == "Submitted" && t.ApplicationSubmittedAtUtc != null)
            .OrderBy(t => t.ApplicationSubmittedAtUtc).ThenBy(t => t.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(t => new PrecheckQueueItem(t.Id,
                db.Users.Where(u => u.Id == t.UserId).Select(u => u.FullName).FirstOrDefault()!,
                t.ApplicationSubmittedAtUtc!.Value, t.NicCheckStatus, t.PossibleNicDuplicate))
            .ToArrayAsync(ct);
        return Results.Ok(items);
    }

    public async Task<IResult> Detail(Guid teacherId, CancellationToken ct)
    {
        var profile = await db.TeacherProfiles.AsNoTracking().SingleOrDefaultAsync(t =>
            t.Id == teacherId && t.ApplicationStage != "Incomplete" && t.ApplicationStage != "Draft", ct);
        if (profile is null) return Results.NotFound();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == profile.UserId, ct);
        var subjects = await db.TeacherApplicationSubjects.AsNoTracking()
            .Where(x => x.TeacherProfileId == teacherId).Select(x => x.SubjectId).ToArrayAsync(ct);
        var images = await db.TeacherIdentityDocuments.AsNoTracking()
            .Where(d => d.TeacherProfileId == teacherId && d.DocumentType.StartsWith("Application_"))
            .OrderBy(d => d.DocumentType)
            .Select(d => new PrecheckImage(d.Id, d.DocumentType, d.UploadedAtUtc)).ToArrayAsync(ct);
        var history = await db.TeacherApplicationReviews.AsNoTracking()
            .Where(r => r.TeacherProfileId == teacherId).OrderBy(r => r.ReviewedAtUtc).ThenBy(r => r.Id)
            .Select(r => new PrecheckHistory(r.Decision, r.Reason, r.ReviewedByAdminId, r.ReviewedAtUtc))
            .ToArrayAsync(ct);
        return Results.Ok(new PrecheckDetail(profile.Id, profile.ApplicationStage, user.FullName,
            user.Email ?? "", profile.NicNumber, profile.DateOfBirth, profile.ContactNumber, profile.DistrictCity,
            profile.NicCheckStatus, profile.PossibleNicDuplicate, profile.CurrentOccupation,
            profile.ExperienceMonths, profile.TeachingMedium, subjects, images, history, profile.InformationRequest));
    }

    public async Task<IResult> Image(Guid teacherId, Guid documentId, CancellationToken ct)
    {
        var doc = await db.TeacherIdentityDocuments.AsNoTracking().SingleOrDefaultAsync(d =>
            d.Id == documentId && d.TeacherProfileId == teacherId && d.DocumentType.StartsWith("Application_") &&
            db.TeacherProfiles.Any(t => t.Id == teacherId && t.ApplicationStage != "Incomplete" &&
                t.ApplicationStage != "Draft"), ct);
        if (doc is null) return Results.NotFound();
        if (!storage.IsAvailable) return Results.Problem(statusCode: 503, title: "Private storage unavailable");
        try
        {
            var stream = await storage.OpenReadAsync(doc.SecureStorageKey, ct);
            return stream is null ? Results.NotFound() : Results.File(stream, doc.ContentType);
        }
        catch (IOException) { return Results.Problem(statusCode: 503, title: "Private storage unavailable"); }
    }

    public async Task<IResult> Decide(Guid teacherId, ClaimsPrincipal principal,
        PrecheckDecisionRequest request, CancellationToken ct)
    {
        var actor = Actor(principal);
        if (actor is null) return Results.Unauthorized();
        if (request.Decision is not ("Prechecked" or "MoreInformation") ||
            string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            return Results.BadRequest(new { error = "Decision and reason are required." });
        var profile = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == teacherId, ct);
        if (profile is null) return Results.NotFound();
        if (profile.UserId == actor) return Results.Forbid();
        if (profile.ApplicationStage != "Submitted" || profile.VerificationStatus != VerificationStatus.Pending)
            return Results.Conflict();
        profile.ApplicationStage = request.Decision;
        profile.InformationRequest = request.Decision == "MoreInformation" ? request.Reason.Trim() : null;
        profile.ApplicationVersion++;
        db.TeacherApplicationReviews.Add(new TeacherApplicationReview
        {
            Id = Guid.NewGuid(), TeacherProfileId = profile.Id, ReviewedByAdminId = actor.Value,
            Decision = request.Decision, Reason = request.Reason.Trim(), ReviewedAtUtc = DateTimeOffset.UtcNow
        });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { stage = profile.ApplicationStage });
    }
}
