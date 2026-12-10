using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.Classes.Domain;

namespace URGuru.Api.Profiles;

public sealed class StudentProfileService(
    URGuruDbContext db,
    IClock clock)
{
    private static readonly HashSet<string> AllowedProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "grade", "medium", "streamId", "school", "district"
    };

    public async Task<IResult> UpdateStudentProfile(
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Unauthorized();
        }

        JsonDocument doc;
        try
        {
            doc = await JsonDocument.ParseAsync(httpContext.Request.Body, cancellationToken: ct);
        }
        catch (JsonException)
        {
            return Results.BadRequest(new { error = "Invalid or empty JSON body." });
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Results.BadRequest(new { error = "Request body must be a JSON object." });
            }

            var root = doc.RootElement;
            var properties = root.EnumerateObject().ToList();

            if (properties.Count == 0)
            {
                return Results.BadRequest(new { error = "Request body must contain at least one field to update." });
            }

            foreach (var prop in properties)
            {
                if (!AllowedProperties.Contains(prop.Name))
                {
                    return Results.BadRequest(new { error = $"Unsupported property '{prop.Name}'." });
                }
            }

            int? newGrade = null;
            if (root.TryGetProperty("grade", out var gradeProp))
            {
                if (gradeProp.ValueKind == JsonValueKind.Null)
                    return Results.BadRequest(new { error = "Grade cannot be null." });
                if (gradeProp.ValueKind != JsonValueKind.Number || !gradeProp.TryGetInt32(out var g) || (g is not (12 or 13)))
                    return Results.BadRequest(new { error = "Grade must be 12 or 13." });
                newGrade = g;
            }

            string? newMedium = null;
            if (root.TryGetProperty("medium", out var mediumProp))
            {
                if (mediumProp.ValueKind == JsonValueKind.Null)
                    return Results.BadRequest(new { error = "Medium cannot be null." });
                if (mediumProp.ValueKind != JsonValueKind.String)
                    return Results.BadRequest(new { error = "Medium must be a string." });
                var m = mediumProp.GetString()?.Trim() ?? string.Empty;
                if (m is not ("Tamil" or "Sinhala" or "English"))
                    return Results.BadRequest(new { error = "Medium must be Tamil, Sinhala, or English." });
                newMedium = m;
            }

            Guid? newStreamId = null;
            if (root.TryGetProperty("streamId", out var streamProp))
            {
                if (streamProp.ValueKind == JsonValueKind.Null)
                    return Results.BadRequest(new { error = "StreamId cannot be null." });
                if (streamProp.ValueKind != JsonValueKind.String || !streamProp.TryGetGuid(out var sId) || sId == Guid.Empty)
                    return Results.BadRequest(new { error = "StreamId must be a valid non-empty GUID." });
                newStreamId = sId;
            }

            string? newSchool = null;
            bool updateSchool = false;
            if (root.TryGetProperty("school", out var schoolProp))
            {
                updateSchool = true;
                if (schoolProp.ValueKind == JsonValueKind.Null)
                {
                    newSchool = string.Empty;
                }
                else if (schoolProp.ValueKind == JsonValueKind.String)
                {
                    var s = schoolProp.GetString()?.Trim() ?? string.Empty;
                    if (s.Length > 200)
                        return Results.BadRequest(new { error = "School cannot exceed 200 characters." });
                    newSchool = s;
                }
                else
                {
                    return Results.BadRequest(new { error = "School must be a string or null." });
                }
            }

            string? newDistrict = null;
            bool updateDistrict = false;
            if (root.TryGetProperty("district", out var districtProp))
            {
                updateDistrict = true;
                if (districtProp.ValueKind == JsonValueKind.Null)
                {
                    newDistrict = string.Empty;
                }
                else if (districtProp.ValueKind == JsonValueKind.String)
                {
                    var d = districtProp.GetString()?.Trim() ?? string.Empty;
                    if (d.Length > 100)
                        return Results.BadRequest(new { error = "District cannot exceed 100 characters." });
                    newDistrict = d;
                }
                else
                {
                    return Results.BadRequest(new { error = "District must be a string or null." });
                }
            }

            if (newStreamId.HasValue)
            {
                var streamExists = await db.Streams.AnyAsync(
                    s => s.Id == newStreamId.Value && s.IsActive && (s.Code == "BIO" || s.Code == "MATHS"), ct);
                if (!streamExists)
                {
                    return Results.BadRequest(new { error = "Unsupported or inactive stream." });
                }
            }

            var profile = await db.StudentProfiles
                .FirstOrDefaultAsync(p => p.UserId == userId, ct);

            if (profile is null)
            {
                return Results.NotFound(new { error = "Student profile not found." });
            }

            var changingCurriculum = (newStreamId.HasValue && newStreamId.Value != profile.StreamId) ||
                                     (newGrade.HasValue && newGrade.Value != profile.Grade) ||
                                     (newMedium is not null && newMedium != profile.Medium);

            if (changingCurriculum)
            {
                if (await db.StudentSubjects.AnyAsync(s => s.StudentProfileId == profile.Id, ct))
                    return Results.Conflict(new { error = "Use the academic-profile endpoint to change curriculum after selecting subjects." });

                var hasActiveEnrollments = await db.Enrollments
                    .AnyAsync(e => e.StudentId == profile.Id && e.Status == EnrollmentStatus.Active, ct);

                if (hasActiveEnrollments)
                {
                    return Results.Conflict(new { error = "Cannot change stream, grade, or medium while active class enrollments exist." });
                }
            }

            if (newGrade.HasValue) profile.Grade = newGrade.Value;
            if (newMedium is not null) profile.Medium = newMedium;
            if (newStreamId.HasValue) profile.StreamId = newStreamId.Value;
            if (updateSchool) profile.School = newSchool!;
            if (updateDistrict) profile.District = newDistrict!;

            profile.UpdatedAtUtc = clock.UtcNow;

            await db.SaveChangesAsync(ct);

            return Results.Ok(new StudentProfileResponse(
                profile.Grade,
                profile.Medium,
                profile.StreamId,
                profile.School,
                profile.District,
                profile.UpdatedAtUtc
            ));
        }
    }
}
