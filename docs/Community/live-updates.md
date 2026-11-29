# Community live updates

The existing six REST APIs remain the source of truth for forum reads, writes,
validation, rate limits and moderation. SignalR only tells viewers to refresh a
public subject discussion. There are no direct messages, user-targeted sends,
private groups, content-writing hub methods, or new database tables.

## Connection and subscription

- Hub: `/api/v1/community/live` (HTTPS/WSS).
- Requires a valid, active Student or Teacher JWT, including existing session validation.
- `WatchSubject(subjectId)` validates an active catalog subject and switches the
  connection to that subject. One subject per connection bounds group membership.
- `UnwatchSubject()` leaves the current subject. Disconnection removes memberships.
- Group names are generated on the server and cannot be supplied by the client.
- Invalid/inactive subjects cause a hub invocation error.
- The connection closes when its authentication token expires. Refresh the JWT
  through the existing auth flow and reconnect with the new token.
- Browser WebSocket/SSE query-string JWTs are accepted only under the hub path.
  Do not log query strings containing `access_token` at the proxy or application
  host. Keep the existing explicit CORS origin allowlist for browser clients.

## Event contract

`ForumChanged` has one argument:

```json
{
  "subjectId": "<subject-guid>",
  "postId": "<post-guid>",
  "commentId": null,
  "change": "PostCreated"
}
```

Changes are `PostCreated`, `CommentCreated`, and `ContentModerated`.
`commentId` is populated for comment changes. No content, names, internal user
IDs, reporter information, status or moderation reasons are broadcast. Reports
themselves produce no public events.

On an event for the visible subject, debounce and refetch posts/comments through
the existing REST APIs. Replace the current data with the returned active content;
clear an open thread when its comments endpoint returns 404 after moderation.
This also preserves safe names, verified badges and orphan-reply handling.

## JavaScript integration

Use the official `@microsoft/signalr` client in the frontend project. This backend
repository contains no forum frontend, so the following is an integration example:

```javascript
import * as signalR from "@microsoft/signalr";

let visibleSubjectId;
const connection = new signalR.HubConnectionBuilder()
  .withUrl(`${apiBase}/api/v1/community/live`, {
    accessTokenFactory: () => auth.getValidAccessToken()
  })
  .withAutomaticReconnect()
  .build();

connection.on("ForumChanged", event => {
  if (event.subjectId === visibleSubjectId) {
    refreshVisibleForum(); // Debounced authenticated REST fetch; handle 401/403/404.
  }
});

connection.onreconnected(async () => {
  if (visibleSubjectId) {
    await connection.invoke("WatchSubject", visibleSubjectId);
    await refreshVisibleForum(); // Recover events missed during disconnection.
  }
});

await connection.start(); // Handle initial connection failures in the UI.
visibleSubjectId = selectedSubjectId;
await connection.invoke("WatchSubject", visibleSubjectId);
await refreshVisibleForum(); // Subscribe before the initial fetch.

// When leaving the forum:
// await connection.stop();
```

When switching subjects, invoke `WatchSubject` for the new subject before fetching
its data. Handle invocation errors and discard obsolete in-flight REST responses.

## Delivery and deployment limits

- Notifications are best-effort and occur only after `SaveChangesAsync` succeeds.
  A send failure is logged and does not turn a committed REST write into an error.
- There is no durable outbox or event replay. Fetch on initial connection,
  reconnect, and page focus; keep periodic refresh as a fallback.
- Current groups and delivery run on one application instance. Configure a
  supported SignalR backplane/service before scaling across instances.
- Session/account validation happens during connection/HTTP authentication. An
  existing WebSocket isn't proactively disconnected by logout or suspension;
  it may receive ID-only hints until it closes/expires. Every content refresh
  still goes through current server-side REST authentication. No private content
  is placed in hints. Immediate connection revocation would require additional
  connection tracking/dispatch infrastructure.

## Verification

```powershell
dotnet test tests/URGuru.IntegrationTests --filter "FullyQualifiedName~CommunityLiveTests"
```

The tests exercise the real SignalR JSON protocol over TestServer WebSockets,
authorization and scoped browser tokens, subject isolation, invalid/inactive
subjects, subscription switching/leaving, absence of a message-send method,
post/comment/moderation events and the exact privacy-safe event fields.

References: [Microsoft SignalR authentication](https://learn.microsoft.com/en-us/aspnet/core/signalr/authn-and-authz?view=aspnetcore-10.0),
[HubContext](https://learn.microsoft.com/en-us/aspnet/core/signalr/hubcontext?view=aspnetcore-10.0).
