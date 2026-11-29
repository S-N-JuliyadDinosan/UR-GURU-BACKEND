using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Community;

// Public subject subscriptions only. All writes go through the REST API.
[Authorize(Policy = CommunityEndpoints.StudentOrTeacherPolicy)]
[Authorize(Policy = AuthorizationPolicies.ActiveUser)]
public sealed class CommunityHub(URGuruDbContext db) : Hub
{
    public const string Route = "/api/v1/community/live";
    private const string SubscriptionKey = "Community.Subject";

    internal static string SubjectGroup(Guid subjectId) => $"community:subject:{subjectId:N}";

    // A connection watches one subject at a time; group names cannot be supplied by clients.
    public async Task WatchSubject(Guid subjectId)
    {
        if (!await db.Subjects.AsNoTracking().AnyAsync(
                subject => subject.Id == subjectId && subject.IsActive, Context.ConnectionAborted))
            throw new HubException("Subject not found or inactive.");

        await UnwatchSubject();
        await Groups.AddToGroupAsync(Context.ConnectionId, SubjectGroup(subjectId), Context.ConnectionAborted);
        Context.Items[SubscriptionKey] = subjectId;
    }

    public async Task UnwatchSubject()
    {
        if (Context.Items.Remove(SubscriptionKey, out var value) && value is Guid subjectId)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, SubjectGroup(subjectId), Context.ConnectionAborted);
    }
}
