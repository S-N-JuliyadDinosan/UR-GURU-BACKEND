using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Api.Profiles;

public sealed class TeacherProfileService(
    URGuruDbContext db,
    IClock clock)
{
    private static readonly HashSet<string> AllowedProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "headline", "bio"
    };

    public async Task<IResult> UpdateTeacherProfile(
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

            string? newHeadline = null;
            bool updateHeadline = false;
            if (root.TryGetProperty("headline", out var headlineProp))
            {
                updateHeadline = true;
                if (headlineProp.ValueKind == JsonValueKind.Null)
                {
                    newHeadline = string.Empty;
                }
                else if (headlineProp.ValueKind == JsonValueKind.String)
                {
                    var h = headlineProp.GetString()?.Trim() ?? string.Empty;
                    if (h.Length > 200)
                        return Results.BadRequest(new { error = "Headline cannot exceed 200 characters." });
                    newHeadline = h;
                }
                else
                {
                    return Results.BadRequest(new { error = "Headline must be a string or null." });
                }
            }

            string? newBio = null;
            bool updateBio = false;
            if (root.TryGetProperty("bio", out var bioProp))
            {
                updateBio = true;
                if (bioProp.ValueKind == JsonValueKind.Null)
                {
                    newBio = string.Empty;
                }
                else if (bioProp.ValueKind == JsonValueKind.String)
                {
                    var b = bioProp.GetString()?.Trim() ?? string.Empty;
                    if (b.Length > 2000)
                        return Results.BadRequest(new { error = "Bio cannot exceed 2000 characters." });
                    newBio = b;
                }
                else
                {
                    return Results.BadRequest(new { error = "Bio must be a string or null." });
                }
            }

            var profile = await db.TeacherProfiles
                .FirstOrDefaultAsync(p => p.UserId == userId, ct);

            if (profile is null)
            {
                return Results.NotFound(new { error = "Teacher profile not found." });
            }

            if (updateHeadline) profile.Headline = newHeadline!;
            if (updateBio) profile.Bio = newBio!;

            profile.UpdatedAtUtc = clock.UtcNow;

            await db.SaveChangesAsync(ct);

            return Results.Ok(new TeacherProfileResponse(
                profile.Headline,
                profile.Bio,
                profile.UpdatedAtUtc
            ));
        }
    }
}
