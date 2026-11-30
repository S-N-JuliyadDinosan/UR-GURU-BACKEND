using System.Buffers.Binary;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Profiles;

public sealed record SaveTeacherApplicationRequest(string? CurrentOccupation, int? ExperienceYears,
    int? ExperienceAdditionalMonths, Guid[]? SubjectIds, string? TeachingMedium);
public sealed record TeacherApplicationResponse(string Stage, string CurrentOccupation, int ExperienceYears,
    int ExperienceAdditionalMonths, IReadOnlyList<Guid> SubjectIds, string TeachingMedium,
    bool NicFrontUploaded, bool NicBackUploaded, bool FacialImageUploaded,
    string NicCheckStatus, string? NicWarning, DateTimeOffset? SubmittedAtUtc,
    string? InformationRequest);

public sealed class TeacherApplicationService(URGuruDbContext db, IPrivateStorageProvider storage)
{
    private static readonly string[] Slots = ["NIC_Front", "NIC_Back", "Face"];
    private const int MaxImageBytes = 5 * 1024 * 1024;

    private async Task<TeacherProfile?> OwnProfile(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var userId)) return null;
        return await db.TeacherProfiles.SingleOrDefaultAsync(p => p.UserId == userId &&
            db.Users.Any(u => u.Id == userId && u.EmailConfirmed && u.IsActive && u.SuspendedAtUtc == null), ct);
    }

    private async Task<TeacherApplicationResponse> Response(TeacherProfile profile, CancellationToken ct)
    {
        var subjects = await db.TeacherApplicationSubjects.AsNoTracking()
            .Where(x => x.TeacherProfileId == profile.Id).OrderBy(x => x.SubjectId)
            .Select(x => x.SubjectId).ToArrayAsync(ct);
        var docs = await db.TeacherIdentityDocuments.AsNoTracking()
            .Where(x => x.TeacherProfileId == profile.Id &&
                (x.ContentType == "image/png" || x.ContentType == "image/jpeg"))
            .Select(x => x.DocumentType).ToArrayAsync(ct);
        return new(profile.ApplicationStage, profile.CurrentOccupation, (profile.ExperienceMonths ?? 0) / 12,
            (profile.ExperienceMonths ?? 0) % 12, subjects, profile.TeachingMedium,
            docs.Contains("Application_NIC_Front"), docs.Contains("Application_NIC_Back"),
            docs.Contains("Application_Face"),
            profile.NicCheckStatus, profile.NicCheckStatus == "Matched" ? null : "Invalid NIC number",
            profile.ApplicationSubmittedAtUtc, profile.InformationRequest);
    }

    public async Task<IResult> Get(ClaimsPrincipal principal, CancellationToken ct)
    {
        var profile = await OwnProfile(principal, ct);
        return profile is null ? Results.NotFound() : Results.Ok(await Response(profile, ct));
    }

    public async Task<IResult> Save(ClaimsPrincipal principal, SaveTeacherApplicationRequest request, CancellationToken ct)
    {
        var profile = await OwnProfile(principal, ct);
        if (profile is null) return Results.NotFound();
        if (profile.ApplicationStage is not ("Incomplete" or "Draft" or "MoreInformation" or "FinalMoreInformation" or "Reopened") ||
            profile.VerificationStatus != VerificationStatus.Pending)
            return Results.Conflict();
        if (request.CurrentOccupation is { } occupation && (occupation.Trim().Length > 200) ||
            request.ExperienceYears is < 0 or > 60 || request.ExperienceAdditionalMonths is < 0 or > 11 ||
            request.TeachingMedium is { } medium && medium is not ("Tamil" or "Sinhala" or "English") ||
            request.SubjectIds is { Length: > 20 }) return Results.BadRequest();
        if (request.SubjectIds is { } ids)
        {
            if (ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length ||
                await db.Subjects.CountAsync(s => ids.Contains(s.Id) && s.IsActive &&
                    s.StreamSubjects.Any(link => link.Stream.IsActive &&
                        (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS")), ct) != ids.Length)
                return Results.BadRequest(new { error = "Subjects must be active A/L catalogue subjects." });
            var existing = await db.TeacherApplicationSubjects.Where(x => x.TeacherProfileId == profile.Id).ToListAsync(ct);
            db.TeacherApplicationSubjects.RemoveRange(existing);
            db.TeacherApplicationSubjects.AddRange(ids.Select(id => new TeacherApplicationSubject
            { TeacherProfileId = profile.Id, SubjectId = id }));
        }
        if (request.CurrentOccupation is not null) profile.CurrentOccupation = request.CurrentOccupation.Trim();
        if (request.TeachingMedium is not null) profile.TeachingMedium = request.TeachingMedium;
        if (request.ExperienceYears is not null || request.ExperienceAdditionalMonths is not null)
            profile.ExperienceMonths = (request.ExperienceYears ?? (profile.ExperienceMonths ?? 0) / 12) * 12 +
                (request.ExperienceAdditionalMonths ?? (profile.ExperienceMonths ?? 0) % 12);
        profile.ApplicationStage = "Draft";
        await db.SaveChangesAsync(ct);
        return Results.Ok(await Response(profile, ct));
    }

    public async Task<IResult> Upload(string slot, HttpContext http, ClaimsPrincipal principal, CancellationToken ct)
    {
        var profile = await OwnProfile(principal, ct);
        if (profile is null) return Results.NotFound();
        if (profile.ApplicationStage is not ("Incomplete" or "Draft" or "MoreInformation" or "FinalMoreInformation" or "Reopened") ||
            profile.VerificationStatus != VerificationStatus.Pending)
            return Results.Conflict();
        if (!Slots.Contains(slot, StringComparer.OrdinalIgnoreCase)) return Results.BadRequest();
        if (!storage.IsAvailable) return Results.Problem(statusCode: 503, title: "Private storage unavailable");
        if (!MediaTypeHeaderValue.TryParse(http.Request.ContentType, out var mediaType) ||
            (!string.Equals(mediaType.MediaType, "image/png", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(mediaType.MediaType, "image/jpeg", StringComparison.OrdinalIgnoreCase)))
        {
            return Results.Problem(statusCode: 415, title: "PNG or JPEG image required (maximum 5 MB)");
        }
        var isPng = string.Equals(mediaType.MediaType, "image/png", StringComparison.OrdinalIgnoreCase);
        var contentType = isPng ? "image/png" : "image/jpeg";
        var extension = isPng ? ".png" : ".jpg";
        if (http.Request.ContentLength > MaxImageBytes)
            return Results.Problem(statusCode: 413, title: "Image exceeds 5 MB limit");
        if (http.Request.ContentLength is < 45)
            return Results.BadRequest(new { error = isPng ? "Invalid PNG image." : "Invalid JPEG image." });
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        while (true)
        {
            var read = await http.Request.Body.ReadAsync(chunk, ct);
            if (read == 0) break;
            if (buffer.Length + read > MaxImageBytes)
                return Results.Problem(statusCode: 413, title: "Image exceeds 5 MB limit");
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }
        if (http.Request.ContentLength is { } declaredLength && buffer.Length != declaredLength)
            return Results.BadRequest(new { error = "Request body length does not match Content-Length." });
        var bytes = buffer.ToArray();
        if (isPng ? !ValidatePng(bytes) : !ValidateJpeg(bytes))
            return Results.BadRequest(new { error = isPng ? "Invalid PNG image." : "Invalid JPEG image." });
        var normalized = "Application_" + Slots.Single(s => s.Equals(slot, StringComparison.OrdinalIgnoreCase));
        var key = $"teachers/{profile.Id:N}/application/{Guid.NewGuid():N}{extension}";
        try
        {
            buffer.Position = 0;
            await storage.SaveAsync(buffer, key, extension, contentType, ct);
        }
        catch (IOException) { return Results.Problem(statusCode: 503, title: "Private storage unavailable"); }
        var prior = await db.TeacherIdentityDocuments.Where(d => d.TeacherProfileId == profile.Id &&
            d.DocumentType == normalized).ToListAsync(ct);
        db.TeacherIdentityDocuments.RemoveRange(prior);
        db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument
        {
            Id = Guid.NewGuid(), TeacherProfileId = profile.Id, DocumentType = normalized,
            SecureStorageKey = key, ContentType = contentType, FileSizeBytes = bytes.Length
        });
        profile.ApplicationStage = "Draft";
        try { await db.SaveChangesAsync(ct); }
        catch { await storage.DeleteAsync(key, CancellationToken.None); throw; }
        foreach (var old in prior) await storage.DeleteAsync(old.SecureStorageKey, CancellationToken.None);
        return Results.Ok(await Response(profile, ct));
    }

    public async Task<IResult> Submit(ClaimsPrincipal principal, CancellationToken ct)
    {
        var profile = await OwnProfile(principal, ct);
        if (profile is null) return Results.NotFound();
        if (profile.ApplicationStage is not ("Incomplete" or "Draft" or "MoreInformation" or "FinalMoreInformation" or "Reopened") ||
            profile.VerificationStatus != VerificationStatus.Pending)
            return Results.Conflict();
        var response = await Response(profile, ct);
        var activeSubjects = await db.Subjects.CountAsync(s => response.SubjectIds.Contains(s.Id) && s.IsActive &&
            s.StreamSubjects.Any(link => link.Stream.IsActive &&
                (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS")), ct);
        if (string.IsNullOrWhiteSpace(profile.CurrentOccupation) || profile.ExperienceMonths is null ||
            response.SubjectIds.Count == 0 || activeSubjects != response.SubjectIds.Count ||
            string.IsNullOrWhiteSpace(profile.TeachingMedium) ||
            !response.NicFrontUploaded || !response.NicBackUploaded || !response.FacialImageUploaded)
            return Results.Problem(statusCode: 409, title: "Application is incomplete");
        profile.ApplicationStage = "Submitted";
        profile.InformationRequest = null;
        profile.ApplicationVersion++;
        profile.ApplicationSubmittedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(await Response(profile, ct));
    }

    internal static bool ValidateJpeg(byte[] bytes)
    {
        if (bytes.Length < 45 || bytes[0] != 0xFF || bytes[1] != 0xD8 || bytes[2] != 0xFF)
            return false;

        if (!HasJpegEoiMarker(bytes) || !ValidateJpegStructure(bytes))
            return false;

        using var stream = new SKMemoryStream(bytes);
        using var codec = SKCodec.Create(stream);
        if (codec is null || codec.EncodedFormat != SKEncodedImageFormat.Jpeg)
            return false;

        var info = codec.Info;
        if (info.Width is < 64 or > 4096 ||
            info.Height is < 64 or > 4096 ||
            (ulong)info.Width * (ulong)info.Height > 4_000_000)
        {
            return false;
        }

        var decodeInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var bitmap = new SKBitmap(decodeInfo);
        var result = codec.GetPixels(decodeInfo, bitmap.GetPixels());
        return result == SKCodecResult.Success;
    }

    private static bool ValidateJpegStructure(ReadOnlySpan<byte> bytes)
    {
        var offset = 2;
        var sawSof = false;
        var sawSos = false;
        while (offset < bytes.Length)
        {
            if (bytes[offset] != 0xFF) return false;
            while (offset < bytes.Length && bytes[offset] == 0xFF) offset++;
            if (offset >= bytes.Length) return false;

            var marker = bytes[offset++];
            if (marker == 0xD9) // EOI
                return sawSof && sawSos;
            if (marker == 0x00 || marker == 0xD8)
                return false;
            if (marker is >= 0xD0 and <= 0xD7 or 0x01)
                continue;

            if (offset + 2 > bytes.Length) return false;
            var segLen = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset, 2));
            if (segLen < 2 || offset + segLen > bytes.Length) return false;
            offset += segLen;

            if (marker is 0xC0 or 0xC1 or 0xC2)
                sawSof = true;

            if (marker == 0xDA) // SOS
            {
                sawSos = true;
                while (offset < bytes.Length)
                {
                    if (bytes[offset] != 0xFF)
                    {
                        offset++;
                        continue;
                    }
                    var markerStart = offset;
                    while (offset < bytes.Length && bytes[offset] == 0xFF) offset++;
                    if (offset >= bytes.Length) return false;
                    var next = bytes[offset++];
                    if (next == 0x00 || next is >= 0xD0 and <= 0xD7)
                        continue;
                    if (next == 0xD9) // EOI
                        return sawSof;
                    if (next is 0xDA or 0xC4 or 0xDD or 0xDC)
                    {
                        offset = markerStart;
                        break;
                    }
                    return false;
                }
            }
        }
        return false;
    }

    private static bool HasJpegEoiMarker(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.Length;
        while (end > 2 && bytes[end - 1] == 0x00)
        {
            end--;
        }
        return end >= 2 && bytes[end - 2] == 0xFF && bytes[end - 1] == 0xD9;
    }

    internal static bool ValidatePng(byte[] bytes)
    {
        if (bytes.Length < 70 || !bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return false;
        var offset = 8;
        uint width = 0, height = 0;
        int channels = 0;
        var sawHeader = false;
        var sawIdat = false;
        var sawEnd = false;
        var sawSrgb = false;
        var sawGama = false;
        var sawPhys = false;
        var sawChrm = false;
        var sawBkgd = false;
        using var compressed = new MemoryStream();
        while (offset + 12 <= bytes.Length)
        {
            var size = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset, 4));
            if (size > MaxImageBytes || (long)offset + 12 + size > bytes.Length) return false;
            var type = bytes.AsSpan(offset + 4, 4);
            var data = bytes.AsSpan(offset + 8, (int)size);
            var storedCrc = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset + 8 + (int)size, 4));
            if (PngCrc(bytes.AsSpan(offset + 4, 4 + (int)size)) != storedCrc) return false;
            if (type.SequenceEqual("IHDR"u8))
            {
                if (sawHeader || offset != 8 || size != 13) return false;
                sawHeader = true;
                width = BinaryPrimitives.ReadUInt32BigEndian(data[..4]);
                height = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(4, 4));
                channels = data[9] == 2 ? 3 : data[9] == 6 ? 4 : 0;
                if (width is < 64 or > 4096 || height is < 64 or > 4096 ||
                    (ulong)width * height > 4_000_000 || data[8] != 8 || channels == 0 ||
                    data[10] != 0 || data[11] != 0 || data[12] != 0) return false;
            }
            else if (type.SequenceEqual("sRGB"u8))
            {
                if (!sawHeader || sawIdat || sawSrgb || size != 1 || data[0] > 3) return false;
                sawSrgb = true;
            }
            else if (type.SequenceEqual("gAMA"u8))
            {
                if (!sawHeader || sawIdat || sawGama || size != 4 || BinaryPrimitives.ReadUInt32BigEndian(data) == 0)
                    return false;
                sawGama = true;
            }
            else if (type.SequenceEqual("pHYs"u8))
            {
                if (!sawHeader || sawIdat || sawPhys || size != 9 || data[8] > 1) return false;
                sawPhys = true;
            }
            else if (type.SequenceEqual("cHRM"u8))
            {
                if (!sawHeader || sawIdat || sawChrm || size != 32) return false;
                sawChrm = true;
            }
            else if (type.SequenceEqual("bKGD"u8))
            {
                if (!sawHeader || sawIdat || sawBkgd || size != 6) return false;
                sawBkgd = true;
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                if (!sawHeader || compressed.Length + size > MaxImageBytes) return false;
                sawIdat = true;
                compressed.Write(data);
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                if (!sawHeader || !sawIdat || size != 0 || compressed.Length == 0) return false;
                sawEnd = true;
            }
            else
            {
                return false;
            }
            offset += 12 + (int)size;
            if (sawEnd) break;
        }
        if (!sawEnd || offset != bytes.Length) return false;
        var rowBytes = checked((int)width * channels + 1);
        var expected = checked(rowBytes * (int)height);
        try
        {
            compressed.Position = 0;
            using var inflate = new ZLibStream(compressed, CompressionMode.Decompress);
            var row = new byte[rowBytes];
            for (var y = 0; y < height; y++)
            {
                inflate.ReadExactly(row);
                if (row[0] > 4) return false;
            }
            return inflate.ReadByte() == -1 && expected > 0;
        }
        catch (InvalidDataException) { return false; }
        catch (EndOfStreamException) { return false; }
    }

    private static uint PngCrc(ReadOnlySpan<byte> value)
    {
        uint crc = 0xffffffff;
        foreach (var b in value)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0u);
        }
        return ~crc;
    }
}
