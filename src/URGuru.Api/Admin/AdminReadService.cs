using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Payouts.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Admin;

public sealed class AdminReadService(
    URGuruDbContext db,
    UserManager<ApplicationUser> userManager,
    IPrivateStorageProvider storage,
    IClock clock)
{
    public async Task<IResult> ListTeachersAsync(
        ClaimsPrincipal principal,
        string? search,
        string? verificationStatus,
        bool? isPublished,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();
        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50) return BadRequestProblem("Invalid pagination.");

        var query = from tp in db.TeacherProfiles.AsNoTracking()
                    join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                    select new { tp, u };

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.u.FullName.Contains(term) || x.tp.Headline.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(verificationStatus))
        {
            if (!Enum.TryParse<VerificationStatus>(verificationStatus.Trim(), true, out var vs))
                return BadRequestProblem("Invalid verificationStatus.");
            query = query.Where(x => x.tp.VerificationStatus == vs);
        }

        if (isPublished.HasValue)
            query = query.Where(x => x.tp.IsPublished == isPublished.Value);

        var totalCount = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(x => x.tp.CreatedAtUtc)
            .ThenBy(x => x.tp.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .ToListAsync(ct);

        var teacherIds = rows.Select(r => r.tp.Id).ToArray();
        var subjectLookup = await (
            from ts in db.TeacherApplicationSubjects.AsNoTracking()
            join s in db.Subjects.AsNoTracking() on ts.SubjectId equals s.Id
            where teacherIds.Contains(ts.TeacherProfileId)
            select new { ts.TeacherProfileId, s.Name }
        ).ToListAsync(ct);

        var items = rows.Select(r => new AdminTeacherDirectoryItemDto(
            r.tp.Id,
            r.tp.UserId,
            r.u.FullName,
            r.tp.Headline,
            r.tp.VerificationStatus.ToString(),
            r.tp.IsPublished,
            r.u.IsActive,
            r.u.SuspendedAtUtc,
            r.tp.TeachingMedium,
            subjectLookup.Where(s => s.TeacherProfileId == r.tp.Id).Select(s => s.Name).OrderBy(n => n).ToList(),
            r.tp.CreatedAtUtc)).ToList();

        return Results.Ok(ToPage(items, p, ps, totalCount));
    }

    public async Task<IResult> GetTeacherDetailAsync(Guid teacherId, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();

        var row = await (
            from tp in db.TeacherProfiles.AsNoTracking()
            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
            where tp.Id == teacherId
            select new { tp, u }
        ).SingleOrDefaultAsync(ct);

        if (row is null) return NotFoundProblem("Teacher profile not found.");

        var subjects = await (
            from ts in db.TeacherApplicationSubjects.AsNoTracking()
            join s in db.Subjects.AsNoTracking() on ts.SubjectId equals s.Id
            where ts.TeacherProfileId == teacherId
            orderby s.Name
            select s.Name
        ).ToListAsync(ct);

        var classCount = await db.ClassOfferings.AsNoTracking().CountAsync(c => c.TeacherProfileId == teacherId, ct);
        var publishedClassCount = await db.ClassOfferings.AsNoTracking()
            .CountAsync(c => c.TeacherProfileId == teacherId && c.Status == ClassStatus.Published, ct);

        return Results.Ok(new AdminTeacherDetailResponse(
            row.tp.Id,
            row.tp.UserId,
            row.u.FullName,
            row.u.Email ?? "",
            row.tp.Headline,
            row.tp.Bio,
            row.tp.DistrictCity,
            row.tp.CurrentOccupation,
            row.tp.ExperienceMonths,
            row.tp.TeachingMedium,
            row.tp.ApplicationStage,
            row.tp.VerificationStatus.ToString(),
            row.tp.IsPublished,
            row.tp.PublishedAtUtc,
            row.u.IsActive,
            row.u.SuspendedAtUtc,
            subjects,
            classCount,
            publishedClassCount,
            row.tp.CreatedAtUtc));
    }

    public async Task<IResult> ListClassesAsync(
        ClaimsPrincipal principal,
        string? search,
        Guid? teacherId,
        string? status,
        int? grade,
        string? medium,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();
        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50) return BadRequestProblem("Invalid pagination.");

        var query = from c in db.ClassOfferings.AsNoTracking()
                    join tp in db.TeacherProfiles.AsNoTracking() on c.TeacherProfileId equals tp.Id
                    join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                    select new { c, tp, u };

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.c.Title.Contains(term) || x.u.FullName.Contains(term));
        }

        if (teacherId.HasValue)
            query = query.Where(x => x.c.TeacherProfileId == teacherId.Value);

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ClassStatus>(status.Trim(), true, out var cs))
                return BadRequestProblem("Invalid class status.");
            query = query.Where(x => x.c.Status == cs);
        }

        if (grade.HasValue)
            query = query.Where(x => x.c.Grade == grade.Value);

        if (!string.IsNullOrWhiteSpace(medium))
            query = query.Where(x => x.c.Medium == medium.Trim());

        var totalCount = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(x => x.c.CreatedAtUtc)
            .ThenBy(x => x.c.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .ToListAsync(ct);

        var classIds = rows.Select(r => r.c.Id).ToArray();
        var subjects = await (
            from cs in db.ClassSubjects.AsNoTracking()
            join s in db.Subjects.AsNoTracking() on cs.SubjectId equals s.Id
            where classIds.Contains(cs.ClassOfferingId)
            select new { cs.ClassOfferingId, s.Name }
        ).ToListAsync(ct);

        var batchCounts = await db.ClassBatches.AsNoTracking()
            .Where(b => classIds.Contains(b.ClassOfferingId))
            .GroupBy(b => b.ClassOfferingId)
            .Select(g => new { ClassId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ClassId, x => x.Count, ct);

        var items = rows.Select(r => new AdminClassListItemDto(
            r.c.Id,
            r.c.TeacherProfileId,
            r.u.FullName,
            r.c.Title,
            r.c.Grade,
            r.c.Medium,
            r.c.Status.ToString(),
            r.tp.VerificationStatus == VerificationStatus.Approved,
            r.tp.IsPublished,
            r.u.IsActive && r.u.SuspendedAtUtc == null,
            batchCounts.GetValueOrDefault(r.c.Id, 0),
            subjects.Where(s => s.ClassOfferingId == r.c.Id).Select(s => s.Name).OrderBy(n => n).ToList(),
            r.c.CreatedAtUtc)).ToList();

        return Results.Ok(ToPage(items, p, ps, totalCount));
    }

    public async Task<IResult> GetClassDetailAsync(Guid classId, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();

        var row = await (
            from c in db.ClassOfferings.AsNoTracking()
            join tp in db.TeacherProfiles.AsNoTracking() on c.TeacherProfileId equals tp.Id
            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
            where c.Id == classId
            select new { c, tp, u }
        ).SingleOrDefaultAsync(ct);

        if (row is null) return NotFoundProblem("Class offering not found.");

        var subjects = await (
            from cs in db.ClassSubjects.AsNoTracking()
            join s in db.Subjects.AsNoTracking() on cs.SubjectId equals s.Id
            where cs.ClassOfferingId == classId
            orderby s.Name
            select s.Name
        ).ToListAsync(ct);

        var nowUtc = clock.UtcNow;
        var batches = await db.ClassBatches.AsNoTracking()
            .Where(b => b.ClassOfferingId == classId)
            .OrderBy(b => b.StartsOn)
            .ThenBy(b => b.Id)
            .ToListAsync(ct);

        var batchIds = batches.Select(b => b.Id).ToArray();
        var activeEnrollments = await db.Enrollments.AsNoTracking()
            .Where(e => batchIds.Contains(e.BatchId) && e.Status == EnrollmentStatus.Active)
            .GroupBy(e => e.BatchId)
            .Select(g => new { BatchId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.BatchId, x => x.Count, ct);

        var activeReservations = await db.BatchSeatReservations.AsNoTracking()
            .Where(r => batchIds.Contains(r.BatchId) && r.Status == SeatReservationStatus.Pending && r.ExpiresAtUtc > nowUtc)
            .GroupBy(r => r.BatchId)
            .Select(g => new { BatchId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.BatchId, x => x.Count, ct);

        var batchDtos = batches.Select(b =>
        {
            var confirmed = activeEnrollments.GetValueOrDefault(b.Id, 0);
            var reserved = activeReservations.GetValueOrDefault(b.Id, 0);
            return new AdminBatchDetailDto(
                b.Id,
                b.BatchName,
                b.Capacity,
                confirmed,
                reserved,
                Math.Max(0, b.Capacity - confirmed - reserved),
                b.Status.ToString(),
                b.StartsOn,
                b.EndsOn,
                b.UpdatedAtUtc);
        }).ToList();

        return Results.Ok(new AdminClassDetailResponse(
            row.c.Id,
            row.c.TeacherProfileId,
            row.u.FullName,
            row.c.Title,
            row.c.Description,
            row.c.Grade,
            row.c.Medium,
            row.c.Status.ToString(),
            row.tp.VerificationStatus == VerificationStatus.Approved,
            row.tp.IsPublished,
            row.u.IsActive && row.u.SuspendedAtUtc == null,
            subjects,
            activeEnrollments.Values.Sum(),
            batchDtos,
            row.c.CreatedAtUtc,
            row.c.UpdatedAtUtc,
            row.c.ProposedHourlyRate));
    }

    public async Task<IResult> GetDemoDetailAsync(Guid demoId, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();

        var row = await (
            from d in db.DemoVideos.AsNoTracking()
            join c in db.ClassOfferings.AsNoTracking() on d.ClassOfferingId equals c.Id
            join tp in db.TeacherProfiles.AsNoTracking() on d.TeacherProfileId equals tp.Id
            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
            where d.Id == demoId
            select new { d, c, tp, u }
        ).SingleOrDefaultAsync(ct);

        if (row is null) return NotFoundProblem("Demo video not found.");

        return Results.Ok(new AdminDemoDetailResponse(
            row.d.Id,
            row.d.ClassOfferingId,
            row.c.Title,
            row.c.Status.ToString(),
            row.d.TeacherProfileId,
            row.u.FullName,
            row.tp.VerificationStatus == VerificationStatus.Approved,
            row.tp.IsPublished,
            row.d.Title,
            row.d.Description,
            row.d.ContentType,
            row.d.FileSizeBytes,
            row.d.DurationSeconds,
            row.d.ProcessingStatus.ToString(),
            row.d.ModerationStatus.ToString(),
            row.d.RightsDeclared,
            row.d.RightsEvidence,
            row.d.ReviewedByAdminId,
            row.d.ReviewedAtUtc,
            row.d.RejectionReason,
            row.d.PublishedAtUtc,
            row.d.CreatedAtUtc,
            row.d.UploadedAtUtc,
            $"/api/v1/admin/demos/{row.d.Id}/stream"));
    }

    public async Task<IResult> StreamDemoAsync(Guid demoId, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();

        var demo = await db.DemoVideos.AsNoTracking().SingleOrDefaultAsync(d => d.Id == demoId, ct);
        if (demo is null) return NotFoundProblem("Demo video not found.");

        if (!storage.IsAvailable)
            return Results.Problem(statusCode: 503, title: "Service Unavailable", detail: "Private storage is unavailable.");

        try
        {
            var stream = await storage.OpenReadAsync(demo.SecureStorageKey, ct);
            return stream is null
                ? NotFoundProblem("Demo media file not found in storage.")
                : Results.File(stream, demo.ContentType, enableRangeProcessing: true);
        }
        catch (IOException)
        {
            return Results.Problem(statusCode: 503, title: "Service Unavailable", detail: "Private storage read failed.");
        }
    }

    public async Task<IResult> ListRefundsAsync(
        ClaimsPrincipal principal,
        string? status,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();
        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50) return BadRequestProblem("Invalid pagination.");

        var query = from r in db.Refunds.AsNoTracking()
                    join o in db.Orders.AsNoTracking() on r.OrderId equals o.Id
                    join pay in db.Payments.AsNoTracking() on r.PaymentId equals pay.Id
                    join u in db.Users.AsNoTracking() on r.RequestedByUserId equals u.Id
                    select new { r, o, pay, u };

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<RefundStatus>(status.Trim(), true, out var rs))
                return BadRequestProblem("Invalid refund status.");
            query = query.Where(x => x.r.Status == rs);
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.r.CreatedAtUtc)
            .ThenBy(x => x.r.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .Select(x => new AdminRefundListItemDto(
                x.r.Id,
                x.r.OrderId,
                x.r.PaymentId,
                x.u.FullName,
                x.r.Amount,
                x.pay.Amount,
                x.pay.CurrencyCode,
                x.r.Status.ToString(),
                x.r.Reason,
                x.r.CreatedAtUtc,
                x.r.ReviewedAtUtc,
                x.r.ProcessedAtUtc))
            .ToListAsync(ct);

        return Results.Ok(ToPage(items, p, ps, totalCount));
    }

    public async Task<IResult> GetRefundDetailAsync(Guid refundId, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();

        var row = await (
            from r in db.Refunds.AsNoTracking()
            join o in db.Orders.AsNoTracking() on r.OrderId equals o.Id
            join pay in db.Payments.AsNoTracking() on r.PaymentId equals pay.Id
            join u in db.Users.AsNoTracking() on r.RequestedByUserId equals u.Id
            where r.Id == refundId
            select new { r, o, pay, u }
        ).SingleOrDefaultAsync(ct);

        if (row is null) return NotFoundProblem("Refund request not found.");

        return Results.Ok(new AdminRefundDetailResponse(
            row.r.Id,
            row.o.Id,
            row.o.Status.ToString(),
            row.o.Amount,
            row.pay.Id,
            row.pay.Status.ToString(),
            row.pay.Amount,
            row.pay.CurrencyCode,
            row.pay.ProviderName,
            row.pay.ProviderTransactionId,
            row.r.RequestedByUserId,
            row.u.FullName,
            row.r.Reason,
            row.r.Amount,
            row.r.Status.ToString(),
            row.r.ReviewedByAdminId,
            row.r.ReviewedAtUtc,
            row.r.ReviewReason,
            row.r.ExternalReference,
            row.r.ActualRefundedAmount,
            row.r.CurrencyCode,
            row.r.CompletedAtUtc,
            row.r.CompletedByAdminId,
            row.r.ProcessedAtUtc,
            row.r.CreatedAtUtc));
    }

    public async Task<IResult> ListPayoutsAsync(
        ClaimsPrincipal principal,
        Guid? teacherId,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();
        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50) return BadRequestProblem("Invalid pagination.");

        var query = from pay in db.TeacherPayouts.AsNoTracking()
                    join tp in db.TeacherProfiles.AsNoTracking() on pay.TeacherProfileId equals tp.Id
                    join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                    select new { pay, u };

        if (teacherId.HasValue)
            query = query.Where(x => x.pay.TeacherProfileId == teacherId.Value);

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.pay.CreatedAtUtc)
            .ThenBy(x => x.pay.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .Select(x => new AdminPayoutListItemDto(
                x.pay.Id,
                x.pay.TeacherProfileId,
                x.u.FullName,
                x.pay.Amount,
                x.pay.CurrencyCode,
                x.pay.Status == TeacherPayoutStatus.Approved && x.pay.ProcessedAtUtc == null
                    ? "InstructionRecorded"
                    : x.pay.Status.ToString(),
                x.pay.BankReference,
                x.pay.Reason,
                x.pay.ApprovedByAdminId,
                x.pay.CreatedAtUtc,
                x.pay.ProcessedAtUtc))
            .ToListAsync(ct);

        return Results.Ok(ToPage(items, p, ps, totalCount));
    }

    public async Task<IResult> GetPayoutDetailAsync(Guid payoutId, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();

        var row = await (
            from pay in db.TeacherPayouts.AsNoTracking()
            join tp in db.TeacherProfiles.AsNoTracking() on pay.TeacherProfileId equals tp.Id
            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
            where pay.Id == payoutId
            select new { pay, u }
        ).SingleOrDefaultAsync(ct);

        if (row is null) return NotFoundProblem("Payout instruction not found.");

        return Results.Ok(new AdminPayoutListItemDto(
            row.pay.Id,
            row.pay.TeacherProfileId,
            row.u.FullName,
            row.pay.Amount,
            row.pay.CurrencyCode,
            row.pay.Status == TeacherPayoutStatus.Approved && row.pay.ProcessedAtUtc == null
                ? "InstructionRecorded"
                : row.pay.Status.ToString(),
            row.pay.BankReference,
            row.pay.Reason,
            row.pay.ApprovedByAdminId,
            row.pay.CreatedAtUtc,
            row.pay.ProcessedAtUtc));
    }

    public async Task<IResult> GetTeacherPayoutEligibilityAsync(Guid teacherId, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();

        var teacher = await (
            from tp in db.TeacherProfiles.AsNoTracking()
            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
            where tp.Id == teacherId
            select new { tp, u }
        ).SingleOrDefaultAsync(ct);

        if (teacher is null) return NotFoundProblem("Teacher profile not found.");

        var eligibleEarnings = await db.TeacherEarnings.AsNoTracking()
            .Where(e => e.TeacherProfileId == teacherId && e.Status == TeacherEarningStatus.EligibleForPayout)
            .ToListAsync(ct);

        var heldOrderIds = await db.Refunds.AsNoTracking()
            .Where(r => r.Status == RefundStatus.Requested || r.Status == RefundStatus.Approved || r.Status == RefundStatus.Processed)
            .Select(r => r.OrderId)
            .ToListAsync(ct);

        var unheld = eligibleEarnings.Where(e => !e.OrderId.HasValue || !heldOrderIds.Contains(e.OrderId.Value)).Sum(e => e.NetAmount);
        var held = eligibleEarnings.Where(e => e.OrderId.HasValue && heldOrderIds.Contains(e.OrderId.Value)).Sum(e => e.NetAmount);
        var pendingInstructions = await db.TeacherPayouts.AsNoTracking()
            .Where(p => p.TeacherProfileId == teacherId &&
                        (p.Status == TeacherPayoutStatus.Draft || p.Status == TeacherPayoutStatus.Approved))
            .SumAsync(p => p.Amount, ct);

        return Results.Ok(new AdminTeacherPayoutEligibilityResponse(
            teacherId,
            teacher.u.FullName,
            teacher.u.IsActive && teacher.u.SuspendedAtUtc == null,
            unheld,
            held,
            pendingInstructions,
            Math.Max(0m, unheld - pendingInstructions),
            "LKR"));
    }

    public async Task<IResult> ListUsersAsync(
        ClaimsPrincipal principal,
        string? search,
        string? role,
        bool? isActive,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();
        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50) return BadRequestProblem("Invalid pagination.");

        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u => u.FullName.Contains(term) || (u.Email != null && u.Email.Contains(term)));
        }

        if (isActive.HasValue)
            query = query.Where(u => u.IsActive == isActive.Value);

        if (!string.IsNullOrWhiteSpace(role))
        {
            var normalizedRole = role.Trim();
            var roleId = await db.Roles.AsNoTracking()
                .Where(r => r.Name == normalizedRole)
                .Select(r => (Guid?)r.Id)
                .SingleOrDefaultAsync(ct);
            if (!roleId.HasValue) return BadRequestProblem("Invalid role filter.");

            query = query.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleId.Value));
        }

        var totalCount = await query.CountAsync(ct);
        var users = await query
            .OrderByDescending(u => u.CreatedAtUtc)
            .ThenBy(u => u.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .ToListAsync(ct);

        var userIds = users.Select(u => u.Id).ToArray();
        var rolesByUser = await (
            from ur in db.UserRoles.AsNoTracking()
            join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where userIds.Contains(ur.UserId)
            select new { ur.UserId, RoleName = r.Name ?? "" }
        ).ToListAsync(ct);

        var items = users.Select(u => new AdminUserListItemDto(
            u.Id,
            u.FullName,
            u.Email ?? "",
            rolesByUser.Where(r => r.UserId == u.Id).Select(r => r.RoleName).OrderBy(n => n).ToList(),
            u.IsActive,
            u.EmailConfirmed,
            u.SuspendedAtUtc,
            u.CreatedAtUtc)).ToList();

        return Results.Ok(ToPage(items, p, ps, totalCount));
    }

    public async Task<IResult> GetUserDetailAsync(Guid userId, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return NotFoundProblem("User not found.");

        var roles = (await userManager.GetRolesAsync(user)).OrderBy(r => r).ToList();
        var teacher = await db.TeacherProfiles.AsNoTracking().SingleOrDefaultAsync(t => t.UserId == userId, ct);

        return Results.Ok(new AdminUserDetailResponse(
            user.Id,
            user.FullName,
            user.Email ?? "",
            roles,
            user.IsActive,
            user.EmailConfirmed,
            user.SuspendedAtUtc,
            user.SuspensionReason,
            user.CreatedAtUtc,
            teacher?.Id,
            teacher?.VerificationStatus.ToString(),
            teacher?.IsPublished));
    }

    public async Task<IResult> ListAuditLogsAsync(
        ClaimsPrincipal principal,
        Guid? actorUserId,
        string? entityType,
        string? actionType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();
        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50) return BadRequestProblem("Invalid pagination.");

        var query = db.AuditLogs.AsNoTracking();
        if (actorUserId.HasValue) query = query.Where(a => a.ActorUserId == actorUserId.Value);
        if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(a => a.EntityType == entityType.Trim());
        if (!string.IsNullOrWhiteSpace(actionType)) query = query.Where(a => a.ActionType.Contains(actionType.Trim()));
        if (fromUtc.HasValue) query = query.Where(a => a.CreatedAtUtc >= fromUtc.Value);
        if (toUtc.HasValue) query = query.Where(a => a.CreatedAtUtc <= toUtc.Value);

        var totalCount = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenBy(a => a.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .ToListAsync(ct);

        var actorIds = rows.Where(r => r.ActorUserId.HasValue).Select(r => r.ActorUserId!.Value).Distinct().ToArray();
        var actorNames = await db.Users.AsNoTracking()
            .Where(u => actorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var items = rows.Select(a => new AdminAuditLogItemDto(
            a.Id,
            a.ActorUserId,
            a.ActorUserId.HasValue ? actorNames.GetValueOrDefault(a.ActorUserId.Value, "Staff") : "System",
            a.ActionType,
            a.EntityType,
            a.EntityId,
            a.Description,
            a.CorrelationId,
            a.CreatedAtUtc)).ToList();

        return Results.Ok(ToPage(items, p, ps, totalCount));
    }

    public async Task<IResult> GetAuditLogDetailAsync(Guid auditLogId, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await ResolveActiveAdminActorAsync(principal, ct) is null) return UnauthorizedProblem();

        var a = await db.AuditLogs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == auditLogId, ct);
        if (a is null) return NotFoundProblem("Audit log entry not found.");

        var actorName = a.ActorUserId.HasValue
            ? await db.Users.AsNoTracking().Where(u => u.Id == a.ActorUserId.Value).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "Staff"
            : "System";

        return Results.Ok(new AdminAuditLogDetailResponse(
            a.Id,
            a.ActorUserId,
            actorName,
            a.ActionType,
            a.EntityType,
            a.EntityId,
            a.Description,
            a.BeforeData,
            a.AfterData,
            a.CorrelationId,
            a.CreatedAtUtc));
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

    private static AdminPagedResult<T> ToPage<T>(IReadOnlyList<T> items, int page, int pageSize, int totalCount)
    {
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        return new AdminPagedResult<T>(items, page, pageSize, totalCount, totalPages);
    }

    private static IResult UnauthorizedProblem() => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized", detail: "Invalid or inactive admin account.");

    private static IResult BadRequestProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status400BadRequest, title: "Bad Request", detail: detail);

    private static IResult NotFoundProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status404NotFound, title: "Not Found", detail: detail);
}
