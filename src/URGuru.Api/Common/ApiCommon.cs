using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Persistence;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Notifications.Domain;
using URGuru.Modules.Payouts.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Common;

/// <summary>Shared helpers for the MVP feature endpoints (identity lookup, paging, audit, notifications).</summary>
public static class ApiCommon
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public static RouteGroupBuilder NoStore(this RouteGroupBuilder group)
    {
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });
        return group;
    }

    public static Guid? UserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out var id) ? id : null;

    public static bool IsAdmin(this ClaimsPrincipal principal) => principal.IsInRole("Admin");

    public static IResult Problem(int status, string title, string? detail = null) =>
        Results.Problem(statusCode: status, title: title, detail: detail);

    public static IResult NotFound(string what) => Problem(404, "Not Found", $"{what} not found.");

    public static bool TryPage(int? page, int? pageSize, out int p, out int size, out IResult? error)
    {
        p = page ?? 1;
        size = pageSize ?? DefaultPageSize;
        error = null;
        if (p < 1 || size < 1 || size > MaxPageSize)
        {
            error = Problem(400, "Invalid paging", $"page must be >= 1 and pageSize between 1 and {MaxPageSize}.");
            return false;
        }
        return true;
    }

    public static async Task<PagedResult<T>> ToPagedAsync<T>(this IQueryable<T> query, int page, int pageSize,
        CancellationToken ct)
    {
        var total = await query.CountAsync(ct);
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<T>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize));
    }

    public static bool TryParseEnum<TEnum>(string? value, out TEnum? result) where TEnum : struct, Enum
    {
        result = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (Enum.TryParse<TEnum>(value, true, out var parsed) && Enum.IsDefined(parsed) &&
            !int.TryParse(value, out _))
        {
            result = parsed;
            return true;
        }
        return false;
    }

    public static Task<StudentProfile?> StudentProfileAsync(this URGuruDbContext db, Guid userId,
        CancellationToken ct) => db.StudentProfiles.SingleOrDefaultAsync(s => s.UserId == userId, ct);

    public static Task<TeacherProfile?> ApprovedTeacherAsync(this URGuruDbContext db, Guid userId,
        CancellationToken ct) => db.TeacherProfiles.SingleOrDefaultAsync(t => t.UserId == userId &&
        t.VerificationStatus == VerificationStatus.Approved, ct);

    /// <summary>
    /// Paid, verified, active entitlement to a batch (same rule as ClassService.CalculateIsAccessActive).
    /// </summary>
    public static IQueryable<Enrollment> EntitledEnrollments(this URGuruDbContext db, DateTimeOffset now) =>
        db.Enrollments.Where(e => e.Status == EnrollmentStatus.Active && e.OnHoldAtUtc == null &&
            e.AccessStartsAtUtc <= now && (e.AccessEndsAtUtc == null || e.AccessEndsAtUtc >= now) &&
            e.Batch.Status != BatchStatus.Cancelled && e.OrderId != null &&
            db.Orders.Any(o => o.Id == e.OrderId && o.Status == OrderStatus.Paid));

    public static Task<bool> IsEntitledAsync(this URGuruDbContext db, Guid studentProfileId, Guid batchId,
        DateTimeOffset now, CancellationToken ct) =>
        db.EntitledEnrollments(now).AnyAsync(e => e.StudentId == studentProfileId && e.BatchId == batchId, ct);

    public static Task<bool> TeacherOwnsBatchAsync(this URGuruDbContext db, Guid teacherProfileId, Guid batchId,
        CancellationToken ct) =>
        db.ClassBatches.AnyAsync(b => b.Id == batchId && b.ClassOffering.TeacherProfileId == teacherProfileId, ct);

    public static void Audit(this URGuruDbContext db, Guid? actor, string action, string entityType, object entityId,
        string description, object? before = null, object? after = null, DateTimeOffset? at = null) =>
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(), ActorUserId = actor, ActionType = action, EntityType = entityType,
            EntityId = entityId.ToString() ?? string.Empty, Description = Truncate(description, 1000),
            BeforeData = before is null ? null : JsonSerializer.Serialize(before),
            AfterData = after is null ? null : JsonSerializer.Serialize(after),
            CreatedAtUtc = at ?? DateTimeOffset.UtcNow
        });

    public static void Notify(this URGuruDbContext db, Guid userId, string type, string title, string message,
        string? entityType = null, Guid? entityId = null, DateTimeOffset? at = null) =>
        db.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(), UserId = userId, Type = type, Title = Truncate(title, 200),
            Message = Truncate(message, 1000), RelatedEntityType = entityType, RelatedEntityId = entityId,
            CreatedAtUtc = at ?? DateTimeOffset.UtcNow
        });

    /// <summary>Adds a balanced double-entry posting group. Ledger rows are append-only.</summary>
    public static void Post(this URGuruDbContext db, string sourceType, Guid sourceId, DateTimeOffset at,
        params (string Account, decimal Debit, decimal Credit)[] lines)
    {
        if (lines.Sum(l => l.Debit) != lines.Sum(l => l.Credit))
            throw new InvalidOperationException("Unbalanced ledger posting.");
        var group = Guid.NewGuid();
        foreach (var line in lines.Where(l => l.Debit != 0 || l.Credit != 0))
            db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
            {
                Id = Guid.NewGuid(), TransactionGroupId = group,
                EntryType = line.Debit > 0 ? FinancialEntryType.Debit : FinancialEntryType.Credit,
                AccountCode = line.Account, DebitAmount = line.Debit, CreditAmount = line.Credit,
                SourceType = sourceType, SourceId = sourceId, CreatedAtUtc = at
            });
    }

    public static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public static class LedgerAccounts
{
    public const string GatewayClearing = "GATEWAY_CLEARING";
    public const string TeacherPayable = "TEACHER_PAYABLE";
    public const string PlatformCommission = "PLATFORM_COMMISSION";
    public const string RefundsPayable = "REFUNDS_PAYABLE";
    public const string Bank = "BANK";
}
