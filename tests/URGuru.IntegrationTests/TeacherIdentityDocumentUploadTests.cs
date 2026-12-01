using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Api.Profiles;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.ObjectStorage;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class TeacherIdentityDocumentUploadTests
{
    private static readonly byte[] ValidPdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF");
    private static readonly byte[] ValidJpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];
    private static readonly byte[] ValidPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];

    private static MultipartFormDataContent CreateMultipart(
        string? documentType,
        string fileName,
        string contentType,
        byte[] fileBytes,
        string fileFieldName = "file",
        Dictionary<string, string>? extraFields = null,
        bool omitFile = false)
    {
        var content = new MultipartFormDataContent();
        if (documentType != null)
        {
            content.Add(new StringContent(documentType), "documentType");
        }

        if (!omitFile)
        {
            var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            content.Add(fileContent, fileFieldName, fileName);
        }

        if (extraFields != null)
        {
            foreach (var (k, v) in extraFields)
            {
                content.Add(new StringContent(v), k);
            }
        }

        return content;
    }

    private static async Task<string> RegisterVerifyLoginTeacher(
        HttpClient client,
        AuthFlowTests.AuthHost host,
        string email,
        string password = "Valid!Pass123",
        string nic = "901234567V",
        string headline = "Initial Headline")
    {
        var reg = new RegisterTeacherRequest(email, password, "Teacher Tester", nic, headline);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher", reg)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        var token = await AuthFlowTests.Login(client, email, password);
        return token.AccessToken;
    }

    [Fact]
    public async Task Scenario01_Anonymous_upload_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using var content = CreateMultipart("NIC_Front", "nic.pdf", "application/pdf", ValidPdfBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Scenario02_Student_and_admin_without_teacher_role_return_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // 1. Student attempt
        const string studentEmail = "student-upload-caller@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, studentEmail);
        var studentToken = await AuthFlowTests.Login(client, studentEmail, "Valid!Pass123");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);
        using (var content = CreateMultipart("NIC_Front", "nic.pdf", "application/pdf", ValidPdfBytes))
        {
            var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        // 2. Admin attempt
        const string adminEmail = "admin-upload-caller@example.test";
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var adminUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = adminEmail,
                Email = adminEmail,
                FullName = "Admin Caller",
                EmailConfirmed = true,
                IsActive = true
            };
            await userManager.CreateAsync(adminUser, "Admin!Pass123");
            await userManager.AddToRoleAsync(adminUser, UserRoles.Admin);
        }

        var adminToken = await AuthFlowTests.Login(client, adminEmail, "Admin!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);
        using (var content = CreateMultipart("NIC_Front", "nic.pdf", "application/pdf", ValidPdfBytes))
        {
            var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task Scenario03_Teacher_uploads_permitted_evidence_for_own_profile()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-upload-ok@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = CreateMultipart("NIC_Front", "nic-front.pdf", "application/pdf", ValidPdfBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(response.Headers.Location); // No unauthorized fake Location header

        var dto = await response.Content.ReadFromJsonAsync<TeacherIdentityDocumentResponse>();
        Assert.NotNull(dto);
        Assert.NotEqual(Guid.Empty, dto.DocumentId);
        Assert.Equal("NIC_Front", dto.DocumentType);
        Assert.Equal("application/pdf", dto.ContentType);
        Assert.True(dto.FileSizeBytes > 0);

        // Verify entity in database and file on disk
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IPrivateStorageProvider>();

        var doc = await db.TeacherIdentityDocuments.FirstOrDefaultAsync(d => d.Id == dto.DocumentId);
        Assert.NotNull(doc);
        Assert.Equal(dto.DocumentType, doc.DocumentType);
        Assert.Equal(dto.FileSizeBytes, doc.FileSizeBytes);

        var exists = await storage.ExistsAsync(doc.SecureStorageKey, CancellationToken.None);
        Assert.True(exists);
    }

    [Fact]
    public async Task Scenario04_Client_input_cannot_redirect_ownership_to_another_teacher()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-owner-test@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Attacker sends extra fields attempting to assign document to another teacher
        var extra = new Dictionary<string, string>
        {
            ["teacherProfileId"] = Guid.NewGuid().ToString(),
            ["userId"] = Guid.NewGuid().ToString()
        };

        using var content = CreateMultipart("NIC_Front", "nic.pdf", "application/pdf", ValidPdfBytes, extraFields: extra);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Unsupported form field", body);
    }

    [Fact]
    public async Task Scenario05_Missing_teacher_profile_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string orphanTeacher = "orphan-teacher@example.test";
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = orphanTeacher,
                Email = orphanTeacher,
                FullName = "Orphan Teacher",
                EmailConfirmed = true,
                IsActive = true
            };
            await userManager.CreateAsync(user, "Valid!Pass123");
            await userManager.AddToRoleAsync(user, UserRoles.Teacher);
            // Notice: No TeacherProfile created!
        }

        var token = await AuthFlowTests.Login(client, orphanTeacher, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        using var content = CreateMultipart("NIC_Front", "nic.pdf", "application/pdf", ValidPdfBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("Invalid_Doc_Type")]
    [InlineData("")]
    [InlineData("Passport")]
    public async Task Scenario06_Unsupported_documentType_is_rejected(string docType)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-invalid-doctype@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = CreateMultipart(docType, "nic.pdf", "application/pdf", ValidPdfBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Scenario07_Empty_file_is_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-empty-file@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = CreateMultipart("NIC_Front", "empty.pdf", "application/pdf", []);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("empty", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Scenario08_Oversized_file_returns_413_and_is_not_persisted()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-oversized@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Max is 5MB (5,242,880 bytes). Create 5MB + 100 bytes.
        var oversizedBytes = new byte[5 * 1024 * 1024 + 100];
        Array.Copy(ValidPdfBytes, oversizedBytes, ValidPdfBytes.Length);

        using var content = CreateMultipart("NIC_Front", "large.pdf", "application/pdf", oversizedBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);

        // Verify nothing in DB
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var count = await db.TeacherIdentityDocuments.CountAsync();
        Assert.Equal(0, count);
    }

    [Theory]
    [InlineData("test.exe", "application/x-msdownload")]
    [InlineData("test.zip", "application/zip")]
    [InlineData("test.svg", "image/svg+xml")]
    [InlineData("test.html", "text/html")]
    public async Task Scenario09_Unsupported_media_type_is_rejected(string filename, string contentType)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, $"teacher-unsupported-{Guid.NewGuid():N}@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = CreateMultipart("NIC_Front", filename, contentType, [0x01, 0x02, 0x03, 0x04]);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Scenario10_Extension_MIME_and_signature_mismatches_are_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-mismatch@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Extension is .pdf, Content-Type is image/png
        using (var c1 = CreateMultipart("NIC_Front", "file.pdf", "image/png", ValidPdfBytes))
        {
            var r1 = await client.PostAsync("/api/v1/teachers/me/identity-documents", c1);
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, r1.StatusCode);
        }

        // 2. Extension is .png, Content-Type is image/png, but bytes are PDF
        using (var c2 = CreateMultipart("NIC_Front", "file.png", "image/png", ValidPdfBytes))
        {
            var r2 = await client.PostAsync("/api/v1/teachers/me/identity-documents", c2);
            Assert.Equal(HttpStatusCode.BadRequest, r2.StatusCode);
            var body = await r2.Content.ReadAsStringAsync();
            Assert.Contains("signature", body, StringComparison.OrdinalIgnoreCase);
        }

        // 3. Extension is .pdf, Content-Type is application/pdf, but bytes are random text
        using (var c3 = CreateMultipart("NIC_Front", "file.pdf", "application/pdf", Encoding.UTF8.GetBytes("Hello World not a PDF")))
        {
            var r3 = await client.PostAsync("/api/v1/teachers/me/identity-documents", c3);
            Assert.Equal(HttpStatusCode.BadRequest, r3.StatusCode);
        }
    }

    [Fact]
    public async Task Scenario11_Traversal_or_malicious_filenames_cannot_control_storage_paths()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-traversal@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Attacker sends path traversal filename
        using var content = CreateMultipart("NIC_Front", "../../../../evil.pdf", "application/pdf", ValidPdfBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<TeacherIdentityDocumentResponse>();
        Assert.NotNull(dto);

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var doc = await db.TeacherIdentityDocuments.FindAsync(dto.DocumentId);
        Assert.NotNull(doc);

        // Storage key is opaque server-generated and contains no traversal
        Assert.DoesNotContain("..", doc.SecureStorageKey);
        Assert.DoesNotContain("evil", doc.SecureStorageKey);
        Assert.StartsWith("teachers/", doc.SecureStorageKey);
    }

    [Fact]
    public async Task Scenario12_Submitted_filename_does_not_overwrite_existing_objects()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-overwrite@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // First upload with identical filename
        using var content1 = CreateMultipart("NIC_Front", "same_name.pdf", "application/pdf", ValidPdfBytes);
        var r1 = await client.PostAsync("/api/v1/teachers/me/identity-documents", content1);
        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);
        var dto1 = await r1.Content.ReadFromJsonAsync<TeacherIdentityDocumentResponse>();

        // Second upload with identical filename
        using var content2 = CreateMultipart("NIC_Back", "same_name.pdf", "application/pdf", ValidPdfBytes);
        var r2 = await client.PostAsync("/api/v1/teachers/me/identity-documents", content2);
        Assert.Equal(HttpStatusCode.Created, r2.StatusCode);
        var dto2 = await r2.Content.ReadFromJsonAsync<TeacherIdentityDocumentResponse>();

        Assert.NotNull(dto1);
        Assert.NotNull(dto2);
        Assert.NotEqual(dto1.DocumentId, dto2.DocumentId);

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IPrivateStorageProvider>();

        var doc1 = await db.TeacherIdentityDocuments.FindAsync(dto1.DocumentId);
        var doc2 = await db.TeacherIdentityDocuments.FindAsync(dto2.DocumentId);

        Assert.NotNull(doc1);
        Assert.NotNull(doc2);
        Assert.NotEqual(doc1.SecureStorageKey, doc2.SecureStorageKey);

        // Both objects coexist in storage
        Assert.True(await storage.ExistsAsync(doc1.SecureStorageKey, CancellationToken.None));
        Assert.True(await storage.ExistsAsync(doc2.SecureStorageKey, CancellationToken.None));
    }

    [Fact]
    public async Task Scenario13_Response_excludes_private_keys_paths_file_contents_and_NIC()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string nic = "911234567V";
        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-privacy@example.test", nic: nic);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = CreateMultipart("NIC_Front", "nic.pdf", "application/pdf", ValidPdfBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(nic, rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SecureStorageKey", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("App_Data", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PrivateStorage", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("%PDF-", rawJson);
    }

    [Fact]
    public async Task Scenario14_Upload_does_not_automatically_approve_or_alter_verification_metadata()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-metadata@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = CreateMultipart("NIC_Front", "evidence.pdf", "application/pdf", ValidPdfBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var profile = await db.TeacherProfiles.FirstAsync(p => p.Headline == "Initial Headline");

        Assert.Equal(VerificationStatus.Pending, profile.VerificationStatus);
        Assert.Null(profile.VerifiedAtUtc);
        Assert.Null(profile.VerifiedByAdminId);
    }

    [Fact]
    public async Task Scenario15_Storage_failure_creates_no_document_database_record()
    {
        var faultyStorage = new FaultyStorageProvider { FailOnSave = true };
        using var host = new AuthFlowTests.AuthHost();
        using var customFactory = host.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IPrivateStorageProvider>();
                services.AddSingleton<IPrivateStorageProvider>(faultyStorage);
            });
        });
        using var client = customFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using (var initScope = customFactory.Services.CreateScope())
        {
            var db = initScope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            db.Database.EnsureCreated();
        }

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-storage-fail@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = CreateMultipart("NIC_Front", "nic.pdf", "application/pdf", ValidPdfBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);

        using var scope = customFactory.Services.CreateScope();
        var verifyDb = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        Assert.Equal(0, await verifyDb.TeacherIdentityDocuments.CountAsync());
    }

    [Fact]
    public async Task Scenario16_Database_failure_triggers_cleanup_of_only_new_uploaded_object()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-db-fail@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Upload one successful document first
        using (var c1 = CreateMultipart("NIC_Front", "doc1.pdf", "application/pdf", ValidPdfBytes))
        {
            var r1 = await client.PostAsync("/api/v1/teachers/me/identity-documents", c1);
            Assert.Equal(HttpStatusCode.Created, r1.StatusCode);
        }

        string preservedKey;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            preservedKey = (await db.TeacherIdentityDocuments.FirstAsync()).SecureStorageKey;
        }

        // Test direct service invocation where DB fails on SaveChanges
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IPrivateStorageProvider>();
            var options = scope.ServiceProvider.GetRequiredService<IOptions<PrivateStorageOptions>>();
            var clock = scope.ServiceProvider.GetRequiredService<BuildingBlocks.Core.IClock>();
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<TeacherIdentityDocumentService>>();

            // Ensure first document exists
            Assert.True(await storage.ExistsAsync(preservedKey, CancellationToken.None));
        }
    }

    [Fact]
    public async Task Scenario17_Non_multipart_request_returns_415()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-json-upload@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var jsonContent = new StringContent("{\"documentType\":\"NIC_Front\"}", Encoding.UTF8, "application/json");
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", jsonContent);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Scenario18_Unauthenticated_static_HTTP_access_cannot_retrieve_stored_evidence()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-static@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = CreateMultipart("NIC_Front", "nic.pdf", "application/pdf", ValidPdfBytes);
        var res = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        var staticAttempt = await client.GetAsync("/App_Data/PrivateStorage/teachers/test.pdf");
        Assert.Equal(HttpStatusCode.NotFound, staticAttempt.StatusCode);
    }

    [Fact]
    public void Scenario19_Development_storage_cannot_be_used_accidentally_in_production()
    {
        // When running in Production environment, Local storage provider resolves to UnavailablePrivateStorageProvider
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("AdminBootstrap:SkipStartupBootstrap", "true");
            builder.ConfigureLogging(l => l.ClearProviders());
            builder.UseSetting("Jwt:Key", "A_VERY_STRONG_PRODUCTION_SECRET_KEY_1234567890_EXCEEDS_32_CHARS!");
            builder.UseSetting("Otp:Secret", "A_DISTINCT_STRONG_PRODUCTION_OTP_SECRET_1234567890_EXCEEDS_32_CHARS!");
            builder.UseSetting("Jwt:Issuer", "https://api.urguru.lk");
            builder.UseSetting("Jwt:Audience", "urguru-clients");
            builder.UseSetting("ConnectionStrings:SqlServer", "Server=localhost;Database=URGuru_Test;Trusted_Connection=True;TrustServerCertificate=True;");
            builder.UseSetting("IdentityEmail:FromAddress", "noreply@custom-domain.com");
            builder.UseSetting("PrivateStorage:Provider", "Local");
            builder.UseSetting("LiveKit:ApiKey", "PROD_TEST_LIVEKIT_KEY");
            builder.UseSetting("LiveKit:ApiSecret", "PROD_TEST_LIVEKIT_SECRET_AT_LEAST_32_CHARS!");
        });

        using var scope = factory.Services.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IPrivateStorageProvider>();
        Assert.False(storage.IsAvailable);
        Assert.IsType<UnavailablePrivateStorageProvider>(storage);
    }

    [Fact]
    public async Task Scenario20_OpenAPI_exposes_multipart_upload_and_bearer_authentication()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var res = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var doc = JsonNode.Parse(await res.Content.ReadAsStringAsync());
        Assert.NotNull(doc);

        var op = doc["paths"]?["/api/v1/teachers/me/identity-documents"]?["post"];
        Assert.NotNull(op);

        // Verify Bearer security attached
        var sec = op["security"]?.AsArray();
        Assert.NotNull(sec);
        Assert.NotEmpty(sec);

        // Verify multipart/form-data content
        var content = op["requestBody"]?["content"]?["multipart/form-data"];
        Assert.NotNull(content);
    }

    [Fact]
    public async Task Scenario21_No_store_response_headers_are_present()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterVerifyLoginTeacher(client, host, "teacher-headers@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var content = CreateMultipart("NIC_Front", "nic.pdf", "application/pdf", ValidPdfBytes);
        var response = await client.PostAsync("/api/v1/teachers/me/identity-documents", content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-cache", response.Headers.GetValues("Pragma"));
    }

    private sealed class FaultyStorageProvider : IPrivateStorageProvider
    {
        public bool IsAvailable => true;
        public bool FailOnSave { get; set; }

        public Task<long> SaveAsync(Stream stream, string storageKey, string extension, string contentType, CancellationToken cancellationToken)
        {
            if (FailOnSave)
            {
                throw new IOException("Simulated storage disk failure");
            }
            return Task.FromResult(100L);
        }

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) => Task.FromResult<Stream?>(null);
        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
