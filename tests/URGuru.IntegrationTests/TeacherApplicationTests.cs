using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.IO.Compression;
using System.Buffers.Binary;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Api.Profiles;
using URGuru.Modules.Catalog.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class TeacherApplicationTests
{
    private static readonly Guid SubjectId = Guid.Parse("c8bd032a-68dd-45ce-83b3-5a7e5f01715f");

    [Fact]
    public async Task Verified_teacher_with_invalid_nic_can_resume_replace_images_and_submit()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/teachers/me/application")).StatusCode);
        const string email = "stage-two@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher", new RegisterTeacherRequest(
            email, "Valid!Pass123", "Stage Two", "bad-nic", null,
            new DateOnly(1990, 1, 1), "0712345678", "Colombo"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/teachers/me/application/status")).StatusCode);
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var initial = await client.GetFromJsonAsync<TeacherApplicationResponse>("/api/v1/teachers/me/application");
        Assert.Equal("Invalid NIC number", initial!.NicWarning);
        Assert.Equal("Incomplete", initial.Stage);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsync("/api/v1/teachers/me/application/submit", null)).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var streamId = Guid.NewGuid();
            db.Streams.Add(new URGuru.Modules.Catalog.Domain.Stream { Id = streamId, Code = "BIO", Name = "Biological Science" });
            db.Subjects.Add(new Subject { Id = SubjectId, Code = "BIO", Name = "Biology" });
            db.StreamSubjects.Add(new StreamSubject { StreamId = streamId, SubjectId = SubjectId });
            await db.SaveChangesAsync();
        }
        var draft = await client.PutAsJsonAsync("/api/v1/teachers/me/application",
            new SaveTeacherApplicationRequest("Tutor", 3, 6, [SubjectId], "Tamil"));
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        Assert.Equal("Draft", (await draft.Content.ReadFromJsonAsync<TeacherApplicationResponse>())!.Stage);
        var resumed = await client.GetFromJsonAsync<TeacherApplicationResponse>("/api/v1/teachers/me/application/status");
        Assert.Equal(42, resumed!.ExperienceYears * 12 + resumed.ExperienceAdditionalMonths);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync("/api/v1/teachers/me/application",
                new SaveTeacherApplicationRequest(null, null, null, [Guid.NewGuid()], null))).StatusCode);
        byte[] png = ValidPng();
        async Task<HttpResponseMessage> Upload(string slot, byte[] bytes)
        {
            using var body = new ByteArrayContent(bytes);
            body.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return await client.PutAsync($"/api/v1/teachers/me/application/images/{slot}", body);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload("NIC_Front", new byte[50])).StatusCode);
        foreach (var slot in new[] { "NIC_Front", "NIC_Back", "Face" })
            Assert.Equal(HttpStatusCode.OK, (await Upload(slot, png)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Upload("NIC_Front", png)).StatusCode);
        var submitted = await client.PostAsync("/api/v1/teachers/me/application/submit", null);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        var state = (await submitted.Content.ReadFromJsonAsync<TeacherApplicationResponse>())!;
        Assert.Equal("Submitted", state.Stage);
        Assert.Equal("Invalid NIC number", state.NicWarning);
        Assert.True(state.NicFrontUploaded && state.NicBackUploaded && state.FacialImageUploaded);
        var privateJson = await client.GetStringAsync("/api/v1/teachers/me/application/status");
        Assert.DoesNotContain("secureStorageKey", privateJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bad-nic", privateJson, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PutAsJsonAsync("/api/v1/teachers/me/application",
                new SaveTeacherApplicationRequest("Changed", null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsync("/api/v1/teachers/me/application/submit", null)).StatusCode);
        using var check = host.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<URGuruDbContext>();
        Assert.Equal(3, await persisted.TeacherIdentityDocuments.CountAsync(d =>
            d.DocumentType == "Application_NIC_Front" || d.DocumentType == "Application_NIC_Back" ||
            d.DocumentType == "Application_Face"));
    }

    private static byte[] ValidPng()
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0, 4), 64);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), 64);
        header[8] = 8;
        header[9] = 2;
        Chunk("IHDR"u8, header);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            zlib.Write(new byte[64 * (64 * 3 + 1)]);
        Chunk("IDAT"u8, compressed.ToArray());
        Chunk("IEND"u8, []);
        return output.ToArray();

        void Chunk(ReadOnlySpan<byte> type, byte[] data)
        {
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
            output.Write(length);
            output.Write(type);
            output.Write(data);
            uint crc = 0xffffffff;
            foreach (var b in type.ToArray().Concat(data))
            {
                crc ^= b;
                for (var i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0u);
            }
            BinaryPrimitives.WriteUInt32BigEndian(length, ~crc);
            output.Write(length);
        }
    }
}
