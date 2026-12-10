using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.IO.Compression;
using System.Buffers.Binary;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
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
        var selectable = await client.GetFromJsonAsync<TeacherApplicationSubjectResponse[]>(
            "/api/v1/teachers/me/application/subjects?streamCode=BIO");
        Assert.Contains(selectable!, subject => subject.Id == SubjectId && subject.Name == "Biology");
        var draft = await client.PutAsJsonAsync("/api/v1/teachers/me/application",
            new SaveTeacherApplicationRequest("Tutor", 3, 6, [SubjectId], "Tamil"));
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        Assert.Equal("Draft", (await draft.Content.ReadFromJsonAsync<TeacherApplicationResponse>())!.Stage);
        var resumed = await client.GetFromJsonAsync<TeacherApplicationResponse>("/api/v1/teachers/me/application/status");
        Assert.Equal(42, resumed!.ExperienceYears * 12 + resumed.ExperienceAdditionalMonths);
        Assert.Contains("Biology", resumed.SubjectNames!);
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

    [Fact]
    public async Task Upload_accepts_synthetic_png_with_srgb_gama_phys_and_multiple_idat_for_each_slot()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        const string email = "png-ancillary@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher", new RegisterTeacherRequest(
            email, "Valid!Pass123", "Png Ancillary", "901234567V", null,
            new DateOnly(1990, 1, 1), "0712345678", "Colombo"));
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var png = BuildSyntheticPng(
            width: 128,
            height: 96,
            colorType: 2,
            ancillaryChunks:
            [
                ("sRGB", [0]),
                ("gAMA", [0x00, 0x00, 0xB1, 0x8F]), // 45455
                ("pHYs", [0x00, 0x00, 0x0E, 0xC3, 0x00, 0x00, 0x0E, 0xC3, 0x01]) // 3779 px/m, meter
            ],
            splitIdatChunks: 3);

        async Task<TeacherApplicationResponse> UploadSlot(string slot)
        {
            using var body = new ByteArrayContent(png);
            body.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            var response = await client.PutAsync($"/api/v1/teachers/me/application/images/{slot}", body);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<TeacherApplicationResponse>())!;
        }

        var afterFront = await UploadSlot("NIC_Front");
        Assert.True(afterFront.NicFrontUploaded);
        Assert.False(afterFront.NicBackUploaded);
        Assert.False(afterFront.FacialImageUploaded);

        var afterBack = await UploadSlot("NIC_Back");
        Assert.True(afterBack.NicFrontUploaded);
        Assert.True(afterBack.NicBackUploaded);
        Assert.False(afterBack.FacialImageUploaded);

        var afterFace = await UploadSlot("Face");
        Assert.True(afterFace.NicFrontUploaded);
        Assert.True(afterFace.NicBackUploaded);
        Assert.True(afterFace.FacialImageUploaded);
    }

    [Fact]
    public async Task Upload_rejects_malformed_ordered_truncated_unsupported_and_oversize_pngs()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        const string email = "png-negative@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher", new RegisterTeacherRequest(
            email, "Valid!Pass123", "Png Negative", "901234567V", null,
            new DateOnly(1990, 1, 1), "0712345678", "Colombo"));
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        async Task<HttpResponseMessage> Upload(byte[] bytes)
        {
            using var body = new ByteArrayContent(bytes);
            body.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return await client.PutAsync("/api/v1/teachers/me/application/images/NIC_Front", body);
        }

        // 1. Malformed CRC
        var badCrc = BuildSyntheticPng(64, 64, 2, [("sRGB", [0])]);
        badCrc[^1] ^= 0xFF;
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(badCrc)).StatusCode);

        // 2. Invalid chunk length (sRGB must be 1 byte, gAMA must be 4 bytes and > 0, pHYs must be 9 bytes and unit <= 1)
        var badSrgbLength = BuildSyntheticPng(64, 64, 2, [("sRGB", [0, 0])]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(badSrgbLength)).StatusCode);

        var zeroGama = BuildSyntheticPng(64, 64, 2, [("gAMA", [0, 0, 0, 0])]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(zeroGama)).StatusCode);

        var badPhysUnit = BuildSyntheticPng(64, 64, 2, [("pHYs", [0, 0, 1, 0, 0, 0, 1, 0, 2])]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(badPhysUnit)).StatusCode);

        // 3. Invalid chunk order (sRGB after IDAT) and unknown critical chunk
        var srgbAfterIdat = BuildSyntheticPng(64, 64, 2, postIdatChunks: [("sRGB", [0])]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(srgbAfterIdat)).StatusCode);

        var unknownCriticalChunk = BuildSyntheticPng(64, 64, 2, [("CRIT", "test"u8.ToArray())]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(unknownCriticalChunk)).StatusCode);

        // Ordinary PNG with tEXt metadata and grayscale colorType 0 should succeed
        var textMetadataPng = BuildSyntheticPng(64, 64, 2, [("tEXt", "Comment\0test"u8.ToArray())]);
        Assert.Equal(HttpStatusCode.OK, (await Upload(textMetadataPng)).StatusCode);

        var grayscalePng = BuildSyntheticPng(64, 64, colorType: 0);
        Assert.Equal(HttpStatusCode.OK, (await Upload(grayscalePng)).StatusCode);

        // 4. Truncated PNG
        var valid = BuildSyntheticPng(64, 64, 2);
        var truncated = valid[..(valid.Length - 10)];
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(truncated)).StatusCode);

        // 5. Unsupported image data (non-PNG JPEG header with image/png Content-Type)
        var fakeJpeg = new byte[128];
        fakeJpeg[0] = 0xFF; fakeJpeg[1] = 0xD8; fakeJpeg[2] = 0xFF;
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(fakeJpeg)).StatusCode);

        // 6. Dimension and decompression limits
        var tooSmall = BuildSyntheticPng(32, 64, 2);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(tooSmall)).StatusCode);

        var tooManyPixels = BuildSyntheticPng(2500, 2500, 2, rawRowCountOverride: 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(tooManyPixels)).StatusCode);

        var extraDecompressedData = BuildSyntheticPng(64, 64, 2, rawRowCountOverride: 65);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(extraDecompressedData)).StatusCode);

        // 7. Oversize payload (> 5 MB)
        var oversize = new byte[5 * 1024 * 1024 + 1];
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Upload(oversize)).StatusCode);
    }

    [Fact]
    public async Task Upload_accepts_decodable_jpeg_for_all_slots_and_supports_format_replacement()
    {
        using var host = new AuthFlowTests.AuthHost();
        host.UseKestrel(0);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions());
        var server = host.Services.GetRequiredService<IServer>();
        client.BaseAddress = new Uri(server.Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        const string email = "jpeg-valid@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher", new RegisterTeacherRequest(
            email, "Valid!Pass123", "Jpeg Teacher", "901234567V", null,
            new DateOnly(1990, 1, 1), "0712345678", "Colombo"));
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var jpeg = BuildSyntheticJpeg(160, 120);
        var png = BuildSyntheticPng(128, 96, 2);

        async Task<TeacherApplicationResponse> UploadSlot(string slot, byte[] bytes, string mediaType)
        {
            using var body = new ByteArrayContent(bytes);
            body.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            var response = await client.PutAsync($"/api/v1/teachers/me/application/images/{slot}", body);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<TeacherApplicationResponse>())!;
        }

        // Upload PNG to NIC_Front first, then replace with JPEG
        var initialPng = await UploadSlot("NIC_Front", png, "image/png");
        Assert.True(initialPng.NicFrontUploaded);

        byte[] jpegWithTrailingComment = [.. jpeg[..^2], 0xFF, 0xFE, 0x00, 0x03, 0x20, .. jpeg[^2..]];
        var replacedWithJpeg = await UploadSlot("NIC_Front", jpegWithTrailingComment, "image/jpeg");
        Assert.True(replacedWithJpeg.NicFrontUploaded);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);

        var afterBack = await UploadSlot("NIC_Back", jpeg, "image/jpeg");
        Assert.True(afterBack.NicBackUploaded);

        var afterFace = await UploadSlot("Face", jpeg, "image/jpeg");
        Assert.True(afterFace.FacialImageUploaded);

        // Verify stored ContentType and extension
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var docs = await db.TeacherIdentityDocuments.AsNoTracking()
            .Where(d => d.DocumentType.StartsWith("Application_"))
            .ToListAsync();
        Assert.Equal(3, docs.Count);
        Assert.All(docs, d =>
        {
            Assert.Equal("image/jpeg", d.ContentType);
            Assert.EndsWith(".jpg", d.SecureStorageKey, StringComparison.Ordinal);
        });

        foreach (var slot in new[] { "NIC_Front", "NIC_Back", "Face" })
        {
            var imageUrl = $"/api/v1/teachers/me/application/images/{slot}";
            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(imageUrl)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(imageUrl)).StatusCode);
        }
        var updated = await client.GetFromJsonAsync<TeacherApplicationResponse>("/api/v1/teachers/me/application");
        Assert.NotNull(updated);
        Assert.False(updated.NicFrontUploaded);
        Assert.False(updated.NicBackUploaded);
        Assert.False(updated.FacialImageUploaded);
        var storage = scope.ServiceProvider.GetRequiredService<URGuru.Integrations.Abstractions.IPrivateStorageProvider>();
        foreach (var document in docs)
            Assert.False(await storage.ExistsAsync(document.SecureStorageKey, CancellationToken.None));
    }

    [Fact]
    public async Task Upload_rejects_corrupted_truncated_mismatched_oversized_and_out_of_bounds_jpegs()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        const string email = "jpeg-negative@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher", new RegisterTeacherRequest(
            email, "Valid!Pass123", "Jpeg Negative", "901234567V", null,
            new DateOnly(1990, 1, 1), "0712345678", "Colombo"));
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        async Task<HttpResponseMessage> Upload(byte[] bytes, string mediaType = "image/jpeg")
        {
            using var body = new ByteArrayContent(bytes);
            body.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            return await client.PutAsync("/api/v1/teachers/me/application/images/Face", body);
        }

        var validJpeg = BuildSyntheticJpeg(128, 128);
        var validPng = BuildSyntheticPng(128, 128, 2);

        // 1. Truncated JPEG (missing EOI and tail bytes)
        var truncated = validJpeg[..(validJpeg.Length - 20)];
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(truncated)).StatusCode);

        // 2. Corrupted JPEG scan data (invalid marker inside entropy-coded scan stream)
        var corrupted = (byte[])validJpeg.Clone();
        var sosIndex = corrupted.AsSpan().IndexOf(new byte[] { 0xFF, 0xDA });
        Assert.True(sosIndex > 0 && sosIndex + 22 < corrupted.Length - 2);
        corrupted[sosIndex + 16] = 0xFF;
        corrupted[sosIndex + 17] = 0xCC;
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(corrupted)).StatusCode);

        // 3. Header-only JPEG bytes (not decodable)
        var headerOnly = new byte[64];
        headerOnly[0] = 0xFF; headerOnly[1] = 0xD8; headerOnly[2] = 0xFF; headerOnly[3] = 0xE0;
        headerOnly[^2] = 0xFF; headerOnly[^1] = 0xD9;
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(headerOnly)).StatusCode);

        // 4. MIME/content mismatches
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(validJpeg, "image/png")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(validPng, "image/jpeg")).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Upload(validJpeg, "image/webp")).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Upload(validJpeg, "application/pdf")).StatusCode);

        // 5. Dimension and pixel limits
        var tooSmall = BuildSyntheticJpeg(32, 64);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(tooSmall)).StatusCode);

        var tooManyPixels = BuildSyntheticJpeg(2500, 2500);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(tooManyPixels)).StatusCode);

        // 6. Oversized stream without Content-Length (chunked / non-seekable)
        using var chunkedStream = new NonSeekableStream(new byte[5 * 1024 * 1024 + 1024]);
        using var chunkedContent = new StreamContent(chunkedStream);
        chunkedContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        Assert.Null(chunkedContent.Headers.ContentLength);
        var chunkedResponse = await client.PutAsync("/api/v1/teachers/me/application/images/Face", chunkedContent);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, chunkedResponse.StatusCode);

        // 7. Valid JPEG without Content-Length (chunked / non-seekable) succeeds
        using var validStream = new NonSeekableStream(validJpeg);
        using var validChunked = new StreamContent(validStream);
        validChunked.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        Assert.Null(validChunked.Headers.ContentLength);
        var validChunkedResponse = await client.PutAsync("/api/v1/teachers/me/application/images/Face", validChunked);
        Assert.Equal(HttpStatusCode.OK, validChunkedResponse.StatusCode);
    }

    [Fact]
    public async Task Returning_verified_teacher_receives_incomplete_stage_and_restorable_teaching_fields()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        const string email = "resume-teacher@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher", new RegisterTeacherRequest(
            email, "Valid!Pass123", "Resume Teacher", "901234567V", "Physics Tutor",
            new DateOnly(1990, 1, 1), "0712345678", "Colombo"));

        // Unverified teacher cannot sign in
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "Valid!Pass123"))).StatusCode);

        // Verify OTP
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var initial = await client.GetFromJsonAsync<TeacherApplicationResponse>("/api/v1/teachers/me/application");
        Assert.NotNull(initial);
        Assert.Equal("Incomplete", initial!.Stage);
        Assert.Empty(initial.SubjectIds);
        Assert.Equal("Resume Teacher", initial.FullName);
        Assert.Equal(email, initial.Email);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var streamId = Guid.NewGuid();
            db.Streams.Add(new URGuru.Modules.Catalog.Domain.Stream { Id = streamId, Code = "BIO", Name = "Biological Science" });
            db.Subjects.Add(new Subject { Id = SubjectId, Code = "BIO", Name = "Biology" });
            db.StreamSubjects.Add(new StreamSubject { StreamId = streamId, SubjectId = SubjectId });
            await db.SaveChangesAsync();
        }

        var saveResponse = await client.PutAsJsonAsync("/api/v1/teachers/me/application",
            new SaveTeacherApplicationRequest(null, null, null, [SubjectId], "Tamil"));
        Assert.Equal(HttpStatusCode.OK, saveResponse.StatusCode);

        var saved = await saveResponse.Content.ReadFromJsonAsync<TeacherApplicationResponse>();
        Assert.NotNull(saved);
        Assert.Equal("Draft", saved!.Stage);
        Assert.Equal("Tamil", saved.TeachingMedium);
        Assert.Contains(SubjectId, saved.SubjectIds);
        Assert.NotEmpty(saved.SubjectNames!);
        Assert.Equal("BIO", saved.StreamCode);
    }

    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    private static byte[] BuildSyntheticJpeg(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        bitmap.Erase(new SKColor(120, 160, 200));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    private static byte[] ValidPng() => BuildSyntheticPng(64, 64, 2);

    private static byte[] BuildSyntheticPng(
        uint width,
        uint height,
        byte colorType,
        (string Type, byte[] Data)[]? ancillaryChunks = null,
        (string Type, byte[] Data)[]? postIdatChunks = null,
        int splitIdatChunks = 1,
        int? rawRowCountOverride = null)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0, 4), width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), height);
        header[8] = 8;
        header[9] = colorType;
        Chunk("IHDR"u8, header);
        if (ancillaryChunks is not null)
        {
            foreach (var (type, data) in ancillaryChunks)
                Chunk(System.Text.Encoding.ASCII.GetBytes(type), data);
        }
        var channels = colorType == 2 ? 3 : colorType == 6 ? 4 : 1;
        var rows = rawRowCountOverride ?? (int)height;
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            zlib.Write(new byte[rows * ((int)width * channels + 1)]);
        var idatBytes = compressed.ToArray();
        var chunkSize = Math.Max(1, (idatBytes.Length + splitIdatChunks - 1) / splitIdatChunks);
        for (var i = 0; i < idatBytes.Length; i += chunkSize)
        {
            var len = Math.Min(chunkSize, idatBytes.Length - i);
            Chunk("IDAT"u8, idatBytes.AsSpan(i, len).ToArray());
        }
        if (postIdatChunks is not null)
        {
            foreach (var (type, data) in postIdatChunks)
                Chunk(System.Text.Encoding.ASCII.GetBytes(type), data);
        }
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
