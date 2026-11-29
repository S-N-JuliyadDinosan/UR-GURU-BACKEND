using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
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
        if (http.Request.ContentType != "image/png" || http.Request.ContentLength is null or < 45 or > MaxImageBytes)
            return Results.Problem(statusCode: 415, title: "PNG image required (maximum 5 MB)");
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        while (true)
        {
            var read = await http.Request.Body.ReadAsync(chunk, ct);
            if (read == 0) break;
            if (buffer.Length + read > MaxImageBytes) return Results.Problem(statusCode: 413);
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }
        if (buffer.Length != http.Request.ContentLength) return Results.BadRequest();
        var bytes = buffer.ToArray();
        if (!ValidatePng(bytes)) return Results.BadRequest(new { error = "Invalid PNG image." });
        var normalized = "Application_" + Slots.Single(s => s.Equals(slot, StringComparison.OrdinalIgnoreCase));
        var key = $"teachers/{profile.Id:N}/application/{Guid.NewGuid():N}.png";
        try
        {
            buffer.Position = 0;
            await storage.SaveAsync(buffer, key, ".png", "image/png", ct);
        }
        catch (IOException) { return Results.Problem(statusCode: 503, title: "Private storage unavailable"); }
        var prior = await db.TeacherIdentityDocuments.Where(d => d.TeacherProfileId == profile.Id &&
            d.DocumentType == normalized).ToListAsync(ct);
        db.TeacherIdentityDocuments.RemoveRange(prior);
        db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument
        {
            Id = Guid.NewGuid(), TeacherProfileId = profile.Id, DocumentType = normalized,
            SecureStorageKey = key, ContentType = "image/png", FileSizeBytes = bytes.Length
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

    private static bool ValidatePng(byte[] bytes)
    {
        if (bytes.Length < 70 || !bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return false;
        var offset = 8;
        uint width = 0, height = 0;
        int channels = 0;
        var sawHeader = false;
        var sawEnd = false;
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
            else if (type.SequenceEqual("IDAT"u8))
            {
                if (!sawHeader || compressed.Length + size > MaxImageBytes) return false;
                compressed.Write(data);
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                if (size != 0 || compressed.Length == 0) return false;
                sawEnd = true;
            }
            else return false; // Reject metadata and ancillary chunks in identity evidence.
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
