using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Discovery;

public sealed class DiscoveryService(URGuruDbContext db, IClock clock)
{
    private static readonly string[] BrowseKeys =
        ["search", "subjectId", "medium", "minFee", "maxFee", "day", "slot", "hasDemo", "page", "pageSize", "sort"];
    private static readonly string[] ClassKeys = ["page", "pageSize"];

    private DateOnly ColomboToday => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
        clock.UtcNow, "Asia/Colombo").DateTime);

    // BR-03/UG-RULE-008: approval and an active account are necessary. In the absence of
    // a profile publication flag, an eligible published offering is the public opt-in.
    private IQueryable<TeacherProfile> EligibleTeachers()
    {
        var classes = EligibleClasses();
        return db.TeacherProfiles.AsNoTracking()
        .Where(p => p.VerificationStatus == VerificationStatus.Approved &&
            db.Users.Any(u => u.Id == p.UserId && u.IsActive && u.SuspendedAtUtc == null) &&
            classes.Any(c => c.TeacherProfileId == p.Id));
    }

    private IQueryable<ClassOffering> EligibleClasses() => db.ClassOfferings.AsNoTracking()
        .Where(c => c.Status == ClassStatus.Published && (c.Grade == 12 || c.Grade == 13) &&
            (c.Medium == "Tamil" || c.Medium == "Sinhala" || c.Medium == "English") &&
            db.ClassSubjects.Any(cs => cs.ClassOfferingId == c.Id &&
                db.Subjects.Any(s => s.Id == cs.SubjectId && s.IsActive &&
                    s.StreamSubjects.Any(link => link.Stream.IsActive &&
                        (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS")))));

    private IQueryable<ClassBatch> EligibleBatches(DateOnly today) => db.ClassBatches.AsNoTracking()
        .Where(b => (b.Status == BatchStatus.Scheduled || b.Status == BatchStatus.Ongoing) &&
            b.StartsOn <= b.EndsOn && b.EndsOn >= today);

    private IQueryable<DemoVideo> EligibleDemos() => db.DemoVideos.AsNoTracking()
        .Where(d => d.ProcessingStatus == DemoVideoProcessingStatus.Ready &&
            d.ModerationStatus == DemoVideoModerationStatus.Approved && d.PublishedAtUtc != null);

    public async Task<IResult> Browse(IQueryCollection query, CancellationToken ct)
    {
        if (!ParseQuery(query, BrowseKeys, out var q, out var error)) return Invalid(error);
        var today = ColomboToday;
        if (q.SubjectId is { } requestedSubject && !await db.Subjects.AnyAsync(s =>
                s.Id == requestedSubject && s.IsActive && s.StreamSubjects.Any(link =>
                    link.Stream.IsActive && (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS")), ct))
            return Invalid("Unsupported subjectId.");
        var matchingClasses = EligibleClasses();
        var teachers = EligibleTeachers();
        if (q.SubjectId is not null)
            matchingClasses = matchingClasses.Where(c => db.ClassSubjects.Any(cs =>
                cs.ClassOfferingId == c.Id && cs.SubjectId == q.SubjectId));
        if (q.Medium is not null)
            matchingClasses = matchingClasses.Where(c => c.Medium == q.Medium);
        if (q.HasDemo == true)
        {
            var demos = EligibleDemos();
            matchingClasses = matchingClasses.Where(c => demos.Any(d =>
                d.ClassOfferingId == c.Id && d.TeacherProfileId == c.TeacherProfileId));
        }
        if (q.Day is not null)
        {
            var day = q.Day.Value;
            var next = NextDay(today, day);
            var batches = EligibleBatches(today);
            var slot = q.Slot;
            matchingClasses = matchingClasses.Where(c =>
                batches.Any(b => b.ClassOfferingId == c.Id && b.StartsOn <= next && b.EndsOn >= next &&
                    db.BatchSchedules.Any(s => s.BatchId == b.Id && s.TimeZoneId == "Asia/Colombo" &&
                        s.DayOfWeek == day && s.StartTime < s.EndTime && s.EffectiveFrom <= next &&
                        (s.EffectiveTo == null || s.EffectiveTo >= next) &&
                        (slot == null || (s.StartTime <= slot && s.EndTime > slot)))));
        }
        teachers = teachers.Where(p => matchingClasses.Any(c => c.TeacherProfileId == p.Id));
        if (q.Search is not null)
        {
            var term = q.Search;
            teachers = teachers.Where(p => db.Users.Any(u => u.Id == p.UserId && u.FullName.Contains(term)) ||
                p.Headline.Contains(term) || matchingClasses.Any(c => c.TeacherProfileId == p.Id && c.Title.Contains(term)));
        }
        var fee = await CurrentFee(ct);
        if (q.MinFee is not null || q.MaxFee is not null)
        {
            if (fee is null || (q.MinFee is not null && fee < q.MinFee) ||
                (q.MaxFee is not null && fee > q.MaxFee))
                teachers = teachers.Where(_ => false);
        }
        var total = await teachers.CountAsync(ct);
        var ordered = q.Sort switch
        {
            "nameDesc" => teachers.Select(p => new { p.Id, p.Headline, p.UserId,
                Name = db.Users.Where(u => u.Id == p.UserId).Select(u => u.FullName).FirstOrDefault()! })
                .OrderByDescending(p => p.Name).ThenBy(p => p.Id),
            _ => teachers.Select(p => new { p.Id, p.Headline, p.UserId,
                Name = db.Users.Where(u => u.Id == p.UserId).Select(u => u.FullName).FirstOrDefault()! })
                .OrderBy(p => p.Name).ThenBy(p => p.Id)
        };
        var rows = await ordered.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToArrayAsync(ct);
        var ids = rows.Select(r => r.Id).ToArray();
        var classes = await LoadClasses(ids, fee, today, ct);
        var items = rows.Select(r =>
        {
            var own = classes.Where(c => c.TeacherId == r.Id).Select(c => c.Value).ToArray();
            return new TeacherSummary(r.Id, r.Name, r.Headline,
                own.SelectMany(c => c.Subjects).DistinctBy(s => s.Id).OrderBy(s => s.Code).ToArray(),
                own.Select(c => c.Medium).Distinct().Order().ToArray(), own);
        }).ToArray();
        return Results.Ok(new Page<TeacherSummary>(items, q.Page, q.PageSize, total));
    }

    public async Task<IResult> Detail(string teacherId, IQueryCollection query, CancellationToken ct)
    {
        if (!Guid.TryParse(teacherId, out var id) || id == Guid.Empty) return Invalid("Invalid teacherId.");
        if (query.Count != 0) return Invalid("Teacher detail does not accept query parameters.");
        var teacher = await EligibleTeachers().Where(p => p.Id == id)
            .Select(p => new { p.Id, p.Headline, p.Bio,
                Name = db.Users.Where(u => u.Id == p.UserId).Select(u => u.FullName).FirstOrDefault()! })
            .SingleOrDefaultAsync(ct);
        if (teacher is null) return Results.NotFound();
        var classes = await LoadClasses([id], await CurrentFee(ct), ColomboToday, ct);
        return Results.Ok(new TeacherDetail(id, teacher.Name, teacher.Headline, teacher.Bio,
            classes.Select(c => c.Value).ToArray()));
    }

    public async Task<IResult> Classes(string teacherId, IQueryCollection query, CancellationToken ct)
    {
        if (!Guid.TryParse(teacherId, out var id) || id == Guid.Empty) return Invalid("Invalid teacherId.");
        if (!ParseQuery(query, ClassKeys, out var q, out var error)) return Invalid(error);
        if (!await EligibleTeachers().AnyAsync(p => p.Id == id, ct)) return Results.NotFound();
        var classes = EligibleClasses().Where(c => c.TeacherProfileId == id);
        var total = await classes.CountAsync(ct);
        var classIds = await classes.OrderBy(c => c.Title).ThenBy(c => c.Id)
            .Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).Select(c => c.Id).ToArrayAsync(ct);
        var loaded = await LoadClasses([id], await CurrentFee(ct), ColomboToday, ct, classIds);
        var byId = loaded.ToDictionary(c => c.Value.Id, c => c.Value);
        return Results.Ok(new Page<PublicClass>(classIds.Select(classId => byId[classId]).ToArray(),
            q.Page, q.PageSize, total));
    }

    private async Task<decimal?> CurrentFee(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var policies = await db.PricingPolicies.AsNoTracking().Where(p => p.IsActive &&
            p.EffectiveFromUtc <= now && (p.EffectiveToUtc == null || p.EffectiveToUtc > now))
            .Select(p => p.HourlyRate).Take(2).ToArrayAsync(ct);
        return policies.Length == 1 ? policies[0] : null;
    }

    private async Task<(Guid TeacherId, PublicClass Value)[]> LoadClasses(Guid[] teacherIds,
        decimal? fee, DateOnly today, CancellationToken ct, Guid[]? selectedClassIds = null)
    {
        if (teacherIds.Length == 0) return [];
        var query = EligibleClasses().Where(c => teacherIds.Contains(c.TeacherProfileId));
        if (selectedClassIds is not null) query = query.Where(c => selectedClassIds.Contains(c.Id));
        var rows = await query.OrderBy(c => c.Title).ThenBy(c => c.Id)
            .Select(c => new { c.Id, c.TeacherProfileId, c.Title, c.Grade, c.Medium }).ToArrayAsync(ct);
        var ids = rows.Select(r => r.Id).ToArray();
        if (ids.Length == 0) return [];
        var subjects = await db.ClassSubjects.AsNoTracking().Where(cs => ids.Contains(cs.ClassOfferingId))
            .Join(db.Subjects.AsNoTracking().Where(s => s.IsActive && s.StreamSubjects.Any(link =>
                link.Stream.IsActive && (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS"))),
                cs => cs.SubjectId, s => s.Id, (cs, s) => new { cs.ClassOfferingId,
                    Value = new PublicSubject(s.Id, s.Code, s.Name) }).ToArrayAsync(ct);
        var schedules = await db.BatchSchedules.AsNoTracking()
            .Where(s => ids.Contains(s.Batch.ClassOfferingId) && s.TimeZoneId == "Asia/Colombo" &&
                (s.EffectiveTo == null || s.EffectiveTo >= today) &&
                (s.Batch.Status == BatchStatus.Scheduled || s.Batch.Status == BatchStatus.Ongoing) &&
                s.Batch.StartsOn <= s.Batch.EndsOn && s.Batch.EndsOn >= today)
            .Select(s => new { s.Batch.ClassOfferingId, s.DayOfWeek, s.StartTime, s.EndTime,
                s.EffectiveFrom, s.EffectiveTo, s.Batch.StartsOn, s.Batch.EndsOn }).ToArrayAsync(ct);
        var demos = await EligibleDemos().Where(d => ids.Contains(d.ClassOfferingId))
            .Select(d => new { d.ClassOfferingId, d.TeacherProfileId }).ToArrayAsync(ct);
        return rows.Select(r => (r.TeacherProfileId, new PublicClass(r.Id, r.Title, r.Grade, r.Medium,
            subjects.Where(s => s.ClassOfferingId == r.Id).Select(s => s.Value).OrderBy(s => s.Code).ToArray(),
            schedules.Where(s => s.ClassOfferingId == r.Id && s.StartTime < s.EndTime &&
                s.StartsOn <= NextDay(today, s.DayOfWeek) && s.EndsOn >= NextDay(today, s.DayOfWeek) &&
                s.EffectiveFrom <= NextDay(today, s.DayOfWeek) &&
                (s.EffectiveTo == null || s.EffectiveTo >= NextDay(today, s.DayOfWeek)))
                .Select(s => new PublicSchedule(s.DayOfWeek, s.StartTime, s.EndTime, "Asia/Colombo"))
                .Distinct().OrderBy(s => s.Day).ThenBy(s => s.StartTime).ToArray(), fee,
            demos.Any(d => d.ClassOfferingId == r.Id && d.TeacherProfileId == r.TeacherProfileId)))).ToArray();
    }

    private static DateOnly NextDay(DateOnly today, DayOfWeek day) =>
        today.AddDays(((int)day - (int)today.DayOfWeek + 7) % 7);

    private sealed record Query(string? Search, Guid? SubjectId, string? Medium, decimal? MinFee,
        decimal? MaxFee, DayOfWeek? Day, TimeOnly? Slot, bool? HasDemo, int Page, int PageSize, string Sort);

    private static bool ParseQuery(IQueryCollection input, string[] allowed, out Query value, out string error)
    {
        value = new(null, null, null, null, null, null, null, null, 1, 20, "name");
        error = "Invalid Discovery query parameter.";
        if (input.Any(pair => !allowed.Contains(pair.Key, StringComparer.Ordinal) || pair.Value.Count != 1)) return false;
        string? Get(string key) => input.TryGetValue(key, out StringValues v) ? v.ToString() : null;
        var search = Get("search")?.Trim();
        if (search is { Length: 0 or > 100 }) return false;
        Guid? subjectId = null;
        if (Get("subjectId") is { } subject)
        {
            if (!Guid.TryParse(subject, out var parsed) || parsed == Guid.Empty) return false;
            subjectId = parsed;
        }
        var medium = Get("medium");
        if (medium is not null && medium is not ("Tamil" or "Sinhala" or "English")) return false;
        decimal? min = null, max = null;
        if (Get("minFee") is { } minText)
        {
            if (!decimal.TryParse(minText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) || parsed < 0) return false;
            min = parsed;
        }
        if (Get("maxFee") is { } maxText)
        {
            if (!decimal.TryParse(maxText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) || parsed < 0) return false;
            max = parsed;
        }
        if (min > max) return false;
        DayOfWeek? day = null;
        if (Get("day") is { } dayText)
        {
            if (!Enum.TryParse<DayOfWeek>(dayText, true, out var parsed) ||
                !Enum.IsDefined(parsed) || int.TryParse(dayText, out _)) return false;
            day = parsed;
        }
        TimeOnly? slot = null;
        if (Get("slot") is { } slotText)
        {
            if (day is null || !TimeOnly.TryParseExact(slotText, "HH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed)) return false;
            slot = parsed;
        }
        bool? hasDemo = null;
        if (Get("hasDemo") is { } demoText)
        {
            if (!bool.TryParse(demoText, out var parsed)) return false;
            hasDemo = parsed;
        }
        var page = 1;
        if (Get("page") is { } pageText && (!int.TryParse(pageText, out page) || page < 1 || page > 10000)) return false;
        var size = 20;
        if (Get("pageSize") is { } sizeText && (!int.TryParse(sizeText, out size) || size < 1 || size > 50)) return false;
        var sort = Get("sort") ?? "name";
        if (sort is not ("name" or "nameDesc")) return false;
        value = new(search, subjectId, medium, min, max, day, slot, hasDemo, page, size, sort);
        return true;
    }

    private static IResult Invalid(string error) => Results.BadRequest(new { error });
}
