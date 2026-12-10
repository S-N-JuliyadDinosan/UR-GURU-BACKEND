using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Api.Profiles;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Payouts.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Admin;

public sealed class AdminService(
    URGuruDbContext db,
    UserManager<ApplicationUser> userManager,
    TeacherFinalReviewService finalReviewService,
    IClock clock)
{
    private static readonly string[] PendingStages =
    [
        "Submitted",
        "Prechecked",
        "MoreInformation",
        "InterviewScheduled",
        "InterviewPassed",
        "InterviewFailed",
        "FinalMoreInformation",
        "Reopened"
    ];

    // MVP-13-001
    public async Task<IResult> ListPendingTeachersAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? stage,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null)
            return UnauthorizedProblem();

        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50)
            return BadRequestProblem("page must be >= 1 and pageSize must be between 1 and 50.");

        var query = db.TeacherProfiles.AsNoTracking()
            .Where(t => PendingStages.Contains(t.ApplicationStage) &&
                        t.VerificationStatus == VerificationStatus.Pending);

        if (!string.IsNullOrWhiteSpace(stage))
        {
            var normalizedStage = stage.Trim();
            if (!PendingStages.Contains(normalizedStage))
                return BadRequestProblem("Invalid stage filter.");
            query = query.Where(t => t.ApplicationStage == normalizedStage);
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderBy(t => t.ApplicationSubmittedAtUtc ?? t.CreatedAtUtc)
            .ThenBy(t => t.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .Select(t => new PendingTeacherVerificationItemDto(
                t.Id,
                t.UserId,
                db.Users.Where(u => u.Id == t.UserId).Select(u => u.FullName).FirstOrDefault() ?? "",
                t.ApplicationStage,
                t.VerificationStatus.ToString(),
                t.NicCheckStatus,
                t.PossibleNicDuplicate,
                t.ApplicationSubmittedAtUtc,
                t.CreatedAtUtc))
            .ToListAsync(ct);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)ps);
        return Results.Ok(new AdminPagedResult<PendingTeacherVerificationItemDto>(items, p, ps, totalCount, totalPages));
    }

    // MVP-13-002
    public async Task<IResult> GetTeacherVerificationAsync(
        Guid teacherId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null)
            return UnauthorizedProblem();

        var profile = await db.TeacherProfiles.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == teacherId, ct);
        if (profile is null)
            return NotFoundProblem("Teacher profile not found.");

        var fullName = await db.Users.AsNoTracking()
            .Where(u => u.Id == profile.UserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(ct) ?? "";

        var subjectIds = await db.TeacherApplicationSubjects.AsNoTracking()
            .Where(s => s.TeacherProfileId == teacherId)
            .Select(s => s.SubjectId)
            .OrderBy(id => id)
            .ToListAsync(ct);

        var documents = await db.TeacherIdentityDocuments.AsNoTracking()
            .Where(d => d.TeacherProfileId == teacherId)
            .OrderBy(d => d.DocumentType)
            .ThenBy(d => d.UploadedAtUtc)
            .Select(d => new AdminVerificationDocumentDto(
                d.Id,
                d.DocumentType,
                d.ContentType,
                d.FileSizeBytes,
                d.UploadedAtUtc,
                $"/api/v1/admin/teacher-applications/{teacherId}/images/{d.Id}"))
            .ToListAsync(ct);

        var prechecks = await db.TeacherApplicationReviews.AsNoTracking()
            .Where(r => r.TeacherProfileId == teacherId)
            .OrderBy(r => r.ReviewedAtUtc).ThenBy(r => r.Id)
            .Select(r => new AdminTeacherPrecheckRecordDto(
                r.Id, r.Decision, r.Reason, r.ReviewedByAdminId, r.ReviewedAtUtc))
            .ToListAsync(ct);

        var interviews = await db.TeacherInterviews.AsNoTracking()
            .Where(i => i.TeacherProfileId == teacherId)
            .OrderBy(i => i.CreatedAtUtc).ThenBy(i => i.Id)
            .Select(i => new AdminTeacherInterviewRecordDto(
                i.Id, i.ScheduledAtUtc, i.Result, i.Reason, i.ScheduledByHrId, i.ResultByHrId, i.ResultAtUtc))
            .ToListAsync(ct);

        var finalReviews = await db.TeacherFinalReviews.AsNoTracking()
            .Where(f => f.TeacherProfileId == teacherId)
            .OrderBy(f => f.ReviewedAtUtc).ThenBy(f => f.Id)
            .Select(f => new AdminTeacherFinalReviewRecordDto(
                f.Id, f.Decision, f.Reason, f.ReviewedByAdminId, f.ReviewedAtUtc, f.NotificationStatus))
            .ToListAsync(ct);

        return Results.Ok(new TeacherVerificationEvidenceResponse(
            profile.Id,
            profile.UserId,
            fullName,
            profile.ApplicationStage,
            profile.VerificationStatus.ToString(),
            profile.IsPublished,
            profile.NicCheckStatus,
            profile.PossibleNicDuplicate,
            MaskNic(profile.NicNumber),
            profile.DateOfBirth,
            profile.DistrictCity,
            profile.CurrentOccupation,
            profile.ExperienceMonths,
            profile.TeachingMedium,
            subjectIds,
            profile.ApplicationSubmittedAtUtc,
            profile.InformationRequest,
            profile.ApplicationVersion,
            documents,
            prechecks,
            interviews,
            finalReviews));
    }

    // MVP-13-003
    public async Task<IResult> DecideTeacherAsync(
        Guid teacherId,
        ClaimsPrincipal principal,
        FinalDecisionRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var actor = await ResolveActiveAdminActorAsync(principal, ct);
        if (actor is null)
            return UnauthorizedProblem();

        return await finalReviewService.Decide(teacherId, principal, request, ct, httpContext.TraceIdentifier);
    }

    // MVP-13-004
    public async Task<IResult> SetTeacherPublicationAsync(
        Guid teacherId,
        ClaimsPrincipal principal,
        SetPublicationStatusRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var actor = await ResolveActiveAdminActorAsync(principal, ct);
        if (actor is null) return UnauthorizedProblem();

        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length is < 3 or > 500)
            return BadRequestProblem("Reason must be between 3 and 500 characters.");

        var profile = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == teacherId, ct);
        if (profile is null)
            return NotFoundProblem("Teacher profile not found.");

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == profile.UserId, ct);
        if (user is null)
            return NotFoundProblem("Teacher account not found.");

        if (request.IsPublished)
        {
            if (profile.VerificationStatus != VerificationStatus.Approved || !user.IsActive || user.SuspendedAtUtc is not null)
                return ConflictProblem("Only an approved, active, unsuspended teacher can be published.");
        }

        var nowUtc = clock.UtcNow;
        var beforePublished = profile.IsPublished;
        profile.IsPublished = request.IsPublished;
        profile.PublishedAtUtc = request.IsPublished ? nowUtc : null;
        profile.UpdatedAtUtc = nowUtc;

        AddAuditLog(
            actor.Value,
            request.IsPublished ? "AdminTeacherPublished" : "AdminTeacherHidden",
            "TeacherProfile",
            profile.Id.ToString(),
            $"Teacher publication set to {request.IsPublished}. Reason: {reason}",
            new { IsPublished = beforePublished },
            new { IsPublished = profile.IsPublished, Reason = reason },
            httpContext.TraceIdentifier,
            nowUtc);

        await db.SaveChangesAsync(ct);

        return Results.Ok(new TeacherPublicationResponse(
            profile.Id,
            profile.IsPublished,
            profile.PublishedAtUtc,
            profile.VerificationStatus.ToString()));
    }

    // MVP-13-005
    public async Task<IResult> SetClassPublicationAsync(
        Guid classId,
        ClaimsPrincipal principal,
        SetClassPublicationRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var actor = await ResolveActiveAdminActorAsync(principal, ct);
        if (actor is null) return UnauthorizedProblem();

        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length is < 3 or > 500)
            return BadRequestProblem("Reason must be between 3 and 500 characters.");

        var classOffering = await db.ClassOfferings.SingleOrDefaultAsync(c => c.Id == classId, ct);
        if (classOffering is null)
            return NotFoundProblem("Class offering not found.");

        if (classOffering.Status == ClassStatus.Archived)
            return ConflictProblem("Archived class offerings cannot change publication status.");

        if (request.IsPublished)
        {
            if (classOffering.ProposedHourlyRate is not (>= 100 and <= 500))
                return ConflictProblem("Ask the tutor to save a valid hourly rate before publishing this class.");

            if (request.ReviewedHourlyRate != classOffering.ProposedHourlyRate)
                return ConflictProblem("Refresh the class details and confirm the current hourly rate before publishing.");

            var teacherEligible = await (
                from tp in db.TeacherProfiles.AsNoTracking()
                join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                where tp.Id == classOffering.TeacherProfileId
                   && tp.VerificationStatus == VerificationStatus.Approved
                   && tp.IsPublished
                   && u.IsActive
                   && u.SuspendedAtUtc == null
                select tp.Id
            ).AnyAsync(ct);

            if (!teacherEligible)
                return ConflictProblem("Class cannot be published unless its teacher is approved, published, and active.");

            var hasValidSubjects = await db.ClassSubjects
                .AnyAsync(cs => cs.ClassOfferingId == classOffering.Id &&
                                db.Subjects.Any(s => s.Id == cs.SubjectId && s.IsActive), ct);

            if (!hasValidSubjects || classOffering.Grade is not (12 or 13) ||
                classOffering.Medium is not ("Tamil" or "Sinhala" or "English"))
                return ConflictProblem("Class offering does not meet A/L publication requirements.");
        }

        var nowUtc = clock.UtcNow;
        var beforeStatus = classOffering.Status.ToString();
        classOffering.Status = request.IsPublished ? ClassStatus.Published : ClassStatus.Draft;
        classOffering.UpdatedAtUtc = nowUtc;

        AddAuditLog(
            actor.Value,
            request.IsPublished ? "AdminClassPublished" : "AdminClassHidden",
            "ClassOffering",
            classOffering.Id.ToString(),
            $"Class publication set to {request.IsPublished}. Reason: {reason}",
            new { Status = beforeStatus },
            new { Status = classOffering.Status.ToString(), Reason = reason, request.ReviewedHourlyRate },
            httpContext.TraceIdentifier,
            nowUtc);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConflictProblem("The class changed during review. Refresh the details and try again.");
        }

        return Results.Ok(new ClassPublicationResponse(
            classOffering.Id,
            classOffering.TeacherProfileId,
            classOffering.Status.ToString(),
            classOffering.Status == ClassStatus.Published,
            nowUtc));
    }

    // MVP-13-006
    public async Task<IResult> ListPendingDemosAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null)
            return UnauthorizedProblem();

        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50)
            return BadRequestProblem("page must be >= 1 and pageSize must be between 1 and 50.");

        var query = db.DemoVideos.AsNoTracking()
            .Where(d => d.ModerationStatus == DemoVideoModerationStatus.Pending);

        var totalCount = await query.CountAsync(ct);
        var items = await (
            from d in query
            join c in db.ClassOfferings.AsNoTracking() on d.ClassOfferingId equals c.Id
            join tp in db.TeacherProfiles.AsNoTracking() on d.TeacherProfileId equals tp.Id
            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
            orderby d.CreatedAtUtc, d.Id
            select new PendingDemoItemDto(
                d.Id,
                d.ClassOfferingId,
                c.Title,
                d.TeacherProfileId,
                u.FullName,
                d.Title,
                d.Description,
                d.ContentType,
                d.FileSizeBytes,
                d.DurationSeconds,
                d.ProcessingStatus.ToString(),
                d.ModerationStatus.ToString(),
                d.RightsDeclared,
                d.CreatedAtUtc,
                d.UploadedAtUtc)
        ).Skip((p - 1) * ps).Take(ps).ToListAsync(ct);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)ps);
        return Results.Ok(new AdminPagedResult<PendingDemoItemDto>(items, p, ps, totalCount, totalPages));
    }

    // MVP-13-007
    public async Task<IResult> DecideDemoAsync(
        Guid demoId,
        ClaimsPrincipal principal,
        DemoDecisionRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var actor = await ResolveActiveAdminActorAsync(principal, ct);
        if (actor is null) return UnauthorizedProblem();

        var decision = request.Decision?.Trim() ?? "";
        var reason = request.Reason?.Trim() ?? "";
        if (decision is not ("Approve" or "Reject") || reason.Length is < 3 or > 500)
            return BadRequestProblem("Decision ('Approve' or 'Reject') and reason (3-500 chars) are required.");

        var demo = await db.DemoVideos.SingleOrDefaultAsync(d => d.Id == demoId, ct);
        if (demo is null)
            return NotFoundProblem("Demo video not found.");

        var teacherUserId = await db.TeacherProfiles.AsNoTracking()
            .Where(t => t.Id == demo.TeacherProfileId)
            .Select(t => t.UserId)
            .SingleOrDefaultAsync(ct);

        if (teacherUserId == actor.Value)
            return Results.Forbid();

        if (demo.ModerationStatus != DemoVideoModerationStatus.Pending)
            return ConflictProblem($"Demo moderation status is already {demo.ModerationStatus}.");

        if (decision == "Approve")
        {
            if (demo.ProcessingStatus != DemoVideoProcessingStatus.Ready)
                return ConflictProblem("Demo cannot be approved until upload and processing are Ready.");

            if (!demo.RightsDeclared || string.IsNullOrWhiteSpace(demo.RightsEvidence))
                return ConflictProblem("Demo cannot be approved without valid rights declaration and evidence.");
        }

        var nowUtc = clock.UtcNow;
        var beforeStatus = demo.ModerationStatus.ToString();

        if (decision == "Approve")
        {
            demo.ModerationStatus = DemoVideoModerationStatus.Approved;
            demo.PublishedAtUtc = nowUtc;
            demo.RejectionReason = null;
        }
        else
        {
            demo.ModerationStatus = DemoVideoModerationStatus.Rejected;
            demo.PublishedAtUtc = null;
            demo.RejectionReason = reason;
        }

        demo.ReviewedByAdminId = actor.Value;
        demo.ReviewedAtUtc = nowUtc;

        AddAuditLog(
            actor.Value,
            decision == "Approve" ? "AdminDemoApproved" : "AdminDemoRejected",
            "DemoVideo",
            demo.Id.ToString(),
            $"Demo '{demo.Title}' {decision.ToLowerInvariant()}ed. Reason: {reason}",
            new { ModerationStatus = beforeStatus },
            new { ModerationStatus = demo.ModerationStatus.ToString(), Reason = reason },
            httpContext.TraceIdentifier,
            nowUtc);

        await db.SaveChangesAsync(ct);

        return Results.Ok(new DemoDecisionResponse(
            demo.Id,
            demo.ModerationStatus.ToString(),
            demo.PublishedAtUtc,
            actor.Value,
            nowUtc,
            demo.RejectionReason));
    }

    // MVP-13-008
    public async Task<IResult> UpdateBatchCapacityAsync(
        Guid batchId,
        ClaimsPrincipal principal,
        AdjustBatchCapacityRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var actor = await ResolveActiveAdminActorAsync(principal, ct);
        if (actor is null) return UnauthorizedProblem();

        var reason = request.Reason?.Trim() ?? "";
        if (request.Capacity is < 1 or > 20)
            return BadRequestProblem("Capacity must be an integer between 1 and 20.");
        if (reason.Length is < 3 or > 500)
            return BadRequestProblem("Reason must be between 3 and 500 characters.");

        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var batch = await db.ClassBatches.SingleOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null)
            return NotFoundProblem("Batch not found.");

        var nowUtc = clock.UtcNow;
        var activeEnrollments = await db.Enrollments
            .CountAsync(e => e.BatchId == batchId && e.Status == EnrollmentStatus.Active, ct);
        var activeReservations = await db.BatchSeatReservations
            .CountAsync(r => r.BatchId == batchId && r.Status == SeatReservationStatus.Pending && r.ExpiresAtUtc > nowUtc, ct);
        var confirmedSeats = activeEnrollments + activeReservations;

        if (request.Capacity < confirmedSeats)
            return ConflictProblem($"Capacity ({request.Capacity}) cannot be below current confirmed/reserved seats ({confirmedSeats}).");

        var previousCapacity = batch.Capacity;
        batch.Capacity = request.Capacity;
        batch.UpdatedAtUtc = nowUtc;

        AddAuditLog(
            actor.Value,
            "AdminBatchCapacityAdjusted",
            "ClassBatch",
            batch.Id.ToString(),
            $"Batch capacity changed from {previousCapacity} to {request.Capacity}. Reason: {reason}",
            new { Capacity = previousCapacity },
            new { Capacity = request.Capacity, ConfirmedSeats = confirmedSeats, Reason = reason },
            httpContext.TraceIdentifier,
            nowUtc);

        try
        {
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConflictProblem("The batch was modified concurrently. Please refresh and try again.");
        }

        return Results.Ok(new BatchCapacityResponse(batch.Id, previousCapacity, batch.Capacity, confirmedSeats, nowUtc));
    }

    // MVP-13-009
    public async Task<IResult> DecideRefundAsync(
        Guid refundId,
        ClaimsPrincipal principal,
        RefundDecisionRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var actor = await ResolveActiveAdminActorAsync(principal, ct);
        if (actor is null) return UnauthorizedProblem();

        var decision = request.Decision?.Trim() ?? "";
        var reason = request.Reason?.Trim() ?? "";
        if (decision is not ("Approve" or "Reject") || reason.Length is < 3 or > 500)
            return BadRequestProblem("Decision ('Approve' or 'Reject') and reason (3-500 chars) are required.");

        var refund = await db.Refunds
            .Include(r => r.Order)
            .Include(r => r.Payment)
            .SingleOrDefaultAsync(r => r.Id == refundId, ct);

        if (refund is null)
            return NotFoundProblem("Refund request not found.");

        if (refund.RequestedByUserId == actor.Value)
            return Results.Forbid();

        if (refund.Status != RefundStatus.Requested)
            return ConflictProblem($"Refund is already in {refund.Status} status.");

        if (refund.Order.Status != OrderStatus.Paid || refund.Payment.Status != PaymentStatus.Completed)
            return ConflictProblem("Refund requires a Paid order and Completed payment.");

        if (refund.Amount <= 0 || refund.Amount > refund.Payment.Amount)
            return ConflictProblem("Refund amount is inconsistent with the original payment.");

        if (decision == "Approve" && refund.Amount != refund.Payment.Amount)
            return ConflictProblem("Partial refunds are not supported; refund amount must equal the full payment amount.");

        var nowUtc = clock.UtcNow;
        var beforeStatus = refund.Status.ToString();
        refund.Status = decision == "Approve" ? RefundStatus.Approved : RefundStatus.Rejected;
        refund.ReviewedByAdminId = actor.Value;
        refund.ReviewedAtUtc = nowUtc;
        refund.ReviewReason = reason;

        AddAuditLog(
            actor.Value,
            decision == "Approve" ? "AdminRefundApproved" : "AdminRefundRejected",
            "Refund",
            refund.Id.ToString(),
            $"Manual refund decision: {decision}. Reason: {reason}",
            new { Status = beforeStatus },
            new { Status = refund.Status.ToString(), refund.Amount, Reason = reason },
            httpContext.TraceIdentifier,
            nowUtc);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConflictProblem("Refund was modified concurrently.");
        }

        return Results.Ok(ToRefundResponse(refund));
    }

    // MVP-13-010
    public async Task<IResult> RecordRefundCompletionAsync(
        Guid refundId,
        ClaimsPrincipal principal,
        RecordRefundCompletionRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var actor = await ResolveActiveAdminActorAsync(principal, ct);
        if (actor is null) return UnauthorizedProblem();

        var extRef = request.ExternalReference?.Trim() ?? "";
        var currency = request.CurrencyCode?.Trim().ToUpperInvariant() ?? "";
        var reason = request.Reason?.Trim() ?? "";

        if (extRef.Length is < 2 or > 100)
            return BadRequestProblem("ExternalReference must be between 2 and 100 characters.");
        if (request.ActualAmount <= 0)
            return BadRequestProblem("ActualAmount must be greater than zero.");
        if (currency.Length is < 3 or > 10)
            return BadRequestProblem("Valid CurrencyCode is required.");
        if (reason.Length is < 3 or > 500)
            return BadRequestProblem("Reason must be between 3 and 500 characters.");

        var nowUtc = clock.UtcNow;
        if (request.CompletedAtUtc > nowUtc.AddMinutes(5))
            return BadRequestProblem("CompletedAtUtc cannot be in the future.");

        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var refund = await db.Refunds
            .Include(r => r.Order)
            .Include(r => r.Payment)
            .SingleOrDefaultAsync(r => r.Id == refundId, ct);

        if (refund is null)
            return NotFoundProblem("Refund request not found.");

        if (refund.Status != RefundStatus.Approved)
            return ConflictProblem($"Only Approved refunds can be marked completed (current status: {refund.Status}).");

        if (request.ActualAmount != refund.Amount || request.ActualAmount != refund.Payment.Amount)
            return ConflictProblem("Partial refunds are not supported; ActualAmount must match both the approved refund amount and the full payment amount.");

        if (!string.Equals(currency, refund.Payment.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            return ConflictProblem($"CurrencyCode must match the original payment currency ({refund.Payment.CurrencyCode}).");

        var duplicateRef = await db.Refunds.AsNoTracking()
            .AnyAsync(r => r.Id != refund.Id && r.ExternalReference == extRef, ct);
        if (duplicateRef)
            return ConflictProblem("ExternalReference has already been recorded for another refund.");

        var ledgerExists = await db.FinancialLedgerEntries.AsNoTracking()
            .AnyAsync(l => l.SourceType == "Refund" && l.SourceId == refund.Id, ct);
        if (ledgerExists)
            return ConflictProblem("Financial ledger reversal already exists for this refund.");

        refund.Status = RefundStatus.Processed;
        refund.ExternalReference = extRef;
        refund.ActualRefundedAmount = request.ActualAmount;
        refund.CurrencyCode = currency;
        refund.CompletedAtUtc = request.CompletedAtUtc.ToUniversalTime();
        refund.CompletedByAdminId = actor.Value;
        refund.ProcessedAtUtc = nowUtc;

        refund.Payment.Status = PaymentStatus.Refunded;
        refund.Order.Status = OrderStatus.Refunded;

        var activeEnrollments = await db.Enrollments
            .Where(e => e.OrderId == refund.OrderId && e.Status == EnrollmentStatus.Active)
            .ToListAsync(ct);
        foreach (var enrollment in activeEnrollments)
        {
            enrollment.Status = EnrollmentStatus.Refunded;
            enrollment.UpdatedAtUtc = nowUtc;
        }

        var unpaidEarnings = await db.TeacherEarnings
            .Where(e => e.OrderId == refund.OrderId && e.Status != TeacherEarningStatus.PaidOut)
            .ToListAsync(ct);
        foreach (var earning in unpaidEarnings)
        {
            earning.Status = TeacherEarningStatus.Voided;
        }

        var origPaymentGroupId = await db.FinancialLedgerEntries.AsNoTracking()
            .Where(l => l.SourceType == "Payment" && l.SourceId == refund.PaymentId)
            .Select(l => (Guid?)l.TransactionGroupId)
            .FirstOrDefaultAsync(ct);

        var txGroupId = Guid.NewGuid();
        db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
        {
            Id = Guid.NewGuid(),
            TransactionGroupId = txGroupId,
            RelatedTransactionGroupId = origPaymentGroupId,
            RelatedOrderId = refund.OrderId,
            EntryType = FinancialEntryType.Debit,
            AccountCode = "REFUND_PAYABLE",
            DebitAmount = request.ActualAmount,
            CreditAmount = 0m,
            CurrencyCode = currency,
            SourceType = "Refund",
            SourceId = refund.Id,
            Description = $"Manual full refund completed ({extRef})",
            CreatedAtUtc = nowUtc
        });
        db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
        {
            Id = Guid.NewGuid(),
            TransactionGroupId = txGroupId,
            RelatedTransactionGroupId = origPaymentGroupId,
            RelatedOrderId = refund.OrderId,
            EntryType = FinancialEntryType.Credit,
            AccountCode = "CASH_CLEARING",
            DebitAmount = 0m,
            CreditAmount = request.ActualAmount,
            CurrencyCode = currency,
            SourceType = "Refund",
            SourceId = refund.Id,
            Description = $"Cash clearing outflow for manual refund ({extRef})",
            CreatedAtUtc = nowUtc
        });

        AddAuditLog(
            actor.Value,
            "AdminRefundCompletionRecorded",
            "Refund",
            refund.Id.ToString(),
            $"Manual refund completion recorded. Ref: {extRef}. Reason: {reason}",
            new { Status = nameof(RefundStatus.Approved) },
            new { Status = nameof(RefundStatus.Processed), ExternalReference = extRef, ActualAmount = request.ActualAmount, CurrencyCode = currency, Reason = reason },
            httpContext.TraceIdentifier,
            nowUtc);

        try
        {
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            return ConflictProblem("Concurrent refund completion or duplicate reference detected.");
        }

        return Results.Ok(ToRefundResponse(refund));
    }

    // MVP-13-011
    public async Task<IResult> CreateManualPayoutAsync(
        ClaimsPrincipal principal,
        CreateManualPayoutRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var actor = await ResolveActiveAdminActorAsync(principal, ct);
        if (actor is null) return UnauthorizedProblem();

        var currency = request.CurrencyCode?.Trim().ToUpperInvariant() ?? "";
        var reason = request.Reason?.Trim() ?? "";
        var reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim();
        var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();

        if (request.TeacherProfileId == Guid.Empty)
            return BadRequestProblem("TeacherProfileId is required.");
        if (request.Amount <= 0)
            return BadRequestProblem("Amount must be greater than zero.");
        if (currency != "LKR")
            return BadRequestProblem("Only LKR currency is currently supported.");
        if (reason.Length is < 3 or > 500)
            return BadRequestProblem("Reason must be between 3 and 500 characters.");
        if (reference?.Length > 100 || idempotencyKey?.Length > 100)
            return BadRequestProblem("Reference and IdempotencyKey cannot exceed 100 characters.");

        if (idempotencyKey is not null)
        {
            var existing = await db.TeacherPayouts.AsNoTracking()
                .SingleOrDefaultAsync(p => p.IdempotencyKey == idempotencyKey, ct);
            if (existing is not null)
            {
                var matches = existing.TeacherProfileId == request.TeacherProfileId &&
                              existing.Amount == request.Amount &&
                              string.Equals(existing.CurrencyCode, currency, StringComparison.OrdinalIgnoreCase) &&
                              string.Equals(existing.BankReference, reference, StringComparison.Ordinal) &&
                              string.Equals(existing.Reason, reason, StringComparison.Ordinal);

                if (!matches)
                {
                    return ConflictProblem("IdempotencyKey has already been used with different payout parameters.");
                }

                return Results.Ok(new ManualPayoutResponse(
                    existing.Id, existing.TeacherProfileId, existing.Amount, existing.CurrencyCode,
                    "InstructionRecorded", existing.BankReference, existing.ApprovedByAdminId, existing.CreatedAtUtc));
            }
        }

        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var teacher = await db.TeacherProfiles.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == request.TeacherProfileId, ct);
        if (teacher is null)
            return NotFoundProblem("Teacher profile not found.");

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == teacher.UserId, ct);
        if (user is null || !user.IsActive || user.SuspendedAtUtc is not null)
            return ConflictProblem("Cannot record payout instruction for an inactive or suspended teacher.");

        var eligibleEarnings = await db.TeacherEarnings.AsNoTracking()
            .Where(e => e.TeacherProfileId == teacher.Id && e.Status == TeacherEarningStatus.EligibleForPayout)
            .ToListAsync(ct);

        var heldOrderIds = await db.Refunds.AsNoTracking()
            .Where(r => r.Status == RefundStatus.Requested || r.Status == RefundStatus.Approved || r.Status == RefundStatus.Processed)
            .Select(r => r.OrderId)
            .ToListAsync(ct);

        var unheldEligibleTotal = eligibleEarnings
            .Where(e => !e.OrderId.HasValue || !heldOrderIds.Contains(e.OrderId.Value))
            .Sum(e => e.NetAmount);

        var pendingPayoutInstructionsTotal = await db.TeacherPayouts.AsNoTracking()
            .Where(p => p.TeacherProfileId == teacher.Id &&
                        (p.Status == TeacherPayoutStatus.Draft || p.Status == TeacherPayoutStatus.Approved))
            .SumAsync(p => p.Amount, ct);

        var availableForInstruction = unheldEligibleTotal - pendingPayoutInstructionsTotal;
        if (request.Amount > availableForInstruction)
            return ConflictProblem($"Requested payout amount ({request.Amount}) exceeds eligible unallocated unpaid earnings ({availableForInstruction}).");

        var nowUtc = clock.UtcNow;
        var payout = new TeacherPayout
        {
            Id = Guid.NewGuid(),
            TeacherProfileId = teacher.Id,
            Amount = request.Amount,
            CurrencyCode = currency,
            Status = TeacherPayoutStatus.Approved, // Instruction recorded; ProcessedAtUtc & ProcessedByAdminId stay null until external completion
            ApprovedByAdminId = actor.Value,
            ProcessedByAdminId = null,
            BankReference = reference,
            IdempotencyKey = idempotencyKey,
            Reason = reason,
            ProcessedAtUtc = null,
            CreatedAtUtc = nowUtc
        };

        db.TeacherPayouts.Add(payout);

        AddAuditLog(
            actor.Value,
            "AdminPayoutInstructionRecorded",
            "TeacherPayout",
            payout.Id.ToString(),
            $"Manual payout instruction recorded for teacher {teacher.Id}. Reason: {reason}",
            null,
            new { payout.Id, payout.TeacherProfileId, payout.Amount, payout.CurrencyCode, Status = "InstructionRecorded", Reason = reason },
            httpContext.TraceIdentifier,
            nowUtc);

        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Results.Created($"/api/v1/admin/payouts/{payout.Id}", new ManualPayoutResponse(
            payout.Id,
            payout.TeacherProfileId,
            payout.Amount,
            payout.CurrencyCode,
            "InstructionRecorded",
            payout.BankReference,
            payout.ApprovedByAdminId,
            payout.CreatedAtUtc));
    }

    // MVP-13-012
    public async Task<IResult> ChangeUserStatusAsync(
        Guid userId,
        ClaimsPrincipal principal,
        ChangeUserStatusRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var actor = await ResolveActiveAdminActorAsync(principal, ct);
        if (actor is null) return UnauthorizedProblem();

        var action = request.Action?.Trim() ?? "";
        var reason = request.Reason?.Trim() ?? "";
        if (action is not ("Suspend" or "Reactivate") || reason.Length is < 3 or > 500)
            return BadRequestProblem("Action ('Suspend' or 'Reactivate') and reason (3-500 chars) are required.");

        if (userId == actor.Value && action == "Suspend")
            return Results.Forbid();

        var targetUser = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (targetUser is null)
            return NotFoundProblem("User not found.");

        var targetRoles = await userManager.GetRolesAsync(targetUser);
        if (action == "Suspend" && targetRoles.Contains(UserRoles.Admin))
        {
            var adminUsers = await userManager.GetUsersInRoleAsync(UserRoles.Admin);
            var remainingUsableAdmins = adminUsers.Count(a =>
                a.Id != targetUser.Id && a.IsActive && a.SuspendedAtUtc is null && a.EmailConfirmed);

            if (remainingUsableAdmins == 0)
                return ConflictProblem("Cannot suspend the last active administrator account.");
        }

        if (action == "Suspend" && !targetUser.IsActive && targetUser.SuspendedAtUtc is not null)
            return ConflictProblem("User is already suspended.");

        if (action == "Reactivate" && targetUser.IsActive && targetUser.SuspendedAtUtc is null)
            return ConflictProblem("User is already active.");

        var nowUtc = clock.UtcNow;
        var beforeActive = targetUser.IsActive;
        var revokedSessions = 0;

        if (action == "Suspend")
        {
            targetUser.IsActive = false;
            targetUser.SuspendedAtUtc = nowUtc;
            targetUser.SuspensionReason = reason;
            await userManager.UpdateSecurityStampAsync(targetUser);

            var activeSessions = await db.UserSessions
                .Where(s => s.UserId == targetUser.Id && s.RevokedAtUtc == null)
                .ToListAsync(ct);

            foreach (var s in activeSessions)
            {
                s.RevokedAtUtc = nowUtc;
                revokedSessions++;
            }

            // Ensure suspended teacher is immediately hidden and reactivation never silently restores publication
            var teacherProfile = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.UserId == targetUser.Id, ct);
            if (teacherProfile is not null && teacherProfile.IsPublished)
            {
                teacherProfile.IsPublished = false;
                teacherProfile.PublishedAtUtc = null;
                teacherProfile.UpdatedAtUtc = nowUtc;
            }
        }
        else
        {
            targetUser.IsActive = true;
            targetUser.SuspendedAtUtc = null;
            targetUser.SuspensionReason = null;
            // Deliberately do NOT restore TeacherProfile.IsPublished or VerificationStatus
        }

        AddAuditLog(
            actor.Value,
            action == "Suspend" ? "AdminUserSuspended" : "AdminUserReactivated",
            "ApplicationUser",
            targetUser.Id.ToString(),
            $"User status changed ({action}). Reason: {reason}",
            new { IsActive = beforeActive },
            new { targetUser.IsActive, targetUser.SuspendedAtUtc, RevokedSessions = revokedSessions, Reason = reason },
            httpContext.TraceIdentifier,
            nowUtc);

        await db.SaveChangesAsync(ct);

        return Results.Ok(new UserStatusResponse(
            targetUser.Id,
            targetUser.IsActive,
            targetUser.SuspendedAtUtc,
            targetUser.SuspensionReason,
            revokedSessions));
    }

    private async Task<Guid?> ResolveActiveAdminActorAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var userId))
            return null;

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.IsActive || user.SuspendedAtUtc is not null || !user.EmailConfirmed)
            return null;

        if (!await userManager.IsInRoleAsync(user, UserRoles.Admin))
            return null;

        return userId;
    }

    private void AddAuditLog(
        Guid actorUserId,
        string actionType,
        string entityType,
        string entityId,
        string description,
        object? beforeData,
        object? afterData,
        string correlationId,
        DateTimeOffset nowUtc)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            ActionType = actionType,
            EntityType = entityType,
            EntityId = entityId,
            Description = description.Length > 1000 ? description[..1000] : description,
            BeforeData = beforeData is null ? null : JsonSerializer.Serialize(beforeData),
            AfterData = afterData is null ? null : JsonSerializer.Serialize(afterData),
            CorrelationId = correlationId,
            CreatedAtUtc = nowUtc
        });
    }

    private static RefundResponse ToRefundResponse(Refund r) => new(
        r.Id,
        r.OrderId,
        r.PaymentId,
        r.Amount,
        r.Status.ToString(),
        r.ReviewedByAdminId,
        r.ReviewedAtUtc,
        r.ReviewReason,
        r.ExternalReference,
        r.ActualRefundedAmount,
        r.CurrencyCode,
        r.CompletedAtUtc,
        r.ProcessedAtUtc);

    private static string MaskNic(string nic)
    {
        if (string.IsNullOrWhiteSpace(nic)) return "";
        var trimmed = nic.Trim();
        if (trimmed.Length <= 4) return "****";
        return new string('*', trimmed.Length - 4) + trimmed[^4..];
    }

    private static IResult UnauthorizedProblem() => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized", detail: "Invalid or inactive admin account.");

    private static IResult BadRequestProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status400BadRequest, title: "Bad Request", detail: detail);

    private static IResult NotFoundProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status404NotFound, title: "Not Found", detail: detail);

    private static IResult ConflictProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status409Conflict, title: "Conflict", detail: detail);
}
