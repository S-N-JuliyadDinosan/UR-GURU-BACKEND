using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using URGuru.Api.Persistence;
using URGuru.Api.Demos;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Notifications.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Classes;

public sealed class ClassService(
    URGuruDbContext db,
    IClock clock,
    ILogger<ClassService> logger)
{
    private static readonly Dictionary<string, string> SupportedMediums = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tamil"] = "Tamil",
        ["Sinhala"] = "Sinhala",
        ["English"] = "English"
    };

    private static readonly HashSet<string> AllowedPatchProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "title", "description", "grade", "medium", "subjectIds", "proposedHourlyRate"
    };

    public async Task<IResult> CreateClassOfferingAsync(
        ClaimsPrincipal principal,
        CreateClassOfferingRequest request,
        CancellationToken ct)
    {
        // 1. Authenticate user identifier from JWT claims
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        // 2. Resolve teacher profile from authenticated user (never from client request)
        var teacherProfile = await db.TeacherProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (teacherProfile is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Teacher profile not found.");
        }

        // 3. Validate title
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Title is required.");
        }

        var trimmedTitle = request.Title.Trim();
        if (trimmedTitle.Length > 200)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Title cannot exceed 200 characters.");
        }

        // 4. Validate description
        if (string.IsNullOrWhiteSpace(request.Description))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Description is required.");
        }

        var trimmedDescription = request.Description.Trim();
        if (trimmedDescription.Length > 2000)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Description cannot exceed 2000 characters.");
        }

        // 5. Validate grade (12 or 13)
        if (request.Grade is not (12 or 13))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Grade must be 12 or 13.");
        }

        // 6. Validate medium (Tamil, Sinhala, English)
        if (string.IsNullOrWhiteSpace(request.Medium) || !SupportedMediums.TryGetValue(request.Medium.Trim(), out var normalizedMedium))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Medium must be Tamil, Sinhala, or English.");
        }

        // 7. Validate subject IDs
        if (request.SubjectIds is null || request.SubjectIds.Length == 0)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "At least one subject is required.");
        }

        if (request.SubjectIds.Any(id => id == Guid.Empty))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Subject IDs cannot contain empty GUIDs.");
        }

        if (request.SubjectIds.Distinct().Count() != request.SubjectIds.Length)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Duplicate subjects are not allowed.");
        }

        // 8. Validate curriculum eligibility:
        // Each subject must exist, be active, belong to an active launch stream (BIO or MATHS), and have a current syllabus.
        var requestedSubjectIds = request.SubjectIds.Distinct().ToArray();
        var eligibleSubjectIds = await db.Subjects.AsNoTracking()
            .Where(s => requestedSubjectIds.Contains(s.Id) && s.IsActive &&
                        s.StreamSubjects.Any(link => link.Stream.IsActive && (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS")) &&
                        s.SyllabusVersions.Any(v => v.IsCurrent))
            .Select(s => s.Id)
            .ToListAsync(ct);

        if (eligibleSubjectIds.Count != requestedSubjectIds.Length)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "One or more selected subjects are invalid, inactive, or do not have a current syllabus.");
        }

        // 9. Atomically create ClassOffering and linked ClassSubject records
        if (request.ProposedHourlyRate is < 100 or > 500)
            return Results.Problem(statusCode: 400, detail: "Hourly rate must be between LKR 100 and 500.");

        var classOffering = new ClassOffering
        {
            Id = Guid.NewGuid(),
            TeacherProfileId = teacherProfile.Id,
            Title = trimmedTitle,
            ProposedHourlyRate = request.ProposedHourlyRate,
            Description = trimmedDescription,
            Grade = request.Grade,
            Medium = normalizedMedium,
            Status = ClassStatus.Draft, // Server-controlled Draft status; draft classes are excluded from public discovery
            CreatedAtUtc = clock.UtcNow,
            UpdatedAtUtc = null
        };

        foreach (var subjectId in requestedSubjectIds)
        {
            classOffering.ClassSubjects.Add(new ClassSubject
            {
                ClassOfferingId = classOffering.Id,
                SubjectId = subjectId
            });
        }

        db.ClassOfferings.Add(classOffering);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Teacher {TeacherProfileId} created class offering {ClassId} in Draft status",
            teacherProfile.Id, classOffering.Id);

        // 10. Construct explicit response DTO
        var response = new ClassOfferingResponse(
            classOffering.Id,
            classOffering.TeacherProfileId,
            classOffering.Title,
            classOffering.Description,
            classOffering.Grade,
            classOffering.Medium,
            classOffering.Status.ToString(),
            requestedSubjectIds.Order().ToArray(),
            classOffering.CreatedAtUtc,
            classOffering.UpdatedAtUtc,
            classOffering.ProposedHourlyRate
        );

        return Results.Json(response, statusCode: StatusCodes.Status201Created);
    }

    public async Task<IResult> GetTeacherClassesAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? status,
        CancellationToken ct)
    {
        // 1. Authenticate user identifier from JWT claims
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        // 2. Resolve teacher profile from authenticated user (never from client request)
        var teacherProfile = await db.TeacherProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (teacherProfile is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Teacher profile not found.");
        }

        // 3. Validate pagination parameters
        var actualPage = page ?? 1;
        if (actualPage < 1)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Page must be greater than or equal to 1.");
        }

        var actualPageSize = pageSize ?? 20;
        if (actualPageSize < 1 || actualPageSize > 100)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "PageSize must be between 1 and 100.");
        }

        // 4. Validate optional status filter
        ClassStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (Enum.TryParse<ClassStatus>(status.Trim(), ignoreCase: true, out var parsedStatus))
            {
                statusFilter = parsedStatus;
            }
            else
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Invalid status filter. Allowed values: Draft, Published, Archived.");
            }
        }

        // 5. Query teacher's own classes using read-only EF query
        var query = db.ClassOfferings
            .AsNoTracking()
            .Where(c => c.TeacherProfileId == teacherProfile.Id);

        if (statusFilter.HasValue)
        {
            query = query.Where(c => c.Status == statusFilter.Value);
        }

        var totalCount = await query.CountAsync(ct);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)actualPageSize);

        // Deterministic ordering: newest first with Id as tie-breaker
        var items = await query
            .OrderByDescending(c => c.CreatedAtUtc)
            .ThenByDescending(c => c.Id)
            .Skip((actualPage - 1) * actualPageSize)
            .Take(actualPageSize)
            .Select(c => new ClassOfferingResponse(
                c.Id,
                c.TeacherProfileId,
                c.Title,
                c.Description,
                c.Grade,
                c.Medium,
                c.Status.ToString(),
                c.ClassSubjects.Select(cs => cs.SubjectId).OrderBy(id => id).ToArray(),
                c.CreatedAtUtc,
                c.UpdatedAtUtc,
                c.ProposedHourlyRate
            ))
            .ToListAsync(ct);

        return Results.Ok(new PagedResult<ClassOfferingResponse>(
            items,
            actualPage,
            actualPageSize,
            totalCount,
            totalPages
        ));
    }

    public async Task<IResult> UpdateClassOfferingAsync(
        Guid classId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken ct)
    {
        // 1. Authenticate user identifier from JWT claims
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        // 2. Resolve teacher profile from authenticated user
        var teacherProfile = await db.TeacherProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (teacherProfile is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Teacher profile not found.");
        }

        // 3. Parse and validate JSON request body
        JsonDocument doc;
        try
        {
            doc = await JsonDocument.ParseAsync(httpContext.Request.Body, cancellationToken: ct);
        }
        catch (JsonException)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Invalid or empty JSON body.");
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Request body must be a JSON object.");
            }

            var root = doc.RootElement;
            var properties = root.EnumerateObject().ToList();

            if (properties.Count == 0)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Request body must contain at least one field to update.");
            }

            // Check for unknown/unsupported properties (e.g. price, hourlyRate, teacherId, status, id)
            foreach (var prop in properties)
            {
                if (!AllowedPatchProperties.Contains(prop.Name))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: $"Unsupported property '{prop.Name}'.");
                }
            }

            // 4. Retrieve class offering owned by this teacher (never leak other teachers' classes)
            var classOffering = await db.ClassOfferings
                .Include(c => c.ClassSubjects)
                .FirstOrDefaultAsync(c => c.Id == classId && c.TeacherProfileId == teacherProfile.Id, ct);

            if (classOffering is null)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not Found",
                    detail: "Class offering not found.");
            }

            // 5. Lifecycle restriction: Only Draft classes can be edited
            if (classOffering.Status != ClassStatus.Draft)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: "Only classes in Draft status can be edited. Published or Archived classes cannot be modified directly.");
            }

            // 6. Validate parsed fields
            string? newTitle = null;
            if (root.TryGetProperty("title", out var titleProp))
            {
                if (titleProp.ValueKind == JsonValueKind.Null)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Title cannot be null.");
                if (titleProp.ValueKind != JsonValueKind.String)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Title must be a string.");

                var trimmed = titleProp.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(trimmed))
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Title cannot be empty.");
                if (trimmed.Length > 200)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Title cannot exceed 200 characters.");

                newTitle = trimmed;
            }

            string? newDescription = null;
            if (root.TryGetProperty("description", out var descProp))
            {
                if (descProp.ValueKind == JsonValueKind.Null)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Description cannot be null.");
                if (descProp.ValueKind != JsonValueKind.String)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Description must be a string.");

                var trimmed = descProp.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(trimmed))
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Description cannot be empty.");
                if (trimmed.Length > 2000)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Description cannot exceed 2000 characters.");

                newDescription = trimmed;
            }

            int? newGrade = null;
            if (root.TryGetProperty("grade", out var gradeProp))
            {
                if (gradeProp.ValueKind == JsonValueKind.Null)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Grade cannot be null.");
                if (gradeProp.ValueKind != JsonValueKind.Number || !gradeProp.TryGetInt32(out var g))
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Grade must be an integer.");
                if (g is not (12 or 13))
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Grade must be 12 or 13.");

                newGrade = g;
            }

            string? newMedium = null;
            if (root.TryGetProperty("medium", out var mediumProp))
            {
                if (mediumProp.ValueKind == JsonValueKind.Null)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Medium cannot be null.");
                if (mediumProp.ValueKind != JsonValueKind.String)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Medium must be a string.");

                var trimmed = mediumProp.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(trimmed) || !SupportedMediums.TryGetValue(trimmed, out var normalized))
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Medium must be Tamil, Sinhala, or English.");

                newMedium = normalized;
            }

            Guid[]? newSubjectIds = null;
            if (root.TryGetProperty("subjectIds", out var subjectsProp))
            {
                if (subjectsProp.ValueKind == JsonValueKind.Null)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "SubjectIds cannot be null.");
                if (subjectsProp.ValueKind != JsonValueKind.Array)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "SubjectIds must be an array of GUIDs.");

                var idList = new List<Guid>();
                foreach (var item in subjectsProp.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String || !Guid.TryParse(item.GetString(), out var parsedId))
                        return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Invalid GUID format in subjectIds.");
                    idList.Add(parsedId);
                }

                if (idList.Count == 0)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "At least one subject is required.");
                if (idList.Any(id => id == Guid.Empty))
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Subject IDs cannot contain empty GUIDs.");
                if (idList.Distinct().Count() != idList.Count)
                    return Results.Problem(statusCode: 400, title: "Bad Request", detail: "Duplicate subjects are not allowed.");

                // Validate curriculum eligibility for all requested subjects
                var distinctIds = idList.Distinct().ToArray();
                var eligibleIds = await db.Subjects.AsNoTracking()
                    .Where(s => distinctIds.Contains(s.Id) && s.IsActive &&
                                s.StreamSubjects.Any(link => link.Stream.IsActive && (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS")) &&
                                s.SyllabusVersions.Any(v => v.IsCurrent))
                    .Select(s => s.Id)
                    .ToListAsync(ct);

                if (eligibleIds.Count != distinctIds.Length)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "One or more selected subjects are invalid, inactive, or do not have a current syllabus.");
                }

                newSubjectIds = distinctIds;
            }

            // 7. Active Enrollment Guard: Protect existing batches & active enrollments from incompatible academic edits
            bool changingAcademic = (newGrade.HasValue && newGrade.Value != classOffering.Grade) ||
                                   (newMedium is not null && newMedium != classOffering.Medium) ||
                                   (newSubjectIds is not null && !classOffering.ClassSubjects.Select(cs => cs.SubjectId).ToHashSet().SetEquals(newSubjectIds));

            if (changingAcademic)
            {
                var hasActiveEnrollments = await db.Enrollments
                    .AnyAsync(e => e.Batch.ClassOfferingId == classId && e.Status == EnrollmentStatus.Active, ct);

                if (hasActiveEnrollments)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Conflict",
                        detail: "Cannot modify academic parameters (grade, medium, subjects) while active enrollments exist.");
                }
            }

            // 8. Apply actual mutations atomically
            bool hasChanges = false;
            if (properties.FirstOrDefault(p => p.Name.Equals("proposedHourlyRate", StringComparison.OrdinalIgnoreCase)).Value is { ValueKind: not JsonValueKind.Undefined } rate)
            {
                if (rate.ValueKind != JsonValueKind.Number || !rate.TryGetInt32(out var hourlyRate) || hourlyRate is < 100 or > 500)
                    return Results.Problem(statusCode: 400, detail: "Hourly rate must be between LKR 100 and 500.");
                hasChanges |= classOffering.ProposedHourlyRate != hourlyRate;
                classOffering.ProposedHourlyRate = hourlyRate;
            }

            if (newTitle is not null && newTitle != classOffering.Title)
            {
                classOffering.Title = newTitle;
                hasChanges = true;
            }

            if (newDescription is not null && newDescription != classOffering.Description)
            {
                classOffering.Description = newDescription;
                hasChanges = true;
            }

            if (newGrade.HasValue && newGrade.Value != classOffering.Grade)
            {
                classOffering.Grade = newGrade.Value;
                hasChanges = true;
            }

            if (newMedium is not null && newMedium != classOffering.Medium)
            {
                classOffering.Medium = newMedium;
                hasChanges = true;
            }

            if (newSubjectIds is not null)
            {
                var existingSubjectIds = classOffering.ClassSubjects.Select(cs => cs.SubjectId).ToHashSet();
                var incomingSet = newSubjectIds.ToHashSet();

                if (!existingSubjectIds.SetEquals(incomingSet))
                {
                    hasChanges = true;

                    // Remove subjects that are no longer selected
                    var toRemove = classOffering.ClassSubjects.Where(cs => !incomingSet.Contains(cs.SubjectId)).ToList();
                    foreach (var cs in toRemove)
                    {
                        db.ClassSubjects.Remove(cs);
                    }

                    // Add newly selected subjects
                    foreach (var subId in newSubjectIds.Where(id => !existingSubjectIds.Contains(id)))
                    {
                        db.ClassSubjects.Add(new ClassSubject
                        {
                            ClassOfferingId = classOffering.Id,
                            SubjectId = subId
                        });
                    }
                }
            }

            if (hasChanges)
            {
                classOffering.UpdatedAtUtc = clock.UtcNow;
                await db.SaveChangesAsync(ct);

                logger.LogInformation("Teacher {TeacherProfileId} updated class offering {ClassId}",
                    teacherProfile.Id, classOffering.Id);
            }

            var currentSubjectIds = classOffering.ClassSubjects
                .Select(cs => cs.SubjectId)
                .OrderBy(id => id)
                .ToArray();

            var response = new ClassOfferingResponse(
                classOffering.Id,
                classOffering.TeacherProfileId,
                classOffering.Title,
                classOffering.Description,
                classOffering.Grade,
                classOffering.Medium,
                classOffering.Status.ToString(),
                currentSubjectIds,
                classOffering.CreatedAtUtc,
                classOffering.UpdatedAtUtc,
                classOffering.ProposedHourlyRate
            );

            return Results.Ok(response);
        }
    }

    public async Task<IResult> CreateClassBatchAsync(
        Guid classId,
        ClaimsPrincipal principal,
        CreateClassBatchRequest request,
        CancellationToken ct)
    {
        // 1. Authenticate user identifier from JWT claims
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        // 2. Resolve teacher profile from authenticated user (never from client request)
        var teacherProfile = await db.TeacherProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (teacherProfile is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Teacher profile not found.");
        }

        // 3. Resolve class offering owned by this teacher
        var classOffering = await db.ClassOfferings
            .FirstOrDefaultAsync(c => c.Id == classId && c.TeacherProfileId == teacherProfile.Id, ct);

        if (classOffering is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Class offering not found.");
        }

        // 4. Lifecycle rule: Archived classes cannot accept new batches
        if (classOffering.Status == ClassStatus.Archived)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Conflict",
                detail: "Cannot create batches for an archived class.");
        }

        // 5. Validate batchName
        if (string.IsNullOrWhiteSpace(request.BatchName))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Batch name is required.");
        }

        var trimmedBatchName = request.BatchName.Trim();
        if (trimmedBatchName.Length > 100)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Batch name cannot exceed 100 characters.");
        }

        // 6. Validate capacity (between 1 and 20; defaults to 20 if omitted)
        var capacity = request.Capacity ?? 20;
        if (capacity is < 1 or > 20)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Capacity must be between 1 and 20.");
        }

        // 7. Validate startsOn and endsOn dates
        if (!request.StartsOn.HasValue)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "StartsOn date is required.");
        }

        if (!request.EndsOn.HasValue)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "EndsOn date is required.");
        }

        var startsOn = request.StartsOn.Value;
        var endsOn = request.EndsOn.Value;

        if (endsOn < startsOn)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Batch startsOn date must be on or before endsOn date.");
        }

        // 8. Validate schedules collection
        if (request.Schedules is null || request.Schedules.Length == 0)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "At least one schedule is required for the batch.");
        }

        var validatedSchedules = new List<NormalizedSchedule>();

        for (int i = 0; i < request.Schedules.Length; i++)
        {
            var s = request.Schedules[i];

            if (!Enum.IsDefined(typeof(DayOfWeek), s.DayOfWeek))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: $"Schedule[{i}] has an invalid day of week.");
            }

            if (s.StartTime >= s.EndTime)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: $"Schedule[{i}] startTime ({s.StartTime}) must be earlier than endTime ({s.EndTime}).");
            }

            var timeZoneId = string.IsNullOrWhiteSpace(s.TimeZoneId) ? "Asia/Colombo" : s.TimeZoneId.Trim();
            if (timeZoneId.Length > 50)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: $"Schedule[{i}] timezone cannot exceed 50 characters.");
            }

            if (!IsValidTimeZone(timeZoneId))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: $"Schedule[{i}] has an invalid timezone '{timeZoneId}'.");
            }

            var effFrom = s.EffectiveFrom ?? startsOn;
            var effTo = s.EffectiveTo ?? endsOn;

            if (effTo < effFrom)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: $"Schedule[{i}] effectiveFrom ({effFrom}) must be on or before effectiveTo ({effTo}).");
            }

            if (effFrom < startsOn || effFrom > endsOn)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: $"Schedule[{i}] effectiveFrom ({effFrom}) must be within the batch date range ({startsOn} to {endsOn}).");
            }

            if (effTo < startsOn || effTo > endsOn)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: $"Schedule[{i}] effectiveTo ({effTo}) must be within the batch date range ({startsOn} to {endsOn}).");
            }

            validatedSchedules.Add(new NormalizedSchedule(
                s.DayOfWeek,
                s.StartTime,
                s.EndTime,
                timeZoneId,
                effFrom,
                effTo
            ));
        }

        // 9. Reject duplicate / overlapping schedules within the submitted batch
        for (int i = 0; i < validatedSchedules.Count; i++)
        {
            for (int j = i + 1; j < validatedSchedules.Count; j++)
            {
                var a = validatedSchedules[i];
                var b = validatedSchedules[j];

                if (SchedulesConflict(a.DayOfWeek, a.StartTime, a.EndTime, a.TimeZoneId, a.EffectiveFrom, a.EffectiveTo,
                                      b.DayOfWeek, b.StartTime, b.EndTime, b.TimeZoneId, b.EffectiveFrom, b.EffectiveTo))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: $"Overlapping schedules detected within the batch for {a.DayOfWeek}.");
                }
            }
        }

        // 10. Inspect defined teacher scheduling conflicts across existing active batches
        var existingBatches = await db.ClassBatches
            .Include(b => b.BatchSchedules)
            .Where(b => b.ClassOffering.TeacherProfileId == teacherProfile.Id
                     && b.Status != BatchStatus.Cancelled
                     && b.Status != BatchStatus.Completed)
            .ToListAsync(ct);

        foreach (var existingBatch in existingBatches)
        {
            foreach (var es in existingBatch.BatchSchedules)
            {
                var esFrom = es.EffectiveFrom;
                var esTo = es.EffectiveTo ?? existingBatch.EndsOn;

                foreach (var ns in validatedSchedules)
                {
                    if (SchedulesConflict(ns.DayOfWeek, ns.StartTime, ns.EndTime, ns.TimeZoneId, ns.EffectiveFrom, ns.EffectiveTo,
                                          es.DayOfWeek, es.StartTime, es.EndTime, es.TimeZoneId, esFrom, esTo))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status409Conflict,
                            title: "Conflict",
                            detail: $"Teacher has a scheduling conflict on {ns.DayOfWeek} between {ns.StartTime} and {ns.EndTime} with batch '{existingBatch.BatchName}'.");
                    }
                }
            }
        }

        // 11. Create ClassBatch and BatchSchedule records atomically
        var batchId = Guid.NewGuid();
        var now = clock.UtcNow;

        var newBatch = new ClassBatch
        {
            Id = batchId,
            ClassOfferingId = classId,
            BatchName = trimmedBatchName,
            Capacity = capacity,
            Status = BatchStatus.Draft,
            StartsOn = startsOn,
            EndsOn = endsOn,
            CreatedAtUtc = now,
            UpdatedAtUtc = null
        };

        var scheduleEntities = validatedSchedules.Select(s => new BatchSchedule
        {
            Id = Guid.NewGuid(),
            BatchId = batchId,
            DayOfWeek = s.DayOfWeek,
            StartTime = s.StartTime,
            EndTime = s.EndTime,
            TimeZoneId = s.TimeZoneId,
            EffectiveFrom = s.EffectiveFrom,
            EffectiveTo = s.EffectiveTo
        }).ToList();

        newBatch.BatchSchedules = scheduleEntities;
        db.ClassBatches.Add(newBatch);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Teacher {TeacherProfileId} created batch {BatchId} ('{BatchName}') for class {ClassId}",
            teacherProfile.Id, newBatch.Id, newBatch.BatchName, classOffering.Id);

        // 12. Build and return explicit response DTO (201 Created without unimplemented Location header)
        var scheduleResponses = scheduleEntities.Select(s => new BatchScheduleResponse(
            s.Id,
            s.BatchId,
            s.DayOfWeek.ToString(),
            s.StartTime,
            s.EndTime,
            s.TimeZoneId,
            s.EffectiveFrom,
            s.EffectiveTo
        )).ToList();

        var response = new ClassBatchResponse(
            newBatch.Id,
            newBatch.ClassOfferingId,
            newBatch.BatchName,
            newBatch.Capacity,
            newBatch.Status.ToString(),
            newBatch.StartsOn,
            newBatch.EndsOn,
            scheduleResponses,
            newBatch.CreatedAtUtc,
            newBatch.UpdatedAtUtc
        );

        return Results.Json(response, statusCode: StatusCodes.Status201Created);
    }

    public async Task<IResult> UpdateClassBatchAsync(
        Guid batchId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken ct)
    {
        // 1. Authenticate user identifier from JWT claims
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        // 2. Resolve teacher profile from authenticated user
        var teacherProfile = await db.TeacherProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (teacherProfile is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Teacher profile not found.");
        }

        // 3. Resolve batch and verify teacher ownership
        var batch = await db.ClassBatches
            .Include(b => b.ClassOffering)
            .Include(b => b.BatchSchedules)
            .Include(b => b.Enrollments)
            .Include(b => b.SeatReservations)
            .FirstOrDefaultAsync(b => b.Id == batchId, ct);

        if (batch is null || batch.ClassOffering.TeacherProfileId != teacherProfile.Id)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Batch not found.");
        }

        // 4. Lifecycle rule: Archived class check & terminal batch status check
        if (batch.ClassOffering.Status == ClassStatus.Archived)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Conflict",
                detail: "Cannot modify a batch belonging to an archived class.");
        }

        if (batch.Status == BatchStatus.Completed)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Conflict",
                detail: "Cannot modify a completed batch.");
        }

        // 5. Parse JSON body
        JsonDocument doc;
        try
        {
            doc = await JsonDocument.ParseAsync(httpContext.Request.Body, cancellationToken: ct);
        }
        catch (JsonException)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Invalid JSON payload.");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Expected a JSON object.");
            }

            var properties = root.EnumerateObject().ToList();
            if (properties.Count == 0)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Update body cannot be empty.");
            }

            // Check for unknown or forbidden properties
            var allowedProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "batchName", "capacity", "startsOn", "endsOn", "schedules", "status"
            };

            foreach (var prop in properties)
            {
                if (!allowedProperties.Contains(prop.Name))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: $"Property '{prop.Name}' is not allowed in batch update. Client cannot modify ownership, identifiers, prices, seat counts, or timestamps.");
                }

                if (prop.Value.ValueKind == JsonValueKind.Null)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: $"Field '{prop.Name}' cannot be explicitly set to null.");
                }
            }

            if (batch.Status == BatchStatus.Cancelled)
            {
                if (properties.Count == 1 &&
                    root.TryGetProperty("status", out var sProp) &&
                    string.Equals(sProp.GetString(), "Cancelled", StringComparison.OrdinalIgnoreCase))
                {
                    var schedResponses = batch.BatchSchedules.Select(s => new BatchScheduleResponse(
                        s.Id,
                        s.BatchId,
                        s.DayOfWeek.ToString(),
                        s.StartTime,
                        s.EndTime,
                        s.TimeZoneId,
                        s.EffectiveFrom,
                        s.EffectiveTo
                    )).ToList();

                    var existingResponse = new ClassBatchResponse(
                        batch.Id,
                        batch.ClassOfferingId,
                        batch.BatchName,
                        batch.Capacity,
                        batch.Status.ToString(),
                        batch.StartsOn,
                        batch.EndsOn,
                        schedResponses,
                        batch.CreatedAtUtc,
                        batch.UpdatedAtUtc
                    );

                    return Results.Ok(existingResponse);
                }

                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: "Cannot modify a cancelled batch.");
            }

            // Flags & variables for proposed changes
            bool hasChanges = false;
            string? newBatchName = null;
            int? newCapacity = null;
            DateOnly? newStartsOn = null;
            DateOnly? newEndsOn = null;
            BatchStatus? newStatus = null;
            List<NormalizedSchedule>? newSchedules = null;

            // 6. Validate batchName if provided
            if (root.TryGetProperty("batchName", out var batchNameProp))
            {
                var val = batchNameProp.GetString();
                if (string.IsNullOrWhiteSpace(val))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "Batch name cannot be empty.");
                }

                var trimmed = val.Trim();
                if (trimmed.Length > 100)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "Batch name cannot exceed 100 characters.");
                }

                newBatchName = trimmed;
            }

            // 7. Validate capacity if provided
            if (root.TryGetProperty("capacity", out var capacityProp))
            {
                if (!capacityProp.TryGetInt32(out var capVal) || capVal is < 1 or > 20)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "Capacity must be between 1 and 20.");
                }

                // Check occupied seats
                var enrolledStudentIds = batch.Enrollments
                    .Where(e => e.Status == EnrollmentStatus.Active)
                    .Select(e => e.StudentId)
                    .ToHashSet();

                var pendingReservationStudentIds = batch.SeatReservations
                    .Where(r => r.Status == SeatReservationStatus.Pending && r.ExpiresAtUtc > clock.UtcNow)
                    .Select(r => r.StudentId)
                    .Where(id => !enrolledStudentIds.Contains(id))
                    .ToHashSet();

                var confirmedReservationStudentIds = batch.SeatReservations
                    .Where(r => r.Status == SeatReservationStatus.Confirmed)
                    .Select(r => r.StudentId)
                    .Where(id => !enrolledStudentIds.Contains(id))
                    .ToHashSet();

                int totalOccupied = enrolledStudentIds.Count + pendingReservationStudentIds.Count + confirmedReservationStudentIds.Count;

                if (capVal < totalOccupied)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Conflict",
                        detail: $"Cannot reduce batch capacity to {capVal}. There are already {totalOccupied} occupied seats ({enrolledStudentIds.Count} active enrollments, {pendingReservationStudentIds.Count} pending reservations).");
                }

                newCapacity = capVal;
            }

            // 8. Validate startsOn and endsOn if provided
            if (root.TryGetProperty("startsOn", out var startsOnProp))
            {
                if (!startsOnProp.TryGetDateTime(out var dtStarts))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "Invalid startsOn date format.");
                }
                newStartsOn = DateOnly.FromDateTime(dtStarts);
            }

            if (root.TryGetProperty("endsOn", out var endsOnProp))
            {
                if (!endsOnProp.TryGetDateTime(out var dtEnds))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "Invalid endsOn date format.");
                }
                newEndsOn = DateOnly.FromDateTime(dtEnds);
            }

            var resultingStartsOn = newStartsOn ?? batch.StartsOn;
            var resultingEndsOn = newEndsOn ?? batch.EndsOn;

            if (resultingEndsOn < resultingStartsOn)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Batch startsOn date must be on or before endsOn date.");
            }

            // 9. Validate status if provided
            if (root.TryGetProperty("status", out var statusProp))
            {
                var statusStr = statusProp.GetString();
                if (string.IsNullOrWhiteSpace(statusStr) || !Enum.TryParse<BatchStatus>(statusStr, true, out var parsedStatus))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: $"Invalid batch status '{statusStr}'.");
                }

                // Supported transitions: Draft -> Scheduled, Draft -> Cancelled, Scheduled -> Cancelled
                if (parsedStatus == batch.Status)
                {
                    // No status change
                }
                else if (parsedStatus == BatchStatus.Cancelled)
                {
                    // Cancellation allowed from Draft or Scheduled
                    newStatus = BatchStatus.Cancelled;
                }
                else if (batch.Status == BatchStatus.Draft && parsedStatus == BatchStatus.Scheduled)
                {
                    newStatus = BatchStatus.Scheduled;
                }
                else
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Conflict",
                        detail: $"Unsupported batch lifecycle transition from '{batch.Status}' to '{parsedStatus}'.");
                }
            }

            // 10. Validate schedules if provided
            bool schedulesProvided = root.TryGetProperty("schedules", out var schedulesProp);
            if (schedulesProvided)
            {
                if (schedulesProp.ValueKind != JsonValueKind.Array || schedulesProp.GetArrayLength() == 0)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "Schedules array cannot be empty.");
                }

                newSchedules = new List<NormalizedSchedule>();
                int idx = 0;
                foreach (var sElem in schedulesProp.EnumerateArray())
                {
                    if (sElem.ValueKind != JsonValueKind.Object)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] must be a JSON object.");
                    }

                    // Check for disallowed properties in schedule element
                    var allowedScheduleProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        "dayOfWeek", "startTime", "endTime", "timeZoneId", "effectiveFrom", "effectiveTo"
                    };

                    foreach (var sp in sElem.EnumerateObject())
                    {
                        if (!allowedScheduleProps.Contains(sp.Name))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Unknown property '{sp.Name}' in schedule[{idx}].");
                        }
                    }

                    if (!sElem.TryGetProperty("dayOfWeek", out var dowProp))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] is missing dayOfWeek.");
                    }

                    DayOfWeek dayOfWeek;
                    if (dowProp.ValueKind == JsonValueKind.String)
                    {
                        if (!Enum.TryParse<DayOfWeek>(dowProp.GetString(), true, out dayOfWeek))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Schedule[{idx}] has an invalid dayOfWeek '{dowProp.GetString()}'.");
                        }
                    }
                    else if (dowProp.ValueKind == JsonValueKind.Number && dowProp.TryGetInt32(out var dowInt) && Enum.IsDefined(typeof(DayOfWeek), dowInt))
                    {
                        dayOfWeek = (DayOfWeek)dowInt;
                    }
                    else
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] has an invalid dayOfWeek.");
                    }

                    if (!sElem.TryGetProperty("startTime", out var stProp) || !TimeOnly.TryParse(stProp.GetString(), out var startTime))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] has an invalid or missing startTime.");
                    }

                    if (!sElem.TryGetProperty("endTime", out var etProp) || !TimeOnly.TryParse(etProp.GetString(), out var endTime))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] has an invalid or missing endTime.");
                    }

                    if (startTime >= endTime)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] startTime ({startTime}) must be earlier than endTime ({endTime}).");
                    }

                    string timeZoneId = "Asia/Colombo";
                    if (sElem.TryGetProperty("timeZoneId", out var tzProp) && tzProp.ValueKind == JsonValueKind.String)
                    {
                        var tzStr = tzProp.GetString();
                        if (!string.IsNullOrWhiteSpace(tzStr))
                            timeZoneId = tzStr.Trim();
                    }

                    if (timeZoneId.Length > 50 || !IsValidTimeZone(timeZoneId))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] has an invalid timezone '{timeZoneId}'.");
                    }

                    DateOnly effFrom = resultingStartsOn;
                    if (sElem.TryGetProperty("effectiveFrom", out var efProp) && efProp.ValueKind == JsonValueKind.String)
                    {
                        if (!DateOnly.TryParse(efProp.GetString(), out effFrom))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Schedule[{idx}] has an invalid effectiveFrom date.");
                        }
                    }

                    DateOnly effTo = resultingEndsOn;
                    if (sElem.TryGetProperty("effectiveTo", out var etoProp) && etoProp.ValueKind == JsonValueKind.String)
                    {
                        if (!DateOnly.TryParse(etoProp.GetString(), out effTo))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Schedule[{idx}] has an invalid effectiveTo date.");
                        }
                    }

                    if (effTo < effFrom)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] effectiveFrom ({effFrom}) must be on or before effectiveTo ({effTo}).");
                    }

                    if (effFrom < resultingStartsOn || effFrom > resultingEndsOn || effTo < resultingStartsOn || effTo > resultingEndsOn)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] effective dates ({effFrom} to {effTo}) must fit within the batch date range ({resultingStartsOn} to {resultingEndsOn}).");
                    }

                    newSchedules.Add(new NormalizedSchedule(dayOfWeek, startTime, endTime, timeZoneId, effFrom, effTo));
                    idx++;
                }

                // Check intra-batch overlap for new schedules
                for (int i = 0; i < newSchedules.Count; i++)
                {
                    for (int j = i + 1; j < newSchedules.Count; j++)
                    {
                        var a = newSchedules[i];
                        var b = newSchedules[j];
                        if (SchedulesConflict(a.DayOfWeek, a.StartTime, a.EndTime, a.TimeZoneId, a.EffectiveFrom, a.EffectiveTo,
                                              b.DayOfWeek, b.StartTime, b.EndTime, b.TimeZoneId, b.EffectiveFrom, b.EffectiveTo))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Overlapping schedules detected within the batch for {a.DayOfWeek}.");
                        }
                    }
                }
            }
            else if (newStartsOn.HasValue || newEndsOn.HasValue)
            {
                // Dates changed but schedules omitted: verify existing schedules fit within the new date range
                foreach (var es in batch.BatchSchedules)
                {
                    var esEffTo = es.EffectiveTo ?? resultingEndsOn;
                    if (es.EffectiveFrom < resultingStartsOn || es.EffectiveFrom > resultingEndsOn ||
                        esEffTo < resultingStartsOn || esEffTo > resultingEndsOn)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: "Existing schedule does not fit within the updated batch dates. Please supply updated schedules.");
                    }
                }
            }

            // 11. Rescheduling rule protection (MVP-04-012)
            bool hasActiveEnrollments = batch.Enrollments.Any(e => e.Status == EnrollmentStatus.Active);
            bool isAcademicScheduleChange = (schedulesProvided && newSchedules is not null) ||
                                            (newStartsOn.HasValue && newStartsOn.Value != batch.StartsOn) ||
                                            (newEndsOn.HasValue && newEndsOn.Value != batch.EndsOn);

            if (hasActiveEnrollments && isAcademicScheduleChange)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: "Batch has active enrollments. Academic schedule and date modifications must be performed via the dedicated rescheduling endpoint (POST /api/v1/teacher/batches/{batchId}/reschedule).");
            }

            // 12. Cross-batch teacher schedule conflict detection (Self-exclusion: exclude current batch!)
            var schedulesToCheck = newSchedules ?? batch.BatchSchedules.Select(s => new NormalizedSchedule(
                s.DayOfWeek, s.StartTime, s.EndTime, s.TimeZoneId, s.EffectiveFrom, s.EffectiveTo ?? resultingEndsOn
            )).ToList();

            var otherBatches = await db.ClassBatches
                .Include(b => b.BatchSchedules)
                .Include(b => b.ClassOffering)
                .Where(b => b.ClassOffering.TeacherProfileId == teacherProfile.Id
                         && b.Id != batch.Id
                         && b.Status != BatchStatus.Cancelled
                         && b.Status != BatchStatus.Completed)
                .ToListAsync(ct);

            foreach (var ob in otherBatches)
            {
                foreach (var obs in ob.BatchSchedules)
                {
                    var obFrom = obs.EffectiveFrom;
                    var obTo = obs.EffectiveTo ?? ob.EndsOn;

                    foreach (var s in schedulesToCheck)
                    {
                        if (SchedulesConflict(s.DayOfWeek, s.StartTime, s.EndTime, s.TimeZoneId, s.EffectiveFrom, s.EffectiveTo,
                                              obs.DayOfWeek, obs.StartTime, obs.EndTime, obs.TimeZoneId, obFrom, obTo))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status409Conflict,
                                title: "Conflict",
                                detail: $"Teacher has a scheduling conflict on {s.DayOfWeek} between {s.StartTime} and {s.EndTime} with batch '{ob.BatchName}'.");
                        }
                    }
                }
            }

            // 13. Determine if actual changes exist
            if (newBatchName is not null && newBatchName != batch.BatchName)
            {
                batch.BatchName = newBatchName;
                hasChanges = true;
            }

            if (newCapacity.HasValue && newCapacity.Value != batch.Capacity)
            {
                batch.Capacity = newCapacity.Value;
                hasChanges = true;
            }

            if (newStartsOn.HasValue && newStartsOn.Value != batch.StartsOn)
            {
                batch.StartsOn = newStartsOn.Value;
                hasChanges = true;
            }

            if (newEndsOn.HasValue && newEndsOn.Value != batch.EndsOn)
            {
                batch.EndsOn = newEndsOn.Value;
                hasChanges = true;
            }

            if (newStatus.HasValue && newStatus.Value != batch.Status)
            {
                batch.Status = newStatus.Value;
                hasChanges = true;

                if (batch.Status == BatchStatus.Cancelled)
                {
                    // Cancel unexpired pending reservations
                    foreach (var res in batch.SeatReservations.Where(r => r.Status == SeatReservationStatus.Pending))
                    {
                        res.Status = SeatReservationStatus.Cancelled;
                    }
                }
            }

            if (newSchedules is not null)
            {
                // Compare existing schedules with new schedules
                bool schedulesChanged = batch.BatchSchedules.Count != newSchedules.Count;
                if (!schedulesChanged)
                {
                    for (int i = 0; i < newSchedules.Count; i++)
                    {
                        var es = batch.BatchSchedules.ElementAt(i);
                        var ns = newSchedules[i];
                        if (es.DayOfWeek != ns.DayOfWeek ||
                            es.StartTime != ns.StartTime ||
                            es.EndTime != ns.EndTime ||
                            !string.Equals(es.TimeZoneId, ns.TimeZoneId, StringComparison.OrdinalIgnoreCase) ||
                            es.EffectiveFrom != ns.EffectiveFrom ||
                            (es.EffectiveTo ?? resultingEndsOn) != ns.EffectiveTo)
                        {
                            schedulesChanged = true;
                            break;
                        }
                    }
                }

                if (schedulesChanged)
                {
                    hasChanges = true;

                    // Atomically replace schedules
                    db.BatchSchedules.RemoveRange(batch.BatchSchedules);

                    var newScheduleEntities = newSchedules.Select(ns => new BatchSchedule
                    {
                        Id = Guid.NewGuid(),
                        BatchId = batch.Id,
                        DayOfWeek = ns.DayOfWeek,
                        StartTime = ns.StartTime,
                        EndTime = ns.EndTime,
                        TimeZoneId = ns.TimeZoneId,
                        EffectiveFrom = ns.EffectiveFrom,
                        EffectiveTo = ns.EffectiveTo
                    }).ToList();

                    batch.BatchSchedules = newScheduleEntities;
                    db.BatchSchedules.AddRange(newScheduleEntities);
                }
            }

            // 14. Save changes atomically with concurrency check
            if (hasChanges)
            {
                batch.UpdatedAtUtc = clock.UtcNow;
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateConcurrencyException)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: "Conflict",
                        detail: "The batch was modified by another operation. Please reload and retry.");
                }

                logger.LogInformation("Teacher {TeacherProfileId} updated batch {BatchId} ('{BatchName}')",
                    teacherProfile.Id, batch.Id, batch.BatchName);
            }

            // 15. Return 200 OK with explicit response DTO
            var scheduleResponses = batch.BatchSchedules.Select(s => new BatchScheduleResponse(
                s.Id,
                s.BatchId,
                s.DayOfWeek.ToString(),
                s.StartTime,
                s.EndTime,
                s.TimeZoneId,
                s.EffectiveFrom,
                s.EffectiveTo
            )).ToList();

            var response = new ClassBatchResponse(
                batch.Id,
                batch.ClassOfferingId,
                batch.BatchName,
                batch.Capacity,
                batch.Status.ToString(),
                batch.StartsOn,
                batch.EndsOn,
                scheduleResponses,
                batch.CreatedAtUtc,
                batch.UpdatedAtUtc
            );

            return Results.Ok(response);
        }
    }

    public async Task<IResult> GetPublicClassesAsync(
        int? page,
        int? pageSize,
        int? grade,
        string? medium,
        Guid? subjectId,
        string? search,
        CancellationToken ct)
    {
        // 1. Validate pagination
        var pageNumber = page ?? 1;
        if (pageNumber < 1)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Page must be at least 1.");
        }

        var pageSizeNumber = pageSize ?? 20;
        if (pageSizeNumber is < 1 or > 100)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "PageSize must be between 1 and 100.");
        }

        // 2. Validate grade filter if provided
        if (grade.HasValue && grade.Value is not (12 or 13))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Grade must be 12 or 13.");
        }

        // 3. Validate medium filter if provided
        string? normalizedMedium = null;
        if (!string.IsNullOrWhiteSpace(medium))
        {
            if (!SupportedMediums.TryGetValue(medium.Trim(), out normalizedMedium))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Medium must be Tamil, Sinhala, or English.");
            }
        }

        // 4. Validate search filter if provided
        string? trimmedSearch = null;
        if (!string.IsNullOrWhiteSpace(search))
        {
            trimmedSearch = search.Trim();
            if (trimmedSearch.Length > 100)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Search term cannot exceed 100 characters.");
            }
        }

        // 5. Query base with visibility rules:
        // Only Published class offerings belonging to Approved teacher profiles whose application user is Active and not Suspended
        var query = from co in db.ClassOfferings.AsNoTracking()
                    join tp in db.TeacherProfiles.AsNoTracking() on co.TeacherProfileId equals tp.Id
                    join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                    where co.Status == ClassStatus.Published
                       && tp.VerificationStatus == VerificationStatus.Approved
                       && tp.IsPublished
                       && u.IsActive
                       && u.SuspendedAtUtc == null
                    select new { ClassOffering = co, TeacherProfile = tp, User = u };

        if (grade.HasValue)
        {
            query = query.Where(x => x.ClassOffering.Grade == grade.Value);
        }

        if (normalizedMedium is not null)
        {
            query = query.Where(x => x.ClassOffering.Medium == normalizedMedium);
        }

        if (subjectId.HasValue && subjectId.Value != Guid.Empty)
        {
            query = query.Where(x => x.ClassOffering.ClassSubjects.Any(cs => cs.SubjectId == subjectId.Value));
        }

        if (trimmedSearch is not null)
        {
            query = query.Where(x => x.ClassOffering.Title.Contains(trimmedSearch)
                                  || x.ClassOffering.Description.Contains(trimmedSearch)
                                  || x.User.FullName.Contains(trimmedSearch));
        }

        // 6. Calculate total count before pagination
        var totalCount = await query.CountAsync(ct);
        var totalPages = (int)Math.Ceiling((double)totalCount / pageSizeNumber);

        // 7. Deterministic ordering: CreatedAtUtc DESC, Id ASC
        var pagedRecords = await query
            .OrderByDescending(x => x.ClassOffering.CreatedAtUtc)
            .ThenBy(x => x.ClassOffering.Id)
            .Skip((pageNumber - 1) * pageSizeNumber)
            .Take(pageSizeNumber)
            .Select(x => new
            {
                x.ClassOffering.Id,
                x.ClassOffering.Title,
                x.ClassOffering.Description,
                x.ClassOffering.Grade,
                x.ClassOffering.Medium,
                x.ClassOffering.CreatedAtUtc,
                Teacher = new PublicTeacherDto(
                    x.TeacherProfile.Id,
                    x.User.FullName,
                    x.TeacherProfile.Headline,
                    x.TeacherProfile.Bio
                ),
                SubjectIds = x.ClassOffering.ClassSubjects.Select(cs => cs.SubjectId).ToList(),
                HasDemoVideo = db.PublicDemos().Any(v => v.ClassOfferingId == x.ClassOffering.Id)
            })
            .ToListAsync(ct);

        // 8. Load subject names efficiently without N+1 queries
        var allSubjectIds = pagedRecords.SelectMany(x => x.SubjectIds).Distinct().ToList();
        var subjectMap = allSubjectIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Subjects
                .AsNoTracking()
                .Where(s => allSubjectIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

        var items = pagedRecords.Select(x => new PublicClassOfferingResponse(
            x.Id,
            x.Title,
            x.Description,
            x.Grade,
            x.Medium,
            x.Teacher,
            x.SubjectIds.Select(sid => new PublicClassSubjectDto(sid, subjectMap.GetValueOrDefault(sid, "Unknown"))).ToList(),
            x.HasDemoVideo,
            x.CreatedAtUtc
        )).ToList();

        var result = new PagedResult<PublicClassOfferingResponse>(
            items,
            pageNumber,
            pageSizeNumber,
            totalCount,
            totalPages
        );

        return Results.Ok(result);
    }

    public async Task<IResult> GetPublicClassByIdAsync(Guid classId, CancellationToken ct)
    {
        // 1. Query class offering with exact visibility rules:
        // Must be Published and belong to an Approved teacher profile whose application user is Active and not Suspended
        var record = await (from co in db.ClassOfferings.AsNoTracking()
                            join tp in db.TeacherProfiles.AsNoTracking() on co.TeacherProfileId equals tp.Id
                            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                            where co.Id == classId
                               && co.Status == ClassStatus.Published
                               && tp.VerificationStatus == VerificationStatus.Approved
                               && tp.IsPublished
                               && u.IsActive
                               && u.SuspendedAtUtc == null
                            select new
                            {
                                co.Id,
                                co.Title,
                                co.Description,
                                co.Grade,
                                co.Medium,
                                co.CreatedAtUtc,
                                co.UpdatedAtUtc,
                                Teacher = new PublicTeacherDto(
                                    tp.Id,
                                    u.FullName,
                                    tp.Headline,
                                    tp.Bio
                                ),
                                SubjectIds = co.ClassSubjects.Select(cs => cs.SubjectId).ToList()
                            })
                            .FirstOrDefaultAsync(ct);

        // 2. Return generic 404 for nonexistent, Draft, Archived, or otherwise hidden classes without revealing why
        if (record is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Class offering not found.");
        }

        // 3. Load subject names efficiently without N+1 queries
        var subjectIds = record.SubjectIds;
        var subjectMap = subjectIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Subjects
                .AsNoTracking()
                .Where(s => subjectIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

        var subjects = subjectIds
            .Select(sid => new PublicClassSubjectDto(sid, subjectMap.GetValueOrDefault(sid, "Unknown")))
            .ToList();

        // 4. Load only approved, ready, published demo videos without exposing private keys or storage URLs
        var demoVideos = await db.PublicDemos()
            .Where(v => v.ClassOfferingId == classId)
            .OrderBy(v => v.CreatedAtUtc)
            .Select(v => new PublicDemoVideoDto(
                v.Id,
                v.Title,
                v.Description,
                v.DurationSeconds
            ))
            .ToListAsync(ct);

        var response = new PublicClassOfferingDetailResponse(
            record.Id,
            record.Title,
            record.Description,
            record.Grade,
            record.Medium,
            record.Teacher,
            subjects,
            demoVideos,
            demoVideos.Count > 0,
            record.CreatedAtUtc,
            record.UpdatedAtUtc
        );

        return Results.Ok(response);
    }

    public async Task<IResult> GetPublicClassBatchesAsync(Guid classId, CancellationToken ct)
    {
        // 1. Verify class visibility with exact shared rules:
        // Must be Published and belong to an Approved teacher profile whose application user is Active and not Suspended
        var classVisible = await (from co in db.ClassOfferings.AsNoTracking()
                                  join tp in db.TeacherProfiles.AsNoTracking() on co.TeacherProfileId equals tp.Id
                                  join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                                  where co.Id == classId
                                     && co.Status == ClassStatus.Published
                                     && tp.VerificationStatus == VerificationStatus.Approved
                                     && tp.IsPublished
                                     && u.IsActive
                                     && u.SuspendedAtUtc == null
                                  select co.Id)
                                  .AnyAsync(ct);

        if (!classVisible)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Class offering not found.");
        }

        // 2. Fetch eligible batches: exclude Draft, Cancelled, and Completed (only Scheduled and Ongoing are open for booking)
        var batches = await db.ClassBatches
            .AsNoTracking()
            .Where(b => b.ClassOfferingId == classId
                     && (b.Status == BatchStatus.Scheduled || b.Status == BatchStatus.Ongoing))
            .OrderBy(b => b.StartsOn)
            .ThenBy(b => b.CreatedAtUtc)
            .ThenBy(b => b.Id)
            .Select(b => new
            {
                b.Id,
                b.ClassOfferingId,
                b.BatchName,
                Status = b.Status.ToString(),
                b.Capacity,
                b.StartsOn,
                b.EndsOn,
                Schedules = b.BatchSchedules
                    .OrderBy(s => s.DayOfWeek)
                    .ThenBy(s => s.StartTime)
                    .Select(s => new PublicBatchScheduleDto(
                        s.Id,
                        s.DayOfWeek.ToString(),
                        s.StartTime,
                        s.EndTime,
                        s.TimeZoneId,
                        s.EffectiveFrom,
                        s.EffectiveTo
                    ))
                    .ToList()
            })
            .ToListAsync(ct);

        if (batches.Count == 0)
        {
            return Results.Ok(Array.Empty<PublicClassBatchResponse>());
        }

        var batchIds = batches.Select(b => b.Id).ToList();

        // 3. Single captured UTC instant for reservation expiry check
        var now = clock.UtcNow;

        // 4. Query capacity-consuming enrollments (Active status only)
        var activeEnrollments = await db.Enrollments
            .AsNoTracking()
            .Where(e => batchIds.Contains(e.BatchId) && e.Status == EnrollmentStatus.Active)
            .Select(e => new { e.BatchId, e.StudentId, e.OrderId })
            .ToListAsync(ct);

        // 5. Query capacity-consuming reservations: Confirmed, or Pending with ExpiresAtUtc > now
        var unexpiredReservations = await db.BatchSeatReservations
            .AsNoTracking()
            .Where(r => batchIds.Contains(r.BatchId)
                     && (r.Status == SeatReservationStatus.Confirmed || (r.Status == SeatReservationStatus.Pending && r.ExpiresAtUtc > now)))
            .Select(r => new { r.BatchId, r.StudentId, r.OrderId, r.Status })
            .ToListAsync(ct);

        var enrollmentsByBatch = activeEnrollments
            .GroupBy(e => e.BatchId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var reservationsByBatch = unexpiredReservations
            .GroupBy(r => r.BatchId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var results = new List<PublicClassBatchResponse>(batches.Count);

        foreach (var b in batches)
        {
            var batchEnrollments = enrollmentsByBatch.GetValueOrDefault(b.Id) ?? [];
            var batchReservations = reservationsByBatch.GetValueOrDefault(b.Id) ?? [];

            var enrolledStudentIds = batchEnrollments.Select(e => e.StudentId).ToHashSet();
            var enrolledOrderIds = batchEnrollments.Where(e => e.OrderId.HasValue).Select(e => e.OrderId!.Value).ToHashSet();

            int occupiedSeats = enrolledStudentIds.Count;

            // Deduplicate: avoid double-counting confirmed or pending reservations if the student or order is already actively enrolled
            var uniqueReservedStudentIds = new HashSet<Guid>();
            foreach (var r in batchReservations)
            {
                bool alreadyEnrolled = enrolledStudentIds.Contains(r.StudentId)
                                    || (r.OrderId.HasValue && enrolledOrderIds.Contains(r.OrderId.Value));

                if (!alreadyEnrolled)
                {
                    uniqueReservedStudentIds.Add(r.StudentId);
                }
            }

            int reservedSeats = uniqueReservedStudentIds.Count;
            // Never expose negative availability: clamp at 0
            int availableSeats = Math.Max(0, b.Capacity - occupiedSeats - reservedSeats);

            results.Add(new PublicClassBatchResponse(
                b.Id,
                b.ClassOfferingId,
                b.BatchName,
                b.Status,
                b.Capacity,
                occupiedSeats,
                reservedSeats,
                availableSeats,
                b.StartsOn,
                b.EndsOn,
                b.Schedules
            ));
        }

        return Results.Ok(results);
    }

    public async Task<IResult> GetPublicBatchByIdAsync(Guid batchId, CancellationToken ct)
    {
        // 1. Query batch with class & teacher visibility rules:
        // Batch status must be Scheduled or Ongoing
        // Class status must be Published
        // Teacher profile must be Approved
        // User must be Active and not Suspended
        var batch = await (from b in db.ClassBatches.AsNoTracking()
                           join co in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals co.Id
                           join tp in db.TeacherProfiles.AsNoTracking() on co.TeacherProfileId equals tp.Id
                           join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                           where b.Id == batchId
                              && (b.Status == BatchStatus.Scheduled || b.Status == BatchStatus.Ongoing)
                              && co.Status == ClassStatus.Published
                              && tp.VerificationStatus == VerificationStatus.Approved
                              && tp.IsPublished
                              && u.IsActive
                              && u.SuspendedAtUtc == null
                           select new
                           {
                               b.Id,
                               b.ClassOfferingId,
                               b.BatchName,
                               Status = b.Status.ToString(),
                               b.Capacity,
                               b.StartsOn,
                               b.EndsOn,
                               co.ProposedHourlyRate,
                               Schedules = b.BatchSchedules
                                   .OrderBy(s => s.DayOfWeek)
                                   .ThenBy(s => s.StartTime)
                                   .Select(s => new
                                   {
                                       s.Id,
                                       s.DayOfWeek,
                                       s.StartTime,
                                       s.EndTime,
                                       s.TimeZoneId,
                                       s.EffectiveFrom,
                                       s.EffectiveTo
                                   })
                                   .ToList()
                           })
                           .FirstOrDefaultAsync(ct);

        // 2. Uniform 404 for nonexistent, Draft, Cancelled, Completed, or hidden batches
        if (batch is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Batch not found.");
        }

        // 3. Single captured UTC instant for deterministic evaluation
        var now = clock.UtcNow;

        // 4. Query capacity-consuming enrollments
        var activeEnrollments = await db.Enrollments
            .AsNoTracking()
            .Where(e => e.BatchId == batchId && e.Status == EnrollmentStatus.Active)
            .Select(e => new { e.StudentId, e.OrderId })
            .ToListAsync(ct);

        // 5. Query capacity-consuming reservations
        var unexpiredReservations = await db.BatchSeatReservations
            .AsNoTracking()
            .Where(r => r.BatchId == batchId
                     && (r.Status == SeatReservationStatus.Confirmed || (r.Status == SeatReservationStatus.Pending && r.ExpiresAtUtc > now)))
            .Select(r => new { r.StudentId, r.OrderId, r.Status })
            .ToListAsync(ct);

        var enrolledStudentIds = activeEnrollments.Select(e => e.StudentId).ToHashSet();
        var enrolledOrderIds = activeEnrollments.Where(e => e.OrderId.HasValue).Select(e => e.OrderId!.Value).ToHashSet();

        int occupiedSeats = enrolledStudentIds.Count;

        var uniqueReservedStudentIds = new HashSet<Guid>();
        foreach (var r in unexpiredReservations)
        {
            bool alreadyEnrolled = enrolledStudentIds.Contains(r.StudentId)
                                || (r.OrderId.HasValue && enrolledOrderIds.Contains(r.OrderId.Value));

            if (!alreadyEnrolled)
            {
                uniqueReservedStudentIds.Add(r.StudentId);
            }
        }

        int reservedSeats = uniqueReservedStudentIds.Count;
        int availableSeats = Math.Max(0, batch.Capacity - occupiedSeats - reservedSeats);

        // 6. Calculate scheduled occurrences and billable hours across intersecting batch & schedule effective dates
        int totalOccurrences = 0;
        decimal totalBillableHours = 0m;

        var scheduleResponses = new List<PublicBatchScheduleDto>(batch.Schedules.Count);
        var sessionDates = new List<PublicBatchSessionDateDto>();

        foreach (var s in batch.Schedules)
        {
            scheduleResponses.Add(new PublicBatchScheduleDto(
                s.Id,
                s.DayOfWeek.ToString(),
                s.StartTime,
                s.EndTime,
                s.TimeZoneId,
                s.EffectiveFrom,
                s.EffectiveTo
            ));

            var effectiveFrom = s.EffectiveFrom > batch.StartsOn ? s.EffectiveFrom : batch.StartsOn;
            var effectiveTo = (s.EffectiveTo.HasValue && s.EffectiveTo.Value < batch.EndsOn)
                ? s.EffectiveTo.Value
                : batch.EndsOn;

            if (effectiveFrom > effectiveTo)
                continue;

            var durationHours = (decimal)(s.EndTime - s.StartTime).TotalHours;
            if (durationHours <= 0)
                continue;

            int occurrences = 0;
            for (var d = effectiveFrom; d <= effectiveTo; d = d.AddDays(1))
            {
                if (d.DayOfWeek == s.DayOfWeek)
                {
                    occurrences++;
                    sessionDates.Add(new PublicBatchSessionDateDto(d, s.StartTime, s.EndTime, s.TimeZoneId));
                }
            }

            totalOccurrences += occurrences;
            totalBillableHours += occurrences * durationHours;
        }

        // 7. Select authoritative active platform pricing policy
        var activePolicy = await db.PricingPolicies
            .AsNoTracking()
            .Where(p => p.IsActive
                     && p.EffectiveFromUtc <= now
                     && (p.EffectiveToUtc == null || p.EffectiveToUtc > now))
            .OrderByDescending(p => p.EffectiveFromUtc)
            .FirstOrDefaultAsync(ct);

        BatchPricingBreakdownDto pricingBreakdown;

        if (activePolicy is null)
        {
            pricingBreakdown = new BatchPricingBreakdownDto(
                IsAvailable: false,
                Currency: null,
                HourlyRate: null,
                BillableHours: totalBillableHours,
                TotalSessions: totalOccurrences,
                CalculatedFee: null,
                PeriodStartsOn: batch.StartsOn,
                PeriodEndsOn: batch.EndsOn,
                UnavailabilityReason: "No active platform pricing policy is currently configured."
            );
        }
        else
        {
            decimal hourlyRate = batch.ProposedHourlyRate ?? activePolicy.HourlyRate;
            decimal fee = Math.Round(hourlyRate * totalBillableHours, 2, MidpointRounding.AwayFromZero);

            pricingBreakdown = new BatchPricingBreakdownDto(
                IsAvailable: true,
                Currency: "LKR",
                HourlyRate: hourlyRate,
                BillableHours: totalBillableHours,
                TotalSessions: totalOccurrences,
                CalculatedFee: fee,
                PeriodStartsOn: batch.StartsOn,
                PeriodEndsOn: batch.EndsOn,
                UnavailabilityReason: null
            );
        }

        var response = new PublicBatchDetailResponse(
            batch.Id,
            batch.ClassOfferingId,
            batch.BatchName,
            batch.Status,
            batch.Capacity,
            occupiedSeats,
            reservedSeats,
            availableSeats,
            batch.StartsOn,
            batch.EndsOn,
            scheduleResponses,
            pricingBreakdown,
            sessionDates.OrderBy(s => s.Date).ThenBy(s => s.StartTime).ToArray()
        );

        return Results.Ok(response);
    }

    public async Task<IResult> GetMyEnrollmentsAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? status,
        CancellationToken ct)
    {
        // 1. Authenticate user identifier from claims
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        // 2. Active user / suspension checks
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.IsActive || user.SuspendedAtUtc.HasValue)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Forbidden",
                detail: "User account is inactive or suspended.");
        }

        // 3. Resolve StudentProfile to get actual StudentId foreign key
        var studentProfile = await db.StudentProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (studentProfile is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Student profile not found.");
        }

        // 4. Validate pagination parameters
        var pageNumber = page.GetValueOrDefault(1);
        if (pageNumber < 1)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Page number must be greater than or equal to 1.");
        }

        var pageSizeNumber = pageSize.GetValueOrDefault(20);
        if (pageSizeNumber is < 1 or > 100)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Page size must be between 1 and 100.");
        }

        // 5. Validate optional status filter
        EnrollmentStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (Enum.TryParse<EnrollmentStatus>(status.Trim(), true, out var parsedStatus))
            {
                statusFilter = parsedStatus;
            }
            else
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Invalid enrollment status filter. Allowed values: Pending, Active, Completed, Cancelled, Refunded.");
            }
        }

        // 6. Base query: join to batches, classes, and teachers.
        // Private history is preserved: student's enrollments remain visible even if classes/batches are archived, cancelled, or completed.
        var query = from e in db.Enrollments.AsNoTracking()
                    join b in db.ClassBatches.AsNoTracking() on e.BatchId equals b.Id
                    join co in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals co.Id
                    join tp in db.TeacherProfiles.AsNoTracking() on co.TeacherProfileId equals tp.Id
                    join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                    join ord in db.Orders.AsNoTracking() on e.OrderId equals ord.Id into ords
                    from o in ords.DefaultIfEmpty()
                    where e.StudentId == studentProfile.Id
                    select new
                    {
                        Enrollment = e,
                        Batch = b,
                        ClassOffering = co,
                        TeacherProfile = tp,
                        TeacherUser = u,
                        Order = o
                    };

        if (statusFilter.HasValue)
        {
            query = query.Where(x => x.Enrollment.Status == statusFilter.Value);
        }

        var totalCount = await query.CountAsync(ct);
        var totalPages = (int)Math.Ceiling((double)totalCount / pageSizeNumber);

        var now = clock.UtcNow;

        var records = await query
            .OrderByDescending(x => x.Enrollment.EnrolledAtUtc)
            .ThenBy(x => x.Enrollment.Id)
            .Skip((pageNumber - 1) * pageSizeNumber)
            .Take(pageSizeNumber)
            .Select(x => new
            {
                x.Enrollment.Id,
                Status = x.Enrollment.Status.ToString(),
                RawStatus = x.Enrollment.Status,
                x.Enrollment.EnrolledAtUtc,
                x.Enrollment.AccessStartsAtUtc,
                x.Enrollment.AccessEndsAtUtc,
                BatchStatus = x.Batch.Status,
                HasOrderId = x.Enrollment.OrderId.HasValue,
                OrderStatus = x.Order != null ? (OrderStatus?)x.Order.Status : null,
                Class = new StudentClassSummaryDto(
                    x.ClassOffering.Id,
                    x.ClassOffering.Title,
                    x.ClassOffering.Grade,
                    x.ClassOffering.Medium,
                    x.ClassOffering.Status.ToString()
                ),
                Batch = new
                {
                    x.Batch.Id,
                    x.Batch.BatchName,
                    Status = x.Batch.Status.ToString(),
                    x.Batch.Capacity,
                    x.Batch.StartsOn,
                    x.Batch.EndsOn,
                    Schedules = x.Batch.BatchSchedules
                        .OrderBy(s => s.DayOfWeek)
                        .ThenBy(s => s.StartTime)
                        .Select(s => new PublicBatchScheduleDto(
                            s.Id,
                            s.DayOfWeek.ToString(),
                            s.StartTime,
                            s.EndTime,
                            s.TimeZoneId,
                            s.EffectiveFrom,
                            s.EffectiveTo
                        ))
                        .ToList()
                },
                Teacher = new PublicTeacherDto(
                    x.TeacherProfile.Id,
                    x.TeacherUser.FullName,
                    x.TeacherProfile.Headline,
                    x.TeacherProfile.Bio
                )
            })
            .ToListAsync(ct);

        var items = records.Select(r =>
        {
            // Derive access eligibility using shared entitlement rule:
            // Active enrollment status, within access time window, batch is not cancelled,
            // and if tied to an Order, that order must be confirmed Paid.
            bool isAccessActive = CalculateIsAccessActive(
                r.RawStatus,
                now,
                r.AccessStartsAtUtc,
                r.AccessEndsAtUtc,
                r.BatchStatus,
                r.HasOrderId,
                r.OrderStatus
            );

            var batchDto = new StudentBatchSummaryDto(
                r.Batch.Id,
                r.Batch.BatchName,
                r.Batch.Status,
                r.Batch.Capacity,
                r.Batch.StartsOn,
                r.Batch.EndsOn,
                r.Batch.Schedules
            );

            return new StudentEnrollmentResponse(
                r.Id,
                r.Status,
                r.EnrolledAtUtc,
                r.AccessStartsAtUtc,
                r.AccessEndsAtUtc,
                isAccessActive,
                r.Class,
                batchDto,
                r.Teacher
            );
        }).ToList();

        var result = new PagedResult<StudentEnrollmentResponse>(
            items,
            pageNumber,
            pageSizeNumber,
            totalCount,
            totalPages
        );

        return Results.Ok(result);
    }

    public async Task<IResult> GetBatchStudentsAsync(
        Guid batchId,
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? status,
        CancellationToken ct)
    {
        // 1. Authenticate user identifier from claims
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        // 2. Active user / suspension checks
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.IsActive || user.SuspendedAtUtc.HasValue)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Forbidden",
                detail: "User account is inactive or suspended.");
        }

        // 3. Resolve TeacherProfile for the authenticated user
        var teacherProfile = await db.TeacherProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(tp => tp.UserId == userId, ct);

        if (teacherProfile is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Teacher profile not found.");
        }

        // 4. Resolve batch and verify ownership through batch -> class -> teacherProfileId
        // Uniform 404 for nonexistent or another teacher's batch
        var batchInfo = await (from b in db.ClassBatches.AsNoTracking()
                               join co in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals co.Id
                               where b.Id == batchId
                               select new
                               {
                                   Batch = b,
                                   co.TeacherProfileId
                               }).FirstOrDefaultAsync(ct);

        if (batchInfo is null || batchInfo.TeacherProfileId != teacherProfile.Id)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Batch not found.");
        }

        // 5. Validate pagination parameters
        var pageNumber = page.GetValueOrDefault(1);
        if (pageNumber < 1)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Page number must be greater than or equal to 1.");
        }

        var pageSizeNumber = pageSize.GetValueOrDefault(20);
        if (pageSizeNumber is < 1 or > 100)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Page size must be between 1 and 100.");
        }

        // 6. Validate optional status filter
        EnrollmentStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (Enum.TryParse<EnrollmentStatus>(status.Trim(), true, out var parsedStatus))
            {
                statusFilter = parsedStatus;
            }
            else
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Invalid enrollment status filter. Allowed values: Pending, Active, Completed, Cancelled, Refunded.");
            }
        }

        // 7. Base query: join Enrollment -> StudentProfile -> User (for safe display name)
        // Respect student data privacy: never select email, phone, DOB, guardian, payment/order details
        var query = from e in db.Enrollments.AsNoTracking()
                    join sp in db.StudentProfiles.AsNoTracking() on e.StudentId equals sp.Id
                    join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
                    join ord in db.Orders.AsNoTracking() on e.OrderId equals ord.Id into ords
                    from o in ords.DefaultIfEmpty()
                    where e.BatchId == batchId
                    select new
                    {
                        Enrollment = e,
                        StudentProfile = sp,
                        User = u,
                        Order = o
                    };

        if (statusFilter.HasValue)
        {
            query = query.Where(x => x.Enrollment.Status == statusFilter.Value);
        }

        var totalCount = await query.CountAsync(ct);
        var totalPages = (int)Math.Ceiling((double)totalCount / pageSizeNumber);

        var now = clock.UtcNow;

        var records = await query
            .OrderByDescending(x => x.Enrollment.EnrolledAtUtc)
            .ThenBy(x => x.Enrollment.Id)
            .Skip((pageNumber - 1) * pageSizeNumber)
            .Take(pageSizeNumber)
            .Select(x => new
            {
                EnrollmentId = x.Enrollment.Id,
                StudentId = x.StudentProfile.Id,
                DisplayName = x.User.FullName,
                Status = x.Enrollment.Status.ToString(),
                RawStatus = x.Enrollment.Status,
                x.Enrollment.EnrolledAtUtc,
                x.Enrollment.AccessStartsAtUtc,
                x.Enrollment.AccessEndsAtUtc,
                HasOrderId = x.Enrollment.OrderId.HasValue,
                OrderStatus = x.Order != null ? (OrderStatus?)x.Order.Status : null
            })
            .ToListAsync(ct);

        var items = records.Select(r => new TeacherBatchStudentDto(
            r.EnrollmentId,
            r.StudentId,
            r.DisplayName,
            r.Status,
            r.EnrolledAtUtc,
            r.AccessStartsAtUtc,
            r.AccessEndsAtUtc,
            CalculateIsAccessActive(
                r.RawStatus,
                now,
                r.AccessStartsAtUtc,
                r.AccessEndsAtUtc,
                batchInfo.Batch.Status,
                r.HasOrderId,
                r.OrderStatus)
        )).ToList();

        var result = new PagedResult<TeacherBatchStudentDto>(
            items,
            pageNumber,
            pageSizeNumber,
            totalCount,
            totalPages
        );

        return Results.Ok(result);
    }

    internal static bool CalculateIsAccessActive(
        EnrollmentStatus enrollmentStatus,
        DateTimeOffset now,
        DateTimeOffset accessStartsAt,
        DateTimeOffset? accessEndsAt,
        BatchStatus batchStatus,
        bool hasOrderId,
        OrderStatus? orderStatus)
    {
        // 1. Enrollment status must be Active
        if (enrollmentStatus != EnrollmentStatus.Active)
        {
            return false;
        }

        // 2. Access time window
        if (now < accessStartsAt)
        {
            return false;
        }

        if (accessEndsAt.HasValue && now > accessEndsAt.Value)
        {
            return false;
        }

        // 3. Batch must not be Cancelled
        if (batchStatus == BatchStatus.Cancelled)
        {
            return false;
        }

        // 4. Paid Entitlement: Must have an associated Order, and that Order must be confirmed Paid.
        // Active enrollment without OrderId does not represent approved entitlement; fail closed.
        if (!hasOrderId || orderStatus != OrderStatus.Paid)
        {
            return false;
        }

        return true;
    }

    private static bool IsValidTimeZone(string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            return false;

        if (string.Equals(timeZoneId, "Asia/Colombo", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(timeZoneId, "UTC", StringComparison.OrdinalIgnoreCase))
            return true;

        if (TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _))
            return true;

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var winId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(winId, out _))
            return true;

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZoneId, out var ianaId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(ianaId, out _))
            return true;

        return false;
    }

    private static TimeZoneInfo GetTimeZone(string timeZoneId)
    {
        if (string.Equals(timeZoneId, "UTC", StringComparison.OrdinalIgnoreCase))
            return TimeZoneInfo.Utc;

        if (TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var tz))
            return tz;

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var winId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(winId, out var tzWin))
            return tzWin;

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZoneId, out var ianaId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(ianaId, out var tzIana))
            return tzIana;

        if (string.Equals(timeZoneId, "Asia/Colombo", StringComparison.OrdinalIgnoreCase))
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById("Sri Lanka Standard Time", out var slTz))
                return slTz;
            if (TimeZoneInfo.TryFindSystemTimeZoneById("India Standard Time", out var indTz))
                return indTz;
        }

        return TimeZoneInfo.Utc;
    }

    private static bool SchedulesConflict(
        DayOfWeek dayA, TimeOnly startA, TimeOnly endA, string tzIdA, DateOnly fromA, DateOnly toA,
        DayOfWeek dayB, TimeOnly startB, TimeOnly endB, string tzIdB, DateOnly fromB, DateOnly toB)
    {
        var maxFrom = fromA > fromB ? fromA : fromB;
        var minTo = toA < toB ? toA : toB;
        if (maxFrom > minTo)
            return false;

        var tzA = GetTimeZone(tzIdA);
        var tzB = GetTimeZone(tzIdB);

        for (var d = maxFrom; d <= minTo; d = d.AddDays(1))
        {
            if (d.DayOfWeek != dayA)
                continue;

            var dtStartA = d.ToDateTime(startA);
            var dtEndA = d.ToDateTime(endA);

            var utcStartA = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(dtStartA, DateTimeKind.Unspecified), tzA);
            var utcEndA = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(dtEndA, DateTimeKind.Unspecified), tzA);

            var localStartInB = TimeZoneInfo.ConvertTimeFromUtc(utcStartA, tzB);
            var localEndInB = TimeZoneInfo.ConvertTimeFromUtc(utcEndA, tzB);

            var candDate1 = DateOnly.FromDateTime(localStartInB);
            var candDate2 = DateOnly.FromDateTime(localEndInB);

            var candidateDates = candDate1 == candDate2 ? new[] { candDate1 } : new[] { candDate1, candDate2 };

            foreach (var candDate in candidateDates)
            {
                if (candDate >= fromB && candDate <= toB && candDate.DayOfWeek == dayB)
                {
                    var dtStartB = candDate.ToDateTime(startB);
                    var dtEndB = candDate.ToDateTime(endB);

                    var utcStartB = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(dtStartB, DateTimeKind.Unspecified), tzB);
                    var utcEndB = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(dtEndB, DateTimeKind.Unspecified), tzB);

                    if (utcStartA < utcEndB && utcStartB < utcEndA)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    public async Task<IResult> RescheduleClassBatchAsync(
        Guid batchId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken ct)
    {
        // 1. Authenticate user identifier from claims
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        // 2. Active user / suspension checks
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.IsActive || user.SuspendedAtUtc.HasValue)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Forbidden",
                detail: "User account is inactive or suspended.");
        }

        // 3. Resolve TeacherProfile for the authenticated user
        var teacherProfile = await db.TeacherProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(tp => tp.UserId == userId, ct);

        if (teacherProfile is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Teacher profile not found.");
        }

        // 4. Resolve batch and verify ownership through batch -> class -> teacherProfileId
        // Uniform 404 for nonexistent or another teacher's batch
        var batch = await db.ClassBatches
            .Include(b => b.BatchSchedules)
            .Include(b => b.ClassOffering)
            .FirstOrDefaultAsync(b => b.Id == batchId, ct);

        if (batch is null || batch.ClassOffering.TeacherProfileId != teacherProfile.Id)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Batch not found.");
        }

        // 5. Lifecycle rules validation
        if (batch.ClassOffering.Status == ClassStatus.Archived)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Conflict",
                detail: "Cannot reschedule a batch of an archived class.");
        }

        if (batch.Status == BatchStatus.Completed || batch.Status == BatchStatus.Cancelled)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Conflict",
                detail: $"Cannot reschedule a batch with status '{batch.Status}'.");
        }

        // 6. Parse JSON body
        JsonDocument doc;
        try
        {
            doc = await JsonDocument.ParseAsync(httpContext.Request.Body, cancellationToken: ct);
        }
        catch (JsonException)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Invalid JSON payload.");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Expected a JSON object.");
            }

            var properties = root.EnumerateObject().ToList();
            if (properties.Count == 0)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Reschedule request body cannot be empty.");
            }

            // Check for unknown or forbidden properties
            var allowedProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "reason", "startsOn", "endsOn", "schedules"
            };

            foreach (var prop in properties)
            {
                if (!allowedProperties.Contains(prop.Name))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: $"Property '{prop.Name}' is not allowed in reschedule request. Client cannot modify batch name, capacity, ownership, identifiers, prices, seat counts, or status.");
                }

                if (prop.Value.ValueKind == JsonValueKind.Null)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: $"Field '{prop.Name}' cannot be explicitly set to null.");
                }
            }

            // Reason is required
            if (!root.TryGetProperty("reason", out var reasonProp))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Reason is required for batch rescheduling.");
            }

            var reason = reasonProp.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(reason))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Reason cannot be empty.");
            }

            if (reason.Length > 500)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Reason cannot exceed 500 characters.");
            }

            bool hasStartsOn = root.TryGetProperty("startsOn", out var startsOnProp);
            bool hasEndsOn = root.TryGetProperty("endsOn", out var endsOnProp);
            bool hasSchedules = root.TryGetProperty("schedules", out var schedulesProp);

            if (!hasStartsOn && !hasEndsOn && !hasSchedules)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Reschedule request must specify at least one change: 'startsOn', 'endsOn', or 'schedules'.");
            }

            DateOnly? newStartsOn = null;
            DateOnly? newEndsOn = null;

            if (hasStartsOn)
            {
                if (!startsOnProp.TryGetDateTime(out var dtStarts))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "Invalid startsOn date format.");
                }
                newStartsOn = DateOnly.FromDateTime(dtStarts);
            }

            if (hasEndsOn)
            {
                if (!endsOnProp.TryGetDateTime(out var dtEnds))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "Invalid endsOn date format.");
                }
                newEndsOn = DateOnly.FromDateTime(dtEnds);
            }

            var resultingStartsOn = newStartsOn ?? batch.StartsOn;
            var resultingEndsOn = newEndsOn ?? batch.EndsOn;

            if (resultingEndsOn < resultingStartsOn)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: "Batch startsOn date must be on or before endsOn date.");
            }

            List<NormalizedSchedule>? newSchedules = null;

            if (hasSchedules)
            {
                if (schedulesProp.ValueKind != JsonValueKind.Array || schedulesProp.GetArrayLength() == 0)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Bad Request",
                        detail: "At least one schedule is required when schedules are provided.");
                }

                newSchedules = new List<NormalizedSchedule>();
                int idx = 0;
                foreach (var sElem in schedulesProp.EnumerateArray())
                {
                    if (sElem.ValueKind != JsonValueKind.Object)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] must be a JSON object.");
                    }

                    var allowedScheduleProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        "dayOfWeek", "startTime", "endTime", "timeZoneId", "effectiveFrom", "effectiveTo"
                    };

                    foreach (var sp in sElem.EnumerateObject())
                    {
                        if (!allowedScheduleProps.Contains(sp.Name))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Unknown property '{sp.Name}' in schedule[{idx}].");
                        }

                        if (sp.Value.ValueKind == JsonValueKind.Null)
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Field '{sp.Name}' in schedule[{idx}] cannot be explicitly set to null.");
                        }
                    }

                    if (!sElem.TryGetProperty("dayOfWeek", out var dowProp))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] is missing dayOfWeek.");
                    }

                    DayOfWeek dayOfWeek;
                    if (dowProp.ValueKind == JsonValueKind.String)
                    {
                        if (!Enum.TryParse<DayOfWeek>(dowProp.GetString(), true, out dayOfWeek))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Schedule[{idx}] has an invalid dayOfWeek '{dowProp.GetString()}'.");
                        }
                    }
                    else if (dowProp.ValueKind == JsonValueKind.Number && dowProp.TryGetInt32(out var dowInt) && Enum.IsDefined(typeof(DayOfWeek), dowInt))
                    {
                        dayOfWeek = (DayOfWeek)dowInt;
                    }
                    else
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] has an invalid dayOfWeek.");
                    }

                    if (!sElem.TryGetProperty("startTime", out var stProp) || !TimeOnly.TryParse(stProp.GetString(), out var startTime))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] has an invalid or missing startTime.");
                    }

                    if (!sElem.TryGetProperty("endTime", out var etProp) || !TimeOnly.TryParse(etProp.GetString(), out var endTime))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] has an invalid or missing endTime.");
                    }

                    if (startTime >= endTime)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] startTime ({startTime}) must be earlier than endTime ({endTime}).");
                    }

                    string timeZoneId = "Asia/Colombo";
                    if (sElem.TryGetProperty("timeZoneId", out var tzProp) && tzProp.ValueKind == JsonValueKind.String)
                    {
                        var tzStr = tzProp.GetString();
                        if (!string.IsNullOrWhiteSpace(tzStr))
                            timeZoneId = tzStr.Trim();
                    }

                    if (timeZoneId.Length > 50 || !IsValidTimeZone(timeZoneId))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] has an invalid timezone '{timeZoneId}'.");
                    }

                    DateOnly effFrom = resultingStartsOn;
                    if (sElem.TryGetProperty("effectiveFrom", out var efProp) && efProp.ValueKind == JsonValueKind.String)
                    {
                        if (!DateOnly.TryParse(efProp.GetString(), out effFrom))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Schedule[{idx}] has an invalid effectiveFrom date.");
                        }
                    }

                    DateOnly effTo = resultingEndsOn;
                    if (sElem.TryGetProperty("effectiveTo", out var etoProp) && etoProp.ValueKind == JsonValueKind.String)
                    {
                        if (!DateOnly.TryParse(etoProp.GetString(), out effTo))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Schedule[{idx}] has an invalid effectiveTo date.");
                        }
                    }

                    if (effTo < effFrom)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] effectiveFrom ({effFrom}) must be on or before effectiveTo ({effTo}).");
                    }

                    if (effFrom < resultingStartsOn || effFrom > resultingEndsOn || effTo < resultingStartsOn || effTo > resultingEndsOn)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Schedule[{idx}] effective dates ({effFrom} to {effTo}) must fit within the batch date range ({resultingStartsOn} to {resultingEndsOn}).");
                    }

                    newSchedules.Add(new NormalizedSchedule(dayOfWeek, startTime, endTime, timeZoneId, effFrom, effTo));
                    idx++;
                }

                // Check intra-batch overlap for new schedules
                for (int i = 0; i < newSchedules.Count; i++)
                {
                    for (int j = i + 1; j < newSchedules.Count; j++)
                    {
                        var a = newSchedules[i];
                        var b = newSchedules[j];
                        if (SchedulesConflict(a.DayOfWeek, a.StartTime, a.EndTime, a.TimeZoneId, a.EffectiveFrom, a.EffectiveTo,
                                              b.DayOfWeek, b.StartTime, b.EndTime, b.TimeZoneId, b.EffectiveFrom, b.EffectiveTo))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status400BadRequest,
                                title: "Bad Request",
                                detail: $"Overlapping schedules detected within the batch for {a.DayOfWeek}.");
                        }
                    }
                }
            }
            else if (newStartsOn.HasValue || newEndsOn.HasValue)
            {
                // Dates changed but schedules omitted: verify existing schedules fit within the new date range
                foreach (var es in batch.BatchSchedules)
                {
                    var esEffTo = es.EffectiveTo ?? resultingEndsOn;
                    if (es.EffectiveFrom < resultingStartsOn || es.EffectiveFrom > resultingEndsOn ||
                        esEffTo < resultingStartsOn || esEffTo > resultingEndsOn)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Bad Request",
                            detail: $"Existing schedule effective dates ({es.EffectiveFrom} to {esEffTo}) must fit within the new batch date range ({resultingStartsOn} to {resultingEndsOn}). Please provide updated schedules.");
                    }
                }
            }

            // Cross-batch conflict detection (Exclude current batch!)
            var schedulesToCheck = newSchedules ?? batch.BatchSchedules.Select(s => new NormalizedSchedule(
                s.DayOfWeek, s.StartTime, s.EndTime, s.TimeZoneId, s.EffectiveFrom, s.EffectiveTo ?? resultingEndsOn
            )).ToList();

            var otherBatches = await db.ClassBatches
                .Include(b => b.BatchSchedules)
                .Include(b => b.ClassOffering)
                .Where(b => b.ClassOffering.TeacherProfileId == teacherProfile.Id
                         && b.Id != batch.Id
                         && b.Status != BatchStatus.Cancelled
                         && b.Status != BatchStatus.Completed)
                .ToListAsync(ct);

            foreach (var ob in otherBatches)
            {
                foreach (var obs in ob.BatchSchedules)
                {
                    var obFrom = obs.EffectiveFrom;
                    var obTo = obs.EffectiveTo ?? ob.EndsOn;

                    foreach (var s in schedulesToCheck)
                    {
                        if (SchedulesConflict(s.DayOfWeek, s.StartTime, s.EndTime, s.TimeZoneId, s.EffectiveFrom, s.EffectiveTo,
                                              obs.DayOfWeek, obs.StartTime, obs.EndTime, obs.TimeZoneId, obFrom, obTo))
                        {
                            return Results.Problem(
                                statusCode: StatusCodes.Status409Conflict,
                                title: "Conflict",
                                detail: $"Teacher has a scheduling conflict on {s.DayOfWeek} between {s.StartTime} and {s.EndTime} with batch '{ob.BatchName}'.");
                        }
                    }
                }
            }

            // Previous and new teaching hours calculation
            var previousSchedules = batch.BatchSchedules.Select(s => (
                s.DayOfWeek,
                s.StartTime,
                s.EndTime,
                s.EffectiveFrom,
                EffectiveTo: (DateOnly?)s.EffectiveTo
            )).ToList();

            var previousTeachingHours = CalculateTotalTeachingHours(batch.StartsOn, batch.EndsOn, previousSchedules);

            var proposedSchedulesTuples = schedulesToCheck.Select(s => (
                s.DayOfWeek,
                s.StartTime,
                s.EndTime,
                s.EffectiveFrom,
                EffectiveTo: (DateOnly?)s.EffectiveTo
            )).ToList();

            var newTeachingHours = CalculateTotalTeachingHours(resultingStartsOn, resultingEndsOn, proposedSchedulesTuples);
            var hoursDelta = newTeachingHours - previousTeachingHours;
            var financialReconciliationStatus = hoursDelta == 0m
                ? "NoFinancialImpact"
                : "PolicyUnresolvedPendingAdminReview";

            // Idempotency check: safe identical retries return existing rescheduled state without duplicate side-effects
            bool isDatesIdentical = resultingStartsOn == batch.StartsOn && resultingEndsOn == batch.EndsOn;
            bool isSchedulesIdentical = false;

            if (newSchedules is null)
            {
                isSchedulesIdentical = true;
            }
            else if (newSchedules.Count == batch.BatchSchedules.Count)
            {
                var currentSchedules = batch.BatchSchedules
                    .Select(s => (s.DayOfWeek, s.StartTime, s.EndTime, s.TimeZoneId, s.EffectiveFrom, s.EffectiveTo ?? batch.EndsOn))
                    .OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime).ToList();

                var proposedOrdered = newSchedules
                    .Select(s => (s.DayOfWeek, s.StartTime, s.EndTime, s.TimeZoneId, s.EffectiveFrom, s.EffectiveTo))
                    .OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime).ToList();

                isSchedulesIdentical = currentSchedules.SequenceEqual(proposedOrdered);
            }

            if (isDatesIdentical && isSchedulesIdentical)
            {
                var existingSchedResponses = batch.BatchSchedules.Select(s => new RescheduledBatchScheduleDto(
                    s.Id,
                    s.DayOfWeek.ToString(),
                    s.StartTime,
                    s.EndTime,
                    s.TimeZoneId,
                    s.EffectiveFrom,
                    s.EffectiveTo
                )).ToList();

                return Results.Ok(new RescheduleBatchResponse(
                    batch.Id,
                    batch.BatchName,
                    batch.Status.ToString(),
                    batch.StartsOn,
                    batch.EndsOn,
                    existingSchedResponses,
                    reason,
                    NotifiedStudentCount: 0,
                    AffectedFutureSessionsCount: 0,
                    PreviousTeachingHours: previousTeachingHours,
                    NewTeachingHours: previousTeachingHours,
                    HoursDelta: 0m,
                    FinancialReconciliationStatus: "NoFinancialImpact",
                    RescheduledAtUtc: batch.UpdatedAtUtc ?? clock.UtcNow
                ));
            }

            // Apply modifications
            var nowUtc = clock.UtcNow;

            batch.StartsOn = resultingStartsOn;
            batch.EndsOn = resultingEndsOn;
            batch.UpdatedAtUtc = nowUtc;

            if (newSchedules is not null)
            {
                db.BatchSchedules.RemoveRange(batch.BatchSchedules);

                var newScheduleEntities = newSchedules.Select(ns => new BatchSchedule
                {
                    Id = Guid.NewGuid(),
                    BatchId = batch.Id,
                    DayOfWeek = ns.DayOfWeek,
                    StartTime = ns.StartTime,
                    EndTime = ns.EndTime,
                    TimeZoneId = ns.TimeZoneId,
                    EffectiveFrom = ns.EffectiveFrom,
                    EffectiveTo = ns.EffectiveTo
                }).ToList();

                batch.BatchSchedules = newScheduleEntities;
                db.BatchSchedules.AddRange(newScheduleEntities);
            }

            // Future LiveSessions cancellation (past/completed/active sessions remain untouched)
            var futureSessions = await db.LiveSessions
                .Where(s => s.BatchId == batch.Id
                         && s.Status == LiveSessionStatus.Scheduled
                         && s.ScheduledStartAtUtc > nowUtc)
                .ToListAsync(ct);

            foreach (var fs in futureSessions)
            {
                fs.Status = LiveSessionStatus.Cancelled;
                fs.CancelledAtUtc = nowUtc;
                fs.CancellationReason = $"Batch rescheduled: {reason}";
                fs.UpdatedAtUtc = nowUtc;

                db.LiveSessionChangeLogs.Add(new LiveSessionChangeLog
                {
                    Id = Guid.NewGuid(),
                    LiveSessionId = fs.Id,
                    ActorUserId = userId,
                    ChangeType = "BatchRescheduledCancelled",
                    Reason = reason,
                    PreviousStartAtUtc = fs.ScheduledStartAtUtc,
                    PreviousEndAtUtc = fs.ScheduledEndAtUtc,
                    CreatedAtUtc = nowUtc
                });
            }
            int affectedFutureSessionsCount = futureSessions.Count;

            // Student notifications: durable notification for each enrolled student (Active or Pending)
            var enrolledStudentUserIds = await (
                from e in db.Enrollments.AsNoTracking()
                join sp in db.StudentProfiles.AsNoTracking() on e.StudentId equals sp.Id
                where e.BatchId == batch.Id && (e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Pending)
                select sp.UserId
            ).Distinct().ToListAsync(ct);

            foreach (var sUserId in enrolledStudentUserIds)
            {
                db.Notifications.Add(new Notification
                {
                    Id = Guid.NewGuid(),
                    UserId = sUserId,
                    Type = "BatchRescheduled",
                    Title = $"Batch Rescheduled: {batch.BatchName}",
                    Message = $"The schedule for batch '{batch.BatchName}' has been updated. Reason: {reason}",
                    RelatedEntityType = "ClassBatch",
                    RelatedEntityId = batch.Id,
                    IsRead = false,
                    CreatedAtUtc = nowUtc
                });
            }
            int notifiedStudentCount = enrolledStudentUserIds.Count;

            // Audit log with before and after evidence
            var beforeSnapshot = new
            {
                batch.Id,
                batch.BatchName,
                Status = batch.Status.ToString(),
                batch.StartsOn,
                batch.EndsOn,
                Schedules = previousSchedules.Select(s => new
                {
                    DayOfWeek = s.DayOfWeek.ToString(),
                    s.StartTime,
                    s.EndTime,
                    s.EffectiveFrom,
                    s.EffectiveTo
                }),
                TeachingHours = previousTeachingHours
            };

            var afterSnapshot = new
            {
                batch.Id,
                batch.BatchName,
                Status = batch.Status.ToString(),
                StartsOn = resultingStartsOn,
                EndsOn = resultingEndsOn,
                Schedules = schedulesToCheck.Select(s => new
                {
                    DayOfWeek = s.DayOfWeek.ToString(),
                    s.StartTime,
                    s.EndTime,
                    s.TimeZoneId,
                    s.EffectiveFrom,
                    s.EffectiveTo
                }),
                TeachingHours = newTeachingHours,
                HoursDelta = hoursDelta,
                FinancialReconciliationStatus = financialReconciliationStatus,
                Reason = reason,
                NotifiedStudentCount = notifiedStudentCount,
                AffectedFutureSessionsCount = affectedFutureSessionsCount
            };

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = userId,
                ActionType = "BatchRescheduled",
                EntityType = "ClassBatch",
                EntityId = batch.Id.ToString(),
                Description = $"Batch '{batch.BatchName}' rescheduled. Reason: {reason}",
                BeforeData = JsonSerializer.Serialize(beforeSnapshot),
                AfterData = JsonSerializer.Serialize(afterSnapshot),
                CreatedAtUtc = nowUtc
            });

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: "The batch was modified by another concurrent operation. Please refresh and try again.");
            }

            var reschedSchedDtos = batch.BatchSchedules.Select(s => new RescheduledBatchScheduleDto(
                s.Id,
                s.DayOfWeek.ToString(),
                s.StartTime,
                s.EndTime,
                s.TimeZoneId,
                s.EffectiveFrom,
                s.EffectiveTo
            )).ToList();

            var response = new RescheduleBatchResponse(
                batch.Id,
                batch.BatchName,
                batch.Status.ToString(),
                batch.StartsOn,
                batch.EndsOn,
                reschedSchedDtos,
                reason,
                notifiedStudentCount,
                affectedFutureSessionsCount,
                previousTeachingHours,
                newTeachingHours,
                hoursDelta,
                financialReconciliationStatus,
                nowUtc
            );

            return Results.Ok(response);
        }
    }

    private static decimal CalculateTotalTeachingHours(
        DateOnly batchStartsOn,
        DateOnly batchEndsOn,
        IEnumerable<(DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime, DateOnly EffectiveFrom, DateOnly? EffectiveTo)> schedules)
    {
        decimal totalHours = 0m;
        foreach (var s in schedules)
        {
            var effectiveFrom = s.EffectiveFrom > batchStartsOn ? s.EffectiveFrom : batchStartsOn;
            var effectiveTo = (s.EffectiveTo.HasValue && s.EffectiveTo.Value < batchEndsOn)
                ? s.EffectiveTo.Value
                : batchEndsOn;

            if (effectiveFrom > effectiveTo)
                continue;

            var durationHours = (decimal)(s.EndTime - s.StartTime).TotalHours;
            if (durationHours <= 0)
                continue;

            int occurrences = 0;
            for (var d = effectiveFrom; d <= effectiveTo; d = d.AddDays(1))
            {
                if (d.DayOfWeek == s.DayOfWeek)
                {
                    occurrences++;
                }
            }
            totalHours += occurrences * durationHours;
        }
        return totalHours;
    }

    public async Task<IResult> GetTeacherClassBatchesAsync(
        Guid classId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        var teacherProfile = await db.TeacherProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.UserId == userId, ct);
        if (teacherProfile is null)
        {
            return Results.Forbid();
        }

        var ownsClass = await db.ClassOfferings
            .AsNoTracking()
            .AnyAsync(c => c.Id == classId && c.TeacherProfileId == teacherProfile.Id, ct);
        if (!ownsClass)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Class offering not found.");
        }

        var batches = await db.ClassBatches
            .AsNoTracking()
            .Where(b => b.ClassOfferingId == classId)
            .OrderBy(b => b.StartsOn)
            .ThenBy(b => b.CreatedAtUtc)
            .Select(b => new ClassBatchResponse(
                b.Id,
                b.ClassOfferingId,
                b.BatchName,
                b.Capacity,
                b.Status.ToString(),
                b.StartsOn,
                b.EndsOn,
                b.BatchSchedules
                    .OrderBy(s => s.DayOfWeek)
                    .ThenBy(s => s.StartTime)
                    .Select(s => new BatchScheduleResponse(
                        s.Id,
                        s.BatchId,
                        s.DayOfWeek.ToString(),
                        s.StartTime,
                        s.EndTime,
                        s.TimeZoneId,
                        s.EffectiveFrom,
                        s.EffectiveTo))
                    .ToList(),
                b.CreatedAtUtc,
                b.UpdatedAtUtc))
            .ToListAsync(ct);

        return Results.Ok(batches);
    }

    private sealed record NormalizedSchedule(
        DayOfWeek DayOfWeek,
        TimeOnly StartTime,
        TimeOnly EndTime,
        string TimeZoneId,
        DateOnly EffectiveFrom,
        DateOnly EffectiveTo
    );
}
