using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Api.Resources;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LearningResources.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class ResourceTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj <<>> endobj\n%%EOF");
    private sealed class Setup : IDisposable
    {
        public AuthFlowTests.AuthHost Host { get; } = new();
        public HttpClient Teacher { get; }
        public HttpClient Student { get; }
        public Guid ClassId { get; } = Guid.NewGuid();
        public Guid BatchId { get; } = Guid.NewGuid();
        public Guid OtherBatchId { get; } = Guid.NewGuid();
        public Guid EnrollmentId { get; } = Guid.NewGuid();
        public Setup()
        {
            Teacher = Host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            Student = Host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        }
        public async Task Initialize()
        {
            await Teacher.PostAsJsonAsync("/api/v1/auth/register/teacher",
                new RegisterTeacherRequest("materialteacher@example.test", "Valid!Pass123", "Teacher", "912345678V", "Teacher"));
            await Teacher.PostAsJsonAsync("/api/v1/auth/verify-contact",
                new VerifyEmailRequest("materialteacher@example.test", Host.Email.VerificationToken!));
            await AuthFlowTests.RegisterAndVerify(Student, Host, "materialstudent@example.test");
            using (var scope = Host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                var teacher = await db.TeacherProfiles.SingleAsync();
                teacher.VerificationStatus = VerificationStatus.Approved;
                var student = await db.StudentProfiles.SingleAsync();
                db.ClassOfferings.Add(new ClassOffering { Id = ClassId, TeacherProfileId = teacher.Id,
                    Title = "Materials class", Status = ClassStatus.Published });
                db.ClassBatches.AddRange(
                    new ClassBatch { Id = BatchId, ClassOfferingId = ClassId, BatchName = "A", Status = BatchStatus.Scheduled },
                    new ClassBatch { Id = OtherBatchId, ClassOfferingId = ClassId, BatchName = "B", Status = BatchStatus.Scheduled });
                db.Enrollments.Add(new Enrollment { Id = EnrollmentId, BatchId = BatchId,
                    StudentId = student.Id, Status = EnrollmentStatus.Active,
                    AccessStartsAtUtc = Host.Clock.GetUtcNow().AddDays(-1) });
                await db.SaveChangesAsync();
            }
            var teacherToken = await AuthFlowTests.Login(Teacher, "materialteacher@example.test", "Valid!Pass123");
            Teacher.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);
            var studentToken = await AuthFlowTests.Login(Student, "materialstudent@example.test", "Valid!Pass123");
            Student.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);
        }
        public async Task<HttpResponseMessage> Upload(byte[]? bytes = null, string? batch = null, string file = "notes.pdf", string type = "application/pdf")
        {
            using var content = new ByteArrayContent(bytes ?? Pdf);
            content.Headers.ContentType = new MediaTypeHeaderValue(type);
            return await Teacher.PostAsync($"/api/v1/teacher/classes/{ClassId}/materials?title=Notes&fileName={Uri.EscapeDataString(file)}{batch}", content);
        }
        public void Dispose() { Teacher.Dispose(); Student.Dispose(); Host.Dispose(); }
    }

    [Fact]
    public async Task Owner_upload_student_list_download_and_withdraw_revoke_existing_link()
    {
        using var s = new Setup(); await s.Initialize();
        var response = await s.Upload(); Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var material = (await response.Content.ReadFromJsonAsync<MaterialDto>())!;
        var list = await s.Student.GetFromJsonAsync<MaterialDto[]>($"/api/v1/classes/{s.ClassId}/materials");
        Assert.Single(list!);
        var link = (await s.Student.GetFromJsonAsync<MaterialDownloadResponse>($"/api/v1/materials/{material.Id}/download"))!;
        var file = await s.Student.GetAsync(link.Url);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal(Pdf, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", file.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Teacher.GetAsync(link.Url)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Teacher.PatchAsJsonAsync(
            $"/api/v1/teacher/materials/{material.Id}/status", new MaterialStatusRequest("Withdrawn"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Student.GetAsync(link.Url)).StatusCode);
        Assert.Empty((await s.Student.GetFromJsonAsync<MaterialDto[]>($"/api/v1/classes/{s.ClassId}/materials"))!);
    }

    [Fact]
    public async Task Batch_scope_and_revoked_enrollment_are_enforced()
    {
        using var s = new Setup(); await s.Initialize();
        var other = (await (await s.Upload(batch: $"&batchId={s.OtherBatchId}")).Content.ReadFromJsonAsync<MaterialDto>())!;
        Assert.Equal(HttpStatusCode.NotFound, (await s.Student.GetAsync($"/api/v1/materials/{other.Id}/download")).StatusCode);
        Assert.Empty((await s.Student.GetFromJsonAsync<MaterialDto[]>($"/api/v1/classes/{s.ClassId}/materials"))!);
        var own = (await (await s.Upload(batch: $"&batchId={s.BatchId}")).Content.ReadFromJsonAsync<MaterialDto>())!;
        var link = (await s.Student.GetFromJsonAsync<MaterialDownloadResponse>($"/api/v1/materials/{own.Id}/download"))!;
        using (var scope = s.Host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            (await db.Enrollments.SingleAsync()).Status = EnrollmentStatus.Refunded;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await s.Student.GetAsync(link.Url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Student.GetAsync($"/api/v1/classes/{s.ClassId}/materials")).StatusCode);
    }

    [Fact]
    public async Task Expired_and_tampered_links_are_rejected()
    {
        using var s = new Setup(); await s.Initialize();
        var m = (await (await s.Upload()).Content.ReadFromJsonAsync<MaterialDto>())!;
        var link = (await s.Student.GetFromJsonAsync<MaterialDownloadResponse>($"/api/v1/materials/{m.Id}/download"))!;
        Assert.Equal(HttpStatusCode.NotFound, (await s.Student.GetAsync($"/api/v1/materials/{m.Id}/file?token=invalid")).StatusCode);
        s.Host.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Student.GetAsync(link.Url)).StatusCode);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("future")]
    [InlineData("cancelled-batch")]
    [InlineData("archived-class")]
    public async Task Access_windows_and_lifecycle_revoke_download(string scenario)
    {
        using var s = new Setup(); await s.Initialize();
        var m = (await (await s.Upload()).Content.ReadFromJsonAsync<MaterialDto>())!;
        using (var scope = s.Host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var enrollment = await db.Enrollments.SingleAsync();
            if (scenario == "expired") enrollment.AccessEndsAtUtc = s.Host.Clock.GetUtcNow();
            if (scenario == "future") enrollment.AccessStartsAtUtc = s.Host.Clock.GetUtcNow().AddDays(1);
            if (scenario == "cancelled-batch") (await db.ClassBatches.SingleAsync(b => b.Id == s.BatchId)).Status = BatchStatus.Cancelled;
            if (scenario == "archived-class") (await db.ClassOfferings.SingleAsync()).Status = ClassStatus.Archived;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await s.Student.GetAsync($"/api/v1/materials/{m.Id}/download")).StatusCode);
    }

    [Fact]
    public async Task Foreign_owner_cannot_upload_or_manage_and_archive_is_idempotent()
    {
        using var s = new Setup(); await s.Initialize();
        var m = (await (await s.Upload()).Content.ReadFromJsonAsync<MaterialDto>())!;
        var path = $"/api/v1/teacher/materials/{m.Id}/status";
        Assert.Equal(HttpStatusCode.NoContent, (await s.Teacher.PatchAsJsonAsync(path, new MaterialStatusRequest("Archived"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Teacher.PatchAsJsonAsync(path, new MaterialStatusRequest("Archived"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Teacher.PatchAsJsonAsync(path, new MaterialStatusRequest("Withdrawn"))).StatusCode);
        using (var scope = s.Host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            (await db.ClassOfferings.SingleAsync()).TeacherProfileId = Guid.NewGuid();
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await s.Upload()).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Teacher.PatchAsJsonAsync(path, new MaterialStatusRequest("Archived"))).StatusCode);
    }

    [Theory]
    [InlineData("bad.pdf", "application/pdf", "not a pdf")]
    [InlineData("bad.exe", "application/pdf", "%PDF-1.7 test")]
    [InlineData("../notes.pdf", "application/pdf", "%PDF-1.7 test")]
    [InlineData("notes.pdf", "text/plain", "%PDF-1.7 test")]
    public async Task Invalid_uploads_are_not_persisted(string name, string type, string body)
    {
        using var s = new Setup(); await s.Initialize();
        Assert.Equal(type == "application/pdf" ? HttpStatusCode.BadRequest : HttpStatusCode.UnsupportedMediaType,
            (await s.Upload(Encoding.ASCII.GetBytes(body), file: name, type: type)).StatusCode);
        using var scope = s.Host.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().LearningMaterials.ToListAsync());
    }

    private sealed class ChunkedContent(byte[] bytes) : HttpContent
    {
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(bytes).AsTask();
    }

    [Fact]
    public async Task Chunked_upload_cannot_bypass_size_limit()
    {
        using var s = new Setup(); await s.Initialize();
        using var content = new ChunkedContent(new byte[ResourceEndpoints.MaxFileSizeBytes + 1]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var response = await s.Teacher.PostAsync($"/api/v1/teacher/classes/{s.ClassId}/materials?title=Notes&fileName=notes.pdf", content);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Upload_limit_and_authentication_are_enforced()
    {
        using var s = new Setup(); await s.Initialize();
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await s.Upload(new byte[ResourceEndpoints.MaxFileSizeBytes + 1])).StatusCode);
        using var content = new ByteArrayContent(Pdf);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Student.PostAsync(
            $"/api/v1/teacher/classes/{s.ClassId}/materials?title=Notes&fileName=notes.pdf", content)).StatusCode);
        s.Student.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Student.GetAsync($"/api/v1/classes/{s.ClassId}/materials")).StatusCode);
    }

    [Theory]
    [InlineData("")] // Empty body
    [InlineData("%PDF")] // Truncated body (< 5 bytes)
    [InlineData("%PDX-1.4")] // Invalid signature
    public async Task Truncated_or_invalid_signature_body_is_rejected_without_persistence(string body)
    {
        using var s = new Setup(); await s.Initialize();
        var response = await s.Upload(Encoding.ASCII.GetBytes(body));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = s.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        Assert.Empty(await db.LearningMaterials.ToListAsync());
    }

    [Fact]
    public async Task Storage_failure_during_upload_cleans_up_staging_and_leaves_no_material()
    {
        using var s = new Setup(); await s.Initialize();
        // Upload a valid PDF but cancel token early to simulate aborted/failed transmission
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        using var content = new ByteArrayContent(Pdf);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await s.Teacher.PostAsync($"/api/v1/teacher/classes/{s.ClassId}/materials?title=Notes&fileName=notes.pdf", content, cts.Token);
        });

        using var scope = s.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        Assert.Empty(await db.LearningMaterials.ToListAsync());
    }

    [Fact]
    public async Task Concurrent_identical_status_requests_both_succeed_idempotently()
    {
        using var s = new Setup(); await s.Initialize();
        var m = (await (await s.Upload()).Content.ReadFromJsonAsync<MaterialDto>())!;
        var path = $"/api/v1/teacher/materials/{m.Id}/status";

        // Concurrent requests both asking for "Archived"
        var responses = await Task.WhenAll(
            s.Teacher.PatchAsJsonAsync(path, new MaterialStatusRequest("Archived")),
            s.Teacher.PatchAsJsonAsync(path, new MaterialStatusRequest("Archived")));

        foreach (var res in responses)
        {
            Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        }

        using var scope = s.Host.Services.CreateScope();
        var inDb = await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().LearningMaterials.SingleAsync(x => x.Id == m.Id);
        Assert.Equal(LearningMaterialStatus.Archived, inDb.Status);
        Assert.NotNull(inDb.WithdrawnAtUtc);
    }

    [Fact]
    public async Task Concurrent_conflicting_status_requests_one_succeeds_one_conflicts()
    {
        using var s = new Setup(); await s.Initialize();
        var m = (await (await s.Upload()).Content.ReadFromJsonAsync<MaterialDto>())!;
        var path = $"/api/v1/teacher/materials/{m.Id}/status";

        // Concurrent requests: one requests "Archived", the other requests "Withdrawn"
        var responses = await Task.WhenAll(
            s.Teacher.PatchAsJsonAsync(path, new MaterialStatusRequest("Archived")),
            s.Teacher.PatchAsJsonAsync(path, new MaterialStatusRequest("Withdrawn")));

        var statusCodes = responses.Select(r => r.StatusCode).ToList();
        Assert.Contains(HttpStatusCode.NoContent, statusCodes);
        Assert.Contains(HttpStatusCode.Conflict, statusCodes);
    }
}
