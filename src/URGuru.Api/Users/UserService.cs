using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Users;

public sealed class UserService(
    URGuruDbContext db,
    UserManager<ApplicationUser> users)
{
    public async Task<IResult> GetCurrentUser(ClaimsPrincipal principal, CancellationToken ct)
    {
        var userIdClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Unauthorized();
        }

        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null || !user.IsActive || user.SuspendedAtUtc is not null || !user.EmailConfirmed)
        {
            return Results.Unauthorized();
        }

        if (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow)
        {
            return Results.Unauthorized();
        }

        var roles = (await users.GetRolesAsync(user)).ToArray();

        StudentProfileDetails? studentProfile = null;
        if (roles.Contains(UserRoles.Student))
        {
            var profile = await db.StudentProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == userId, ct);

            if (profile is not null)
            {
                studentProfile = new StudentProfileDetails(
                    profile.Grade,
                    profile.Medium,
                    profile.StreamId,
                    profile.School,
                    profile.District
                );
            }
        }

        TeacherProfileDetails? teacherProfile = null;
        if (roles.Contains(UserRoles.Teacher))
        {
            var profile = await db.TeacherProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == userId, ct);

            if (profile is not null)
            {
                teacherProfile = new TeacherProfileDetails(
                    profile.Headline,
                    profile.Bio,
                    profile.VerificationStatus.ToString()
                );
            }
        }

        var response = new CurrentUserResponse(
            user.Id,
            user.Email ?? string.Empty,
            user.FullName,
            roles,
            user.EmailConfirmed,
            user.IsActive,
            user.CreatedAtUtc,
            studentProfile,
            teacherProfile
        );

        return Results.Ok(response);
    }
}
