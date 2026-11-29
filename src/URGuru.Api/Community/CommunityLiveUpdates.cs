using Microsoft.AspNetCore.SignalR;

namespace URGuru.Api.Community;

// Invalidation hints contain no text, identity, report details or moderation reasons.
public sealed record ForumChangedEvent(Guid SubjectId, Guid PostId, Guid? CommentId, string Change);

public sealed class CommunityLiveUpdates(
    IHubContext<CommunityHub> hub,
    ILogger<CommunityLiveUpdates> logger)
{
    public async Task PublishAsync(ForumChangedEvent change)
    {
        try
        {
            // This is best-effort after commit. A disconnected caller must not cancel delivery.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await hub.Clients.Group(CommunityHub.SubjectGroup(change.SubjectId))
                .SendAsync("ForumChanged", change, timeout.Token);
        }
        catch (Exception exception)
        {
            // A notification failure must not turn a committed write into a failed REST request.
            logger.LogWarning(exception, "Community live update failed for post {PostId}", change.PostId);
        }
    }
}
