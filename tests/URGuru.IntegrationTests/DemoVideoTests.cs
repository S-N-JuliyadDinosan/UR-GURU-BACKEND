using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.ObjectStorage;
using URGuru.Api.Demos;
using URGuru.Api.Classes;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class DemoVideoTests
{
    private static readonly Guid OtherClassId = Guid.Parse("f54f06c4-a98b-4f1c-b2d4-1bd6c617ad31");
    private static HttpClient Client(AuthFlowTests.AuthHost host) => host.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    [Fact]
    public async Task Concurrent_failed_put_does_not_delete_successful_put()
    {
        ConcurrentUploadStorageProvider? provider = null;
        using var host = new AuthFlowTests.AuthHost(customizeServices: services =>
        {
            services.RemoveAll<IPrivateStorageProvider>();
            services.AddSingleton<IPrivateStorageProvider>(sp => provider = new ConcurrentUploadStorageProvider(
                ActivatorUtilities.CreateInstance<LocalPrivateStorageProvider>(sp)));
        });
        using var client = Client(host);
        const string email = "concurrent-demo@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new RegisterTeacherRequest(email, "Valid!Pass123", "Concurrent Teacher", "912345678V", "Teacher"));
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        var classId = Guid.NewGuid();
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
            var teacher = await db.TeacherProfiles.SingleAsync(t => t.UserId == userId);
            teacher.VerificationStatus = VerificationStatus.Approved;
            db.ClassOfferings.Add(new ClassOffering { Id = classId, TeacherProfileId = teacher.Id,
                Title = "Concurrent class", Status = ClassStatus.Published });
            await db.SaveChangesAsync();
        }
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var created = await client.PostAsJsonAsync($"/api/v1/teacher/classes/{classId}/demos",
            new CreateDemoRequest("Concurrent", "Preview", 30, "video/mp4", 12, true, "My recording"));
        var demo = (await created.Content.ReadFromJsonAsync<CreateDemoResponse>())!;
        var bytes = new byte[] { 0, 0, 0, 12, (byte)'f', (byte)'t', (byte)'y', (byte)'p',
            (byte)'i', (byte)'s', (byte)'o', (byte)'m' };
        ByteArrayContent Content()
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
            return content;
        }
        using var failingBody = Content();
        using var successfulBody = Content();
        var failing = client.PutAsync(demo.UploadPath, failingBody);
        await provider!.FirstEntered.WaitAsync(TimeSpan.FromSeconds(10));
        var successful = client.PutAsync(demo.UploadPath, successfulBody);
        Assert.Equal(HttpStatusCode.NoContent, (await successful).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await failing).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var saved = await db.DemoVideos.SingleAsync(d => d.Id == demo.Id);
            Assert.NotNull(saved.UploadedAtUtc);
            Assert.True(await provider.ExistsAsync(saved.SecureStorageKey, CancellationToken.None));
        }
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsync($"/api/v1/teacher/demos/{demo.Id}/complete-upload", null)).StatusCode);
    }

    private sealed class ConcurrentUploadStorageProvider(IPrivateStorageProvider inner) : IPrivateStorageProvider
    {
        private readonly TaskCompletionSource _firstEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _secondSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;
        public Task FirstEntered => _firstEntered.Task;
        public bool IsAvailable => inner.IsAvailable;
        public async Task<long> SaveAsync(Stream stream, string key, string extension, string type, CancellationToken ct)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                _firstEntered.TrySetResult();
                await _secondSaved.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
                throw new InvalidDataException("Simulated oversized concurrent request");
            }
            var size = await inner.SaveAsync(stream, key, extension, type, ct);
            _secondSaved.TrySetResult();
            return size;
        }
        public Task DeleteAsync(string key, CancellationToken ct) => inner.DeleteAsync(key, ct);
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => inner.OpenReadAsync(key, ct);
        public Task<bool> ExistsAsync(string key, CancellationToken ct) => inner.ExistsAsync(key, ct);
    }

    [Fact]
    public async Task Failed_storage_write_can_retry_same_demo_upload()
    {
        using var host = new AuthFlowTests.AuthHost(customizeServices: services =>
        {
            services.RemoveAll<IPrivateStorageProvider>();
            services.AddSingleton<IPrivateStorageProvider>(sp => new FailOnceStorageProvider(
                ActivatorUtilities.CreateInstance<LocalPrivateStorageProvider>(sp)));
        });
        using var client = Client(host);
        const string email = "retry-demo@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new RegisterTeacherRequest(email, "Valid!Pass123", "Retry Teacher", "912345678V", "Teacher"));
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        var classId = Guid.NewGuid();
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
            var teacher = await db.TeacherProfiles.SingleAsync(t => t.UserId == userId);
            teacher.VerificationStatus = VerificationStatus.Approved;
            db.ClassOfferings.Add(new ClassOffering { Id = classId, TeacherProfileId = teacher.Id,
                Title = "Retry class", Status = ClassStatus.Published });
            await db.SaveChangesAsync();
        }
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var request = new CreateDemoRequest("Retry", "Preview", 30, "video/mp4", 12, true, "My recording");
        var created = await client.PostAsJsonAsync($"/api/v1/teacher/classes/{classId}/demos", request);
        var demo = (await created.Content.ReadFromJsonAsync<CreateDemoResponse>())!;
        var bytes = new byte[] { 0, 0, 0, 12, (byte)'f', (byte)'t', (byte)'y', (byte)'p',
            (byte)'i', (byte)'s', (byte)'o', (byte)'m' };
        ByteArrayContent Content()
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
            return content;
        }
        using (var firstBody = Content())
            Assert.Equal(HttpStatusCode.ServiceUnavailable,
                (await client.PutAsync(demo.UploadPath, firstBody)).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var saved = await db.DemoVideos.SingleAsync(d => d.Id == demo.Id);
            Assert.Null(saved.UploadedAtUtc);
            var storage = scope.ServiceProvider.GetRequiredService<IPrivateStorageProvider>();
            Assert.False(await storage.ExistsAsync(saved.SecureStorageKey, CancellationToken.None));
        }
        using (var retryBody = Content())
            Assert.Equal(HttpStatusCode.NoContent,
                (await client.PutAsync(demo.UploadPath, retryBody)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsync($"/api/v1/teacher/demos/{demo.Id}/complete-upload", null)).StatusCode);
    }

    private sealed class FailOnceStorageProvider(IPrivateStorageProvider inner) : IPrivateStorageProvider
    {
        private int _attempts;
        public bool IsAvailable => inner.IsAvailable;
        public Task<long> SaveAsync(Stream stream, string key, string extension, string type, CancellationToken ct) =>
            inner.SaveAsync(Interlocked.Increment(ref _attempts) == 1 ? new FailingReadStream(stream) : stream,
                key, extension, type, ct);
        public Task DeleteAsync(string key, CancellationToken ct) => inner.DeleteAsync(key, ct);
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => inner.OpenReadAsync(key, ct);
        public Task<bool> ExistsAsync(string key, CancellationToken ct) => inner.ExistsAsync(key, ct);
    }

    private sealed class FailingReadStream(Stream inner) : Stream
    {
        private bool _read;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_read) throw new IOException("Simulated interrupted storage read");
            _read = true;
            return await inner.ReadAsync(buffer[..Math.Min(buffer.Length, 4)], ct);
        }
        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task OpenApi_describes_four_tracker_routes_and_teacher_authentication()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var paths = document.RootElement.GetProperty("paths");
        foreach (var (path, method, teacher) in new[]
        {
            ("/api/v1/teacher/classes/{classId}/demos", "post", true),
            ("/api/v1/teacher/demos/{demoId}/complete-upload", "post", true),
            ("/api/v1/classes/{classId}/demos", "get", false),
            ("/api/v1/demos/{demoId}/playback", "get", false)
        })
        {
            var operation = paths.GetProperty(path).GetProperty(method);
            Assert.Equal(teacher, operation.TryGetProperty("security", out _));
            Assert.True(operation.GetProperty("responses").TryGetProperty(teacher && path.Contains("classes/") ? "201" : "200", out _));
        }
    }

    [Fact]
    public async Task Teacher_upload_requires_approval_and_completion_does_not_publish()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        const string email = "demo-teacher@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new RegisterTeacherRequest(email, "Valid!Pass123", "Demo Teacher", "912345678V", "Teacher"));
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var classId = Guid.NewGuid();
        var request = new CreateDemoRequest("Intro", "Biology preview", 30, "video/mp4", 12, true,
            "I created and own this recording.");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync($"/api/v1/teacher/classes/{classId}/demos", request)).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
            var teacher = await db.TeacherProfiles.SingleAsync(t => t.UserId == userId);
            teacher.VerificationStatus = VerificationStatus.Approved;
            db.ClassOfferings.Add(new ClassOffering { Id = classId, TeacherProfileId = teacher.Id,
                Title = "Biology", Status = ClassStatus.Published, Grade = 12, Medium = "Tamil" });
            var otherUser = Guid.NewGuid();
            var otherTeacher = Guid.NewGuid();
            db.Users.Add(new ApplicationUser { Id = otherUser, UserName = "other-demo-teacher",
                NormalizedUserName = "OTHER-DEMO-TEACHER", Email = "other-demo@example.test",
                FullName = "Other Teacher", IsActive = true });
            db.TeacherProfiles.Add(new TeacherProfile { Id = otherTeacher, UserId = otherUser,
                VerificationStatus = VerificationStatus.Approved });
            db.ClassOfferings.Add(new ClassOffering { Id = OtherClassId, TeacherProfileId = otherTeacher,
                Title = "Other class", Status = ClassStatus.Published });
            await db.SaveChangesAsync();
        }
        token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}/demos", request)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync($"/api/v1/teacher/classes/{OtherClassId}/demos", request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/v1/teacher/classes/{classId}/demos",
                request with { ContentType = "video/x-msvideo" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/v1/teacher/classes/{classId}/demos",
                request with { FileSizeBytes = long.MaxValue })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/v1/teacher/classes/{classId}/demos",
                request with { RightsDeclared = false })).StatusCode);
        var created = await client.PostAsJsonAsync($"/api/v1/teacher/classes/{classId}/demos", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var demo = (await created.Content.ReadFromJsonAsync<CreateDemoResponse>())!;
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsync($"/api/v1/teacher/demos/{demo.Id}/complete-upload", null)).StatusCode);
        var bytes = new byte[] { 0, 0, 0, 12, (byte)'f', (byte)'t', (byte)'y', (byte)'p',
            (byte)'i', (byte)'s', (byte)'o', (byte)'m' };
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        var uploaded = await client.PutAsync(demo.UploadPath, content);
        Assert.True(uploaded.StatusCode == HttpStatusCode.NoContent,
            $"Upload returned {uploaded.StatusCode}: {await uploaded.Content.ReadAsStringAsync()}");
        var completed = await client.PostAsync($"/api/v1/teacher/demos/{demo.Id}/complete-upload", null);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        var completion = (await completed.Content.ReadFromJsonAsync<CompleteDemoResponse>())!;
        Assert.Equal("Processing", completion.ProcessingStatus);
        Assert.Equal(demo.Id, completion.Demo.Id);
        Assert.Equal(classId, completion.Demo.ClassOfferingId);
        Assert.Equal(request.Title, completion.Demo.Title);
        Assert.Null(completion.Demo.PublishedAtUtc);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsync($"/api/v1/teacher/demos/{demo.Id}/complete-upload", null)).StatusCode);
        var malformedCreated = await client.PostAsJsonAsync($"/api/v1/teacher/classes/{classId}/demos", request);
        var malformed = (await malformedCreated.Content.ReadFromJsonAsync<CreateDemoResponse>())!;
        using var badContent = new ByteArrayContent(new byte[12]);
        badContent.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync(malformed.UploadPath, badContent)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsync($"/api/v1/teacher/demos/{malformed.Id}/complete-upload", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Empty((await client.GetFromJsonAsync<PublicDemoVideoDto[]>($"/api/v1/classes/{classId}/demos"))!);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/demos/{demo.Id}/playback")).StatusCode);
        using var check = host.Services.CreateScope();
        var persisted = await check.ServiceProvider.GetRequiredService<URGuruDbContext>()
            .DemoVideos.SingleAsync(d => d.Id == demo.Id);
        Assert.Equal(DemoVideoModerationStatus.Pending, persisted.ModerationStatus);
        Assert.Null(persisted.PublishedAtUtc);
        persisted.ProcessingStatus = DemoVideoProcessingStatus.Ready; // Simulate future scanner/transcoder.
        persisted.ModerationStatus = DemoVideoModerationStatus.Approved; // Simulate separate admin review.
        persisted.PublishedAtUtc = DateTimeOffset.UtcNow;
        await check.ServiceProvider.GetRequiredService<URGuruDbContext>().SaveChangesAsync();
        var listed = await client.GetAsync($"/api/v1/classes/{classId}/demos");
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        Assert.True(listed.Headers.CacheControl?.NoStore);
        var listJson = await listed.Content.ReadAsStringAsync();
        Assert.Contains("Intro", listJson);
        Assert.DoesNotContain("rightsEvidence", listJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secureStorageKey", listJson, StringComparison.OrdinalIgnoreCase);
        var playback = await client.GetAsync($"/api/v1/demos/{demo.Id}/playback");
        Assert.Equal(HttpStatusCode.OK, playback.StatusCode);
        Assert.True(playback.Headers.CacheControl?.NoStore);
        var reference = (await playback.Content.ReadFromJsonAsync<PlaybackResponse>())!;
        Assert.DoesNotContain(persisted.SecureStorageKey, reference.Url);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(reference.Url)).StatusCode);
        var expiredToken = check.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("demo-playback-v1").ToTimeLimitedDataProtector()
            .Protect(demo.Id.ToString("N"), DateTimeOffset.UtcNow.AddSeconds(-1));
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/demos/{demo.Id}/stream?token={Uri.EscapeDataString(expiredToken)}")).StatusCode);
        persisted.ModerationStatus = DemoVideoModerationStatus.Withdrawn;
        await check.ServiceProvider.GetRequiredService<URGuruDbContext>().SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(reference.Url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/demos/{demo.Id}/playback")).StatusCode);
        var after = check.ServiceProvider.GetRequiredService<URGuruDbContext>();
        Assert.Equal(0, await after.Enrollments.CountAsync());
        Assert.Equal(0, await after.BatchSeatReservations.CountAsync());
        Assert.Equal(0, await after.Orders.CountAsync());
        Assert.Equal(0, await after.Payments.CountAsync());
    }
}
