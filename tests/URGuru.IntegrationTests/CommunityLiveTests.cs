using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Community;
using URGuru.Api.Persistence;
using URGuru.Modules.Community.Domain;
using URGuru.Modules.Identity.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class CommunityLiveTests
{
    private static readonly Guid Biology = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid Chemistry = Guid.Parse("66666666-6666-6666-6666-666666666662");

    private static HttpClient Client(AuthFlowTests.AuthHost host) => host.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task<string> Student(HttpClient client, AuthFlowTests.AuthHost host)
    {
        await AuthFlowTests.RegisterAndVerify(client, host, "live-student@example.test");
        var token = await AuthFlowTests.Login(client, "live-student@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return token.AccessToken;
    }

    [Fact]
    public async Task Hub_requires_student_or_teacher_and_query_tokens_are_scoped_to_hub()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        var negotiate = CommunityHub.Route + "/negotiate?negotiateVersion=1";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync(negotiate, null)).StatusCode);
        var token = await Student(client, host);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(negotiate, null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(negotiate + "&access_token=" + token, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync($"/api/v1/community/posts?subjectId={Biology}&access_token={token}")).StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByEmailAsync("live-student@example.test"))!;
            Assert.True((await users.RemoveFromRoleAsync(user, UserRoles.Student)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, UserRoles.Admin)).Succeeded);
        }
        var adminToken = await AuthFlowTests.Login(client, "live-student@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new("Bearer", adminToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(negotiate, null)).StatusCode);
        // Old tokens with a removed role must also be rejected by existing session validation.
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync(negotiate, null)).StatusCode);
    }

    [Fact]
    public async Task Public_subject_events_follow_committed_posts_comments_and_moderation_without_private_data()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        var token = await Student(client, host);
        using var biology = await LiveClient.Connect(host, token);
        using var chemistry = await LiveClient.Connect(host, token);
        await biology.Invoke("WatchSubject", Biology);
        await chemistry.Invoke("WatchSubject", Chemistry);

        var postResponse = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(Biology, "Private content must stay in REST", "Question text"));
        Assert.Equal(HttpStatusCode.Created, postResponse.StatusCode);
        var post = (await postResponse.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;
        await biology.Change(Biology, post.Id, null, "PostCreated");
        // A chemistry event is a barrier: a leaked biology event would be read first.
        var otherResponse = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(Chemistry, "Chemistry", "Question"));
        var other = (await otherResponse.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;
        await chemistry.Change(Chemistry, other.Id, null, "PostCreated");

        var commentResponse = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments",
            new CreateForumCommentRequest("A public reply", null));
        var comment = (await commentResponse.Content.ReadFromJsonAsync<ForumCommentResponse>())!;
        await biology.Change(Biology, post.Id, comment.Id, "CommentCreated");

        // A validation failure must not publish a phantom change.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(
            $"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest(" ", null))).StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.AddToRoleAsync(
                (await users.FindByEmailAsync("live-student@example.test"))!, UserRoles.Admin)).Succeeded);
        }
        var admin = await AuthFlowTests.Login(client, "live-student@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new("Bearer", admin.AccessToken);
        foreach (var target in new[] { (Id: comment.Id, Type: "comment"), (Id: post.Id, Type: "post") })
        {
            var response = await client.PatchAsJsonAsync(
                $"/api/v1/admin/community/content/{target.Id}/status?contentType={target.Type}",
                new UpdateContentStatusRequest(ForumStatus.Hidden, "Private admin reason"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await biology.Change(Biology, post.Id, target.Type == "comment" ? comment.Id : null, "ContentModerated");
        }
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/community/posts/{post.Id}/comments")).StatusCode);
    }

    [Fact]
    public async Task Subscription_switch_leave_and_invalid_targets_are_enforced_and_no_send_method_exists()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        var token = await Student(client, host);
        using var live = await LiveClient.Connect(host, token);
        await live.Invoke("WatchSubject", Guid.NewGuid(), expectError: true);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var subject = await db.Subjects.SingleAsync(s => s.Id == Chemistry);
            subject.IsActive = false;
            await db.SaveChangesAsync();
        }
        await live.Invoke("WatchSubject", Chemistry, expectError: true);
        await live.Invoke("SendMessage", "unapproved broadcast", expectError: true);
        await live.Invoke("WatchSubject", Biology);
        await live.Invoke("UnwatchSubject");
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            (await db.Subjects.SingleAsync(s => s.Id == Chemistry)).IsActive = true;
            await db.SaveChangesAsync();
        }
        var first = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(Biology, "Not subscribed", "Question"));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        // A successful invocation completion acts as a barrier for prior messages.
        await live.Invoke("WatchSubject", Biology);
        await live.Invoke("WatchSubject", Chemistry);
        var firstPost = (await first.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(
            $"/api/v1/community/posts/{firstPost.Id}/comments",
            new CreateForumCommentRequest("Previous subject must not receive updates", null))).StatusCode);
        var second = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(Chemistry, "Subscribed", "Question"));
        var post = (await second.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;
        await live.Change(Chemistry, post.Id, null, "PostCreated");
    }

    // Exercise real SignalR routing, JWT auth, groups and JSON protocol over TestServer WebSockets,
    // without adding a production or test client package solely for these tests.
    private sealed class LiveClient(WebSocket socket) : IDisposable
    {
        private readonly Queue<JsonElement> frames = new();
        private int invocation;

        public static async Task<LiveClient> Connect(AuthFlowTests.AuthHost host, string token)
        {
            var ws = host.Server.CreateWebSocketClient();
            var socket = await ws.ConnectAsync(new Uri("wss://localhost" + CommunityHub.Route +
                "?access_token=" + token), CancellationToken.None);
            var client = new LiveClient(socket);
            await client.Send(new { protocol = "json", version = 1 });
            var handshake = await client.Read();
            Assert.False(handshake.TryGetProperty("error", out _));
            return client;
        }

        private async Task Send(object value)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + "\u001e")),
                WebSocketMessageType.Text, true, timeout.Token);
        }

        private async Task<JsonElement> Read()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                if (frames.TryDequeue(out var frame))
                {
                    if (frame.TryGetProperty("type", out var type) && type.GetInt32() == 6) continue;
                    return frame;
                }
                var bytes = new byte[16384];
                using var message = new MemoryStream();
                WebSocketReceiveResult received;
                do
                {
                    received = await socket.ReceiveAsync(new ArraySegment<byte>(bytes), timeout.Token);
                    Assert.NotEqual(WebSocketMessageType.Close, received.MessageType);
                    message.Write(bytes, 0, received.Count);
                } while (!received.EndOfMessage);
                foreach (var json in Encoding.UTF8.GetString(message.ToArray()).Split('\u001e', StringSplitOptions.RemoveEmptyEntries))
                {
                    using var document = JsonDocument.Parse(json);
                    frames.Enqueue(document.RootElement.Clone());
                }
            }
        }

        public async Task Invoke(string target, object? argument = null, bool expectError = false)
        {
            var id = (++invocation).ToString();
            await Send(new { type = 1, invocationId = id, target, arguments = argument is null ? Array.Empty<object>() : new[] { argument } });
            var completion = await Read();
            Assert.Equal(3, completion.GetProperty("type").GetInt32());
            Assert.Equal(id, completion.GetProperty("invocationId").GetString());
            Assert.Equal(expectError, completion.TryGetProperty("error", out _));
        }

        public async Task Change(Guid subject, Guid post, Guid? comment, string change)
        {
            var frame = await Read();
            Assert.Equal("ForumChanged", frame.GetProperty("target").GetString());
            var payload = frame.GetProperty("arguments")[0];
            Assert.Equal(new[] { "change", "commentId", "postId", "subjectId" },
                payload.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray());
            Assert.Equal(subject, payload.GetProperty("subjectId").GetGuid());
            Assert.Equal(post, payload.GetProperty("postId").GetGuid());
            Assert.Equal(comment, payload.GetProperty("commentId").ValueKind == JsonValueKind.Null
                ? (Guid?)null : payload.GetProperty("commentId").GetGuid());
            Assert.Equal(change, payload.GetProperty("change").GetString());
        }

        public void Dispose() { socket.Abort(); socket.Dispose(); }
    }
}
