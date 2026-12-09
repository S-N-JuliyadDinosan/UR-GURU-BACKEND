using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Api.Resources;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.LearningResources.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class CatalogResourceTests
{
    private static readonly byte[] ValidPdfV1 = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj << /Title (V1) >> endobj\n%%EOF");
    private static readonly byte[] ValidPdfV2 = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj << /Title (V2) >> endobj\n%%EOF");

    private sealed class Setup : IDisposable
    {
        public AuthFlowTests.AuthHost Host { get; } = new();
        public HttpClient Admin { get; }
        public HttpClient Student { get; }
        public Guid PhysicsId { get; } = Guid.NewGuid();
        public Guid ChemistryId { get; } = Guid.NewGuid();

        public Setup()
        {
            Admin = Host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            Student = Host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        }

        public async Task Initialize()
        {
            using (var scope = Host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

                if (!await roles.RoleExistsAsync(UserRoles.Admin))
                    await roles.CreateAsync(new ApplicationRole { Id = Guid.NewGuid(), Name = UserRoles.Admin });

                var adminUser = new ApplicationUser
                {
                    Id = Guid.NewGuid(),
                    Email = "catalog.admin@example.test",
                    UserName = "catalog.admin@example.test",
                    FullName = "Catalog Admin",
                    EmailConfirmed = true,
                    IsActive = true
                };
                var created = await users.CreateAsync(adminUser, "Catalog!Admin123");
                if (!created.Succeeded)
                    throw new InvalidOperationException(string.Join(", ", created.Errors.Select(e => e.Description)));
                await users.AddToRoleAsync(adminUser, UserRoles.Admin);

                db.Subjects.AddRange(
                    new Subject { Id = PhysicsId, Code = "PHY-CAT", Name = "Physics", IsActive = true },
                    new Subject { Id = ChemistryId, Code = "CHE-CAT", Name = "Chemistry", IsActive = true });
                await db.SaveChangesAsync();
            }

            var adminToken = await AuthFlowTests.Login(Admin, "catalog.admin@example.test", "Catalog!Admin123");
            Admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);

            await AuthFlowTests.RegisterAndVerify(Student, Host, "catalog.student@example.test");
            var studentToken = await AuthFlowTests.Login(Student, "catalog.student@example.test", "Valid!Pass123");
            Student.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);
        }

        public void Dispose()
        {
            Admin.Dispose();
            Student.Dispose();
            Host.Dispose();
        }
    }

    [Fact]
    public async Task Student_cannot_access_admin_catalog_endpoints()
    {
        using var s = new Setup();
        await s.Initialize();

        var listRes = await s.Student.GetAsync("/api/v1/admin/resources");
        Assert.Equal(HttpStatusCode.Forbidden, listRes.StatusCode);

        var createRes = await s.Student.PostAsJsonAsync("/api/v1/admin/resources", new CatalogResourceEndpoints.CatalogResourceUpsertRequest(
            "Unauthorized Book", "ResourceBook", s.PhysicsId, "English", "NIE", null, null, null, "ExternalUrl", "https://nie.lk/book.pdf", null));
        Assert.Equal(HttpStatusCode.Forbidden, createRes.StatusCode);
    }

    [Fact]
    public async Task Draft_unpublished_archived_stay_hidden_and_published_filters_work()
    {
        using var s = new Setup();
        await s.Initialize();

        // Create external resource as Draft
        var createRes = await s.Admin.PostAsJsonAsync("/api/v1/admin/resources", new CatalogResourceEndpoints.CatalogResourceUpsertRequest(
            "A/L Physics Resource Book",
            "ResourceBook",
            s.PhysicsId,
            "Tamil",
            "National Institute of Education",
            "Official NIE A/L Physics resource book",
            "Units 1-5",
            "2024 Syllabus",
            "ExternalUrl",
            "https://nie.lk/physics-tamil.pdf",
            null));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<CatalogResourceEndpoints.AdminCatalogResourceDto>();
        Assert.NotNull(created);
        Assert.Equal("Draft", created!.Status);

        // Draft must not appear in student catalog
        var studentEmpty = await s.Student.GetFromJsonAsync<CatalogResourceEndpoints.CatalogResourcePageResponse<CatalogResourceEndpoints.StudentCatalogResourceDto>>(
            "/api/v1/resources/catalog?category=ResourceBook");
        Assert.NotNull(studentEmpty);
        Assert.Empty(studentEmpty!.Items);

        // Create second resource (SubjectNote, Chemistry, Sinhala) and publish both
        var createNoteRes = await s.Admin.PostAsJsonAsync("/api/v1/admin/resources", new CatalogResourceEndpoints.CatalogResourceUpsertRequest(
            "Organic Chemistry Summary",
            "SubjectNote",
            s.ChemistryId,
            "Sinhala",
            "UR GURU Academic Team",
            "Concise reaction pathways",
            "Unit 12",
            "2025",
            "ExternalUrl",
            "https://nie.lk/chem-note",
            null));
        var createdNote = await createNoteRes.Content.ReadFromJsonAsync<CatalogResourceEndpoints.AdminCatalogResourceDto>();
        Assert.NotNull(createdNote);

        var pub1 = await s.Admin.PatchAsJsonAsync($"/api/v1/admin/resources/{created.Id}/status",
            new CatalogResourceEndpoints.CatalogResourceStatusRequest("Published"));
        Assert.Equal(HttpStatusCode.OK, pub1.StatusCode);

        var pub2 = await s.Admin.PatchAsJsonAsync($"/api/v1/admin/resources/{createdNote!.Id}/status",
            new CatalogResourceEndpoints.CatalogResourceStatusRequest("Published"));
        Assert.Equal(HttpStatusCode.OK, pub2.StatusCode);

        // Filter by category & medium & search
        var books = await s.Student.GetFromJsonAsync<CatalogResourceEndpoints.CatalogResourcePageResponse<CatalogResourceEndpoints.StudentCatalogResourceDto>>(
            $"/api/v1/resources/catalog?category=ResourceBook&subjectId={s.PhysicsId}&medium=Tamil&search=NIE");
        Assert.NotNull(books);
        Assert.Single(books!.Items);
        Assert.Equal("A/L Physics Resource Book", books.Items[0].Title);
        Assert.Equal("Physics", books.Items[0].SubjectName);
        Assert.Equal("https://nie.lk/physics-tamil.pdf", books.Items[0].ExternalUrl);

        // Unpublish first resource -> disappears from student catalog immediately
        var unpub = await s.Admin.PatchAsJsonAsync($"/api/v1/admin/resources/{created.Id}/status",
            new CatalogResourceEndpoints.CatalogResourceStatusRequest("Unpublished"));
        Assert.Equal(HttpStatusCode.OK, unpub.StatusCode);

        var booksAfterUnpublish = await s.Student.GetFromJsonAsync<CatalogResourceEndpoints.CatalogResourcePageResponse<CatalogResourceEndpoints.StudentCatalogResourceDto>>(
            "/api/v1/resources/catalog?category=ResourceBook");
        Assert.Empty(booksAfterUnpublish!.Items);
    }

    [Fact]
    public async Task Pdf_upload_validation_authenticated_view_and_safe_replacement_work_and_record_audits()
    {
        using var s = new Setup();
        await s.Initialize();

        var createRes = await s.Admin.PostAsJsonAsync("/api/v1/admin/resources", new CatalogResourceEndpoints.CatalogResourceUpsertRequest(
            "Mechanics Short Notes",
            "ShortNote",
            s.PhysicsId,
            "English",
            "UR GURU Editorial",
            "Quick revision equations",
            "Units 1-3",
            "2025",
            "UploadedPdf",
            null,
            "Original UR GURU authored notes"));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<CatalogResourceEndpoints.AdminCatalogResourceDto>();
        Assert.NotNull(created);

        // Cannot publish UploadedPdf before uploading a valid PDF
        var prematurePublish = await s.Admin.PatchAsJsonAsync($"/api/v1/admin/resources/{created!.Id}/status",
            new CatalogResourceEndpoints.CatalogResourceStatusRequest("Published"));
        Assert.Equal(HttpStatusCode.BadRequest, prematurePublish.StatusCode);

        // Reject invalid non-PDF file signature
        using (var invalidForm = new MultipartFormDataContent())
        {
            var badBytes = new ByteArrayContent(Encoding.ASCII.GetBytes("NOT-A-PDF-HEADER"));
            invalidForm.Add(badBytes, "file", "fake.pdf");
            var badUpload = await s.Admin.PostAsync($"/api/v1/admin/resources/{created.Id}/file", invalidForm);
            Assert.Equal(HttpStatusCode.BadRequest, badUpload.StatusCode);
        }

        // Upload valid PDF v1
        using (var validForm = new MultipartFormDataContent())
        {
            var pdfBytes = new ByteArrayContent(ValidPdfV1);
            pdfBytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            validForm.Add(pdfBytes, "file", "mechanics-v1.pdf");
            var goodUpload = await s.Admin.PostAsync($"/api/v1/admin/resources/{created.Id}/file", validForm);
            Assert.Equal(HttpStatusCode.OK, goodUpload.StatusCode);
            var uploadedDto = await goodUpload.Content.ReadFromJsonAsync<CatalogResourceEndpoints.AdminCatalogResourceDto>();
            Assert.True(uploadedDto!.HasUploadedPdf);
            Assert.Equal(1, uploadedDto.Version);
        }

        var catalogPath = $"/api/v1/resources/catalog/{created.Id}";
        var viewPath = $"{catalogPath}/view";
        var draftView = await s.Student.GetAsync(viewPath);
        Assert.Equal(HttpStatusCode.NotFound, draftView.StatusCode);

        // Published PDFs can be viewed by signed-in users.
        var publishRes = await s.Admin.PatchAsJsonAsync($"/api/v1/admin/resources/{created.Id}/status",
            new CatalogResourceEndpoints.CatalogResourceStatusRequest("Published"));
        Assert.Equal(HttpStatusCode.OK, publishRes.StatusCode);

        using var anonymous = s.Host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(viewPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Student.GetAsync($"{catalogPath}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"{catalogPath}/file?token=old")).StatusCode);

        var fileRes = await s.Student.GetAsync($"{viewPath}?download=true");
        Assert.Equal(HttpStatusCode.OK, fileRes.StatusCode);
        Assert.Equal("application/pdf", fileRes.Content.Headers.ContentType?.MediaType);
        Assert.Null(fileRes.Content.Headers.ContentDisposition);
        Assert.Equal("no-store", fileRes.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", fileRes.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(ValidPdfV1, await fileRes.Content.ReadAsByteArrayAsync());

        // Attempt failed replacement while published -> v1 remains intact
        using (var failedReplace = new MultipartFormDataContent())
        {
            failedReplace.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("BAD!")), "file", "broken.pdf");
            var failedRes = await s.Admin.PostAsync($"/api/v1/admin/resources/{created.Id}/file", failedReplace);
            Assert.Equal(HttpStatusCode.BadRequest, failedRes.StatusCode);
        }

        var stillV1 = await s.Student.GetAsync(viewPath);
        Assert.Equal(ValidPdfV1, await stillV1.Content.ReadAsByteArrayAsync());

        // Replace with valid v2 -> version increments and v2 streams
        using (var v2Replace = new MultipartFormDataContent())
        {
            var pdf2 = new ByteArrayContent(ValidPdfV2);
            pdf2.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            v2Replace.Add(pdf2, "file", "mechanics-v2.pdf");
            var okReplace = await s.Admin.PostAsync($"/api/v1/admin/resources/{created.Id}/file", v2Replace);
            Assert.Equal(HttpStatusCode.OK, okReplace.StatusCode);
            var replacedDto = await okReplace.Content.ReadFromJsonAsync<CatalogResourceEndpoints.AdminCatalogResourceDto>();
            Assert.Equal(2, replacedDto!.Version);
        }

        var fileV2 = await s.Student.GetAsync(viewPath);
        Assert.Equal(ValidPdfV2, await fileV2.Content.ReadAsByteArrayAsync());

        var unpublish = await s.Admin.PatchAsJsonAsync($"/api/v1/admin/resources/{created.Id}/status",
            new CatalogResourceEndpoints.CatalogResourceStatusRequest("Unpublished"));
        Assert.Equal(HttpStatusCode.OK, unpublish.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Student.GetAsync(viewPath)).StatusCode);

        using var scope = s.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var auditActions = await db.AuditLogs
            .Where(a => a.EntityId == created.Id.ToString())
            .Select(a => a.ActionType)
            .ToListAsync();
        Assert.Contains("CatalogResourceCreated", auditActions);
        Assert.Contains("CatalogResourceFileUploaded", auditActions);
        Assert.Contains("CatalogResourceStatusChanged", auditActions);
    }
}
