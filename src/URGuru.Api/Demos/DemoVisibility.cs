using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Demos;

public static class DemoVisibility
{
    public static IQueryable<DemoVideo> PublicDemos(this URGuruDbContext db) =>
        db.DemoVideos.AsNoTracking().Where(d =>
            d.ProcessingStatus == DemoVideoProcessingStatus.Ready &&
            d.ModerationStatus == DemoVideoModerationStatus.Approved &&
            d.PublishedAtUtc != null && d.PublishedAtUtc <= DateTimeOffset.UtcNow && d.RightsDeclared &&
            db.ClassOfferings.Any(c => c.Id == d.ClassOfferingId &&
                c.TeacherProfileId == d.TeacherProfileId && c.Status == ClassStatus.Published &&
                db.TeacherProfiles.Any(t => t.Id == c.TeacherProfileId &&
                    t.VerificationStatus == VerificationStatus.Approved &&
                    t.IsPublished &&
                    db.Users.Any(u => u.Id == t.UserId && u.IsActive && u.SuspendedAtUtc == null))));
}
