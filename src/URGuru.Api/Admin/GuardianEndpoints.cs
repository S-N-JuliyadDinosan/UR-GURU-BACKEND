using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Admin;

public sealed record GuardianConsentDto(Guid Id, string PurposeCode, string PolicyVersion, string CapturedByMethod,
    string? EvidenceRef, string Status, DateTimeOffset GrantedAtUtc, DateTimeOffset? RevokedAtUtc,
    string? RevocationReason);
public sealed record GuardianDto(Guid Id, Guid StudentId, string FullName, string Relationship, string? Phone,
    string? Email, string PreferredContactMethod, bool IsPrimary, bool Verified, string ConsentStatus,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? UpdatedAtUtc, IReadOnlyList<GuardianConsentDto> Consents);
public sealed record AdminGuardianRow(Guid Id, Guid StudentId, string StudentCode, string StudentName,
    string FullName, string Relationship, string? Phone, string? Email, bool IsPrimary, bool Verified,
    string ConsentStatus, DateTimeOffset CreatedAtUtc, DateTimeOffset? SuspendedAtUtc = null, string? SuspensionReason = null);
public sealed record GuardianStatsResponse(int Total, int ConsentGranted, int ConsentRevoked, int ConsentNotRecorded,
    int Unverified, int StudentsCovered);
public sealed record SaveGuardianRequest(string? FullName, string? Relationship, string? Phone, string? Email,
    string? PreferredContactMethod, bool? IsPrimary, bool? Verified);
public sealed record RecordConsentRequest(string PurposeCode, string PolicyVersion, string CapturedByMethod,
    string? EvidenceRef);
public sealed record RevokeConsentRequest(string Reason);

/// <summary>Parents &amp; Guardians (ERD GuardianContact / ConsentRecord). Contact values are encrypted at rest.</summary>
public static partial class GuardianEndpoints
{
    private const string Purpose = "guardian-contact-v1";
    private const int MaxGuardiansPerStudent = 4;
    private static readonly string[] Relationships = ["Mother", "Father", "Guardian", "Parent", "Other"];
    private static readonly string[] ContactMethods = ["Phone", "Email"];
    private static readonly string[] CaptureMethods = ["Admin", "Phone", "Paper", "Online"];

    [GeneratedRegex(@"\A\+?[0-9 ()-]{7,25}\z")]
    private static partial Regex PhonePattern();

    public static IEndpointRouteBuilder MapGuardianEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin").WithTags("Admin Guardians").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        admin.MapGet("/guardians/stats", Stats).Produces<GuardianStatsResponse>(200).WithSummary("Guardian counters");
        admin.MapGet("/guardians", List).Produces<PagedResult<AdminGuardianRow>>(200)
            .WithSummary("List parents & guardians").WithDescription("search matches student name or code (contact values are encrypted).");
        admin.MapGet("/students/{studentId:guid}/guardians", ForStudent).Produces<IReadOnlyList<GuardianDto>>(200)
            .ProducesProblem(404).WithSummary("List a student's guardians");
        admin.MapPost("/students/{studentId:guid}/guardians", Add).Produces<GuardianDto>(201).ProducesProblem(400)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Link guardian to student");
        admin.MapPatch("/guardians/{guardianId:guid}", Update).Produces<GuardianDto>(200).ProducesProblem(400)
            .ProducesProblem(404).WithSummary("Update guardian contact");
        admin.MapDelete("/guardians/{guardianId:guid}", Remove).Produces(204).ProducesProblem(400).ProducesProblem(404)
            .WithSummary("Unlink guardian").WithDescription("Soft removal (reason query parameter required); consent evidence is retained.");
        admin.MapPost("/guardians/{guardianId:guid}/consents", RecordConsent).Produces<GuardianDto>(201)
            .ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).WithSummary("Record guardian consent");
        admin.MapPost("/consents/{consentId:guid}/revoke", RevokeConsent).Produces<GuardianDto>(200)
            .ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).WithSummary("Revoke guardian consent");
        return app;
    }

    private static IDataProtector Protector(IDataProtectionProvider p) => p.CreateProtector(Purpose);

    private static string? Decrypt(IDataProtector protector, string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        try { return protector.Unprotect(value); }
        catch (CryptographicException) { return "[unreadable – key unavailable]"; }
    }

    private static GuardianDto ToDto(GuardianContact g, IDataProtector p) => new(g.Id, g.StudentProfileId,
        Decrypt(p, g.FullNameEncrypted) ?? "", g.RelationshipCode, Decrypt(p, g.PhoneEncrypted), Decrypt(p, g.EmailEncrypted),
        g.PreferredContactMethod, g.IsPrimary, g.VerifiedAtUtc is not null, g.ConsentContactStatus, g.CreatedAtUtc,
        g.UpdatedAtUtc, g.Consents.OrderByDescending(c => c.GrantedAtUtc).Select(c => new GuardianConsentDto(c.Id,
            c.PurposeCode, c.PolicyVersion, c.CapturedByMethod, c.EvidenceRef, c.ConsentStatus, c.GrantedAtUtc,
            c.RevokedAtUtc, c.RevocationReason)).ToList());

    internal static async Task<List<GuardianDto>> ForStudentAsync(URGuruDbContext db, IDataProtectionProvider protection,
        Guid studentId, CancellationToken ct)
    {
        var p = Protector(protection);
        return (await db.GuardianContacts.AsNoTracking().Include(g => g.Consents)
                .Where(g => g.StudentProfileId == studentId && g.RemovedAtUtc == null)
                .OrderByDescending(g => g.IsPrimary).ThenBy(g => g.CreatedAtUtc).ToListAsync(ct))
            .Select(g => ToDto(g, p)).ToList();
    }

    private static async Task<IResult> Stats(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.GuardianContacts.AsNoTracking().Where(g => g.RemovedAtUtc == null)
            .Select(g => new { g.ConsentContactStatus, Verified = g.VerifiedAtUtc != null, g.StudentProfileId }).ToListAsync(ct);
        return Results.Ok(new GuardianStatsResponse(rows.Count, rows.Count(r => r.ConsentContactStatus == "Granted"),
            rows.Count(r => r.ConsentContactStatus == "Revoked"), rows.Count(r => r.ConsentContactStatus == "NotRecorded"),
            rows.Count(r => !r.Verified), rows.Select(r => r.StudentProfileId).Distinct().Count()));
    }

    private static async Task<IResult> List(int? page, int? pageSize, string? search, string? consentStatus, string? status,
        URGuruDbContext db, IDataProtectionProvider protection, CancellationToken ct)
    {
        consentStatus ??= status; // generic list screens send "status"
        if (!ApiCommon.TryPage(page, pageSize, out var pg, out var size, out var error)) return error!;
        var query = from g in db.GuardianContacts.AsNoTracking()
                    join s in db.StudentProfiles.AsNoTracking() on g.StudentProfileId equals s.Id
                    join u in db.Users.AsNoTracking() on s.UserId equals u.Id
                    where g.RemovedAtUtc == null
                    select new { g, s.StudentCode, u.FullName };
        if (ApiCommon.Clean(search) is { } term)
            query = query.Where(x => x.FullName.Contains(term) || x.StudentCode.Contains(term));
        if (ApiCommon.Clean(consentStatus) is { } cs) query = query.Where(x => x.g.ConsentContactStatus == cs);
        var paged = await query.OrderBy(x => x.FullName).ThenBy(x => x.g.Id).ToPagedAsync(pg, size, ct);
        var p = Protector(protection);
        return Results.Ok(new PagedResult<AdminGuardianRow>(paged.Items.Select(x => new AdminGuardianRow(x.g.Id,
                x.g.StudentProfileId, x.StudentCode, x.FullName, Decrypt(p, x.g.FullNameEncrypted) ?? "",
                x.g.RelationshipCode, Decrypt(p, x.g.PhoneEncrypted), Decrypt(p, x.g.EmailEncrypted), x.g.IsPrimary,
                x.g.VerifiedAtUtc is not null, x.g.ConsentContactStatus, x.g.CreatedAtUtc, x.g.SuspendedAtUtc,
                x.g.SuspensionReason)).ToList(),
            paged.Page, paged.PageSize, paged.TotalCount, paged.TotalPages));
    }

    private static async Task<IResult> ForStudent(Guid studentId, URGuruDbContext db, IDataProtectionProvider protection,
        CancellationToken ct)
    {
        if (!await db.StudentProfiles.AnyAsync(s => s.Id == studentId, ct)) return ApiCommon.NotFound("Student");
        return Results.Ok(await ForStudentAsync(db, protection, studentId, ct));
    }

    private static string? Validate(string? name, string? relationship, string? phone, string? email, string? method)
    {
        if (name is not null && (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200)) return "Full name (max 200) is required.";
        if (relationship is not null && !Relationships.Contains(relationship)) return "Relationship must be Mother, Father, Guardian, Parent or Other.";
        if (!string.IsNullOrWhiteSpace(phone) && !PhonePattern().IsMatch(phone.Trim())) return "Invalid phone number.";
        if (!string.IsNullOrWhiteSpace(email) && (!MailAddress.TryCreate(email.Trim(), out var m) ||
            m.Address != email.Trim() || email.Length > 256)) return "Invalid email address.";
        if (method is not null && !ContactMethods.Contains(method)) return "Preferred contact method must be Phone or Email.";
        return null;
    }

    private static async Task ClearOtherPrimariesAsync(URGuruDbContext db, Guid studentId, Guid keepId, CancellationToken ct)
    {
        foreach (var other in await db.GuardianContacts.Where(g => g.StudentProfileId == studentId && g.Id != keepId &&
                     g.IsPrimary && g.RemovedAtUtc == null).ToListAsync(ct))
            other.IsPrimary = false;
    }

    private static async Task<IResult> Add(Guid studentId, SaveGuardianRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, IDataProtectionProvider protection, TimeProvider time, CancellationToken ct)
    {
        if (request.FullName is null || request.Relationship is null)
            return ApiCommon.Problem(400, "Invalid guardian", "Full name and relationship are required.");
        var method = request.PreferredContactMethod ?? (string.IsNullOrWhiteSpace(request.Phone) ? "Email" : "Phone");
        if (Validate(request.FullName, request.Relationship, request.Phone, request.Email, method) is { } invalid)
            return ApiCommon.Problem(400, "Invalid guardian", invalid);
        if (string.IsNullOrWhiteSpace(request.Phone) && string.IsNullOrWhiteSpace(request.Email))
            return ApiCommon.Problem(400, "Contact required", "Provide a phone number or email.");
        if (method == "Phone" ? string.IsNullOrWhiteSpace(request.Phone) : string.IsNullOrWhiteSpace(request.Email))
            return ApiCommon.Problem(400, "Contact required", "The preferred contact method needs a value.");
        if (!await db.StudentProfiles.AnyAsync(s => s.Id == studentId, ct)) return ApiCommon.NotFound("Student");
        var active = await db.GuardianContacts.CountAsync(g => g.StudentProfileId == studentId && g.RemovedAtUtc == null, ct);
        if (active >= MaxGuardiansPerStudent)
            return ApiCommon.Problem(409, "Too many guardians", $"A student can have at most {MaxGuardiansPerStudent} guardians.");
        var p = Protector(protection);
        var now = time.GetUtcNow();
        var guardian = new GuardianContact
        {
            Id = Guid.NewGuid(), StudentProfileId = studentId, FullNameEncrypted = p.Protect(request.FullName.Trim()),
            RelationshipCode = request.Relationship,
            PhoneEncrypted = string.IsNullOrWhiteSpace(request.Phone) ? null : p.Protect(request.Phone.Trim()),
            EmailEncrypted = string.IsNullOrWhiteSpace(request.Email) ? null : p.Protect(request.Email.Trim()),
            PreferredContactMethod = method, IsPrimary = request.IsPrimary ?? active == 0,
            VerifiedAtUtc = request.Verified == true ? now : null, CreatedAtUtc = now
        };
        db.GuardianContacts.Add(guardian);
        if (guardian.IsPrimary) await ClearOtherPrimariesAsync(db, studentId, guardian.Id, ct);
        await TouchStudentAsync(db, studentId, now, ct);
        db.Audit(principal.UserId(), "GuardianLinked", "StudentProfile", studentId,
            $"Guardian ({guardian.RelationshipCode}) linked.", after: new { GuardianId = guardian.Id }, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/admin/students/{studentId}/guardians", ToDto(guardian, p));
    }

    private static async Task TouchStudentAsync(URGuruDbContext db, Guid studentId, DateTimeOffset now, CancellationToken ct)
    {
        var student = await db.StudentProfiles.SingleAsync(s => s.Id == studentId, ct);
        student.UpdatedAtUtc = now;
    }

    private static async Task<IResult> Update(Guid guardianId, SaveGuardianRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, IDataProtectionProvider protection, TimeProvider time, CancellationToken ct)
    {
        if (Validate(request.FullName, request.Relationship, request.Phone, request.Email, request.PreferredContactMethod)
            is { } invalid) return ApiCommon.Problem(400, "Invalid guardian", invalid);
        var guardian = await db.GuardianContacts.Include(g => g.Consents)
            .SingleOrDefaultAsync(g => g.Id == guardianId && g.RemovedAtUtc == null, ct);
        if (guardian is null) return ApiCommon.NotFound("Guardian");
        var p = Protector(protection);
        var now = time.GetUtcNow();
        if (request.FullName is not null) guardian.FullNameEncrypted = p.Protect(request.FullName.Trim());
        if (request.Relationship is not null) guardian.RelationshipCode = request.Relationship;
        if (request.Phone is not null) guardian.PhoneEncrypted = request.Phone.Trim() == "" ? null : p.Protect(request.Phone.Trim());
        if (request.Email is not null) guardian.EmailEncrypted = request.Email.Trim() == "" ? null : p.Protect(request.Email.Trim());
        if (request.PreferredContactMethod is not null) guardian.PreferredContactMethod = request.PreferredContactMethod;
        if (guardian.PhoneEncrypted is null && guardian.EmailEncrypted is null)
            return ApiCommon.Problem(400, "Contact required", "Keep at least a phone number or email.");
        if ((guardian.PreferredContactMethod == "Phone" ? guardian.PhoneEncrypted : guardian.EmailEncrypted) is null)
            return ApiCommon.Problem(400, "Contact required", "The preferred contact method needs a value.");
        if (request.Verified is not null) guardian.VerifiedAtUtc = request.Verified.Value ? guardian.VerifiedAtUtc ?? now : null;
        if (request.IsPrimary == true)
        {
            guardian.IsPrimary = true;
            await ClearOtherPrimariesAsync(db, guardian.StudentProfileId, guardian.Id, ct);
        }
        else if (request.IsPrimary == false) guardian.IsPrimary = false;
        guardian.UpdatedAtUtc = now;
        await TouchStudentAsync(db, guardian.StudentProfileId, now, ct);
        db.Audit(principal.UserId(), "GuardianUpdated", "StudentProfile", guardian.StudentProfileId,
            "Guardian contact updated.", after: new { GuardianId = guardian.Id }, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto(guardian, p));
    }

    private static async Task<IResult> Remove(Guid guardianId, string? reason, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var why = ApiCommon.Clean(reason);
        if (why is null || why.Length is < 10 or > 500)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required.");
        var guardian = await db.GuardianContacts.SingleOrDefaultAsync(g => g.Id == guardianId && g.RemovedAtUtc == null, ct);
        if (guardian is null) return ApiCommon.NotFound("Guardian");
        var now = time.GetUtcNow();
        guardian.RemovedAtUtc = now;
        guardian.IsPrimary = false;
        await TouchStudentAsync(db, guardian.StudentProfileId, now, ct);
        db.Audit(principal.UserId(), "GuardianUnlinked", "StudentProfile", guardian.StudentProfileId, why,
            after: new { GuardianId = guardian.Id }, at: now);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RecordConsent(Guid guardianId, RecordConsentRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, IDataProtectionProvider protection, TimeProvider time,
        CancellationToken ct)
    {
        var purpose = ApiCommon.Clean(request.PurposeCode);
        var version = ApiCommon.Clean(request.PolicyVersion);
        if (purpose is null || purpose.Length > 48 || version is null || version.Length > 32 ||
            !CaptureMethods.Contains(request.CapturedByMethod) || request.EvidenceRef?.Length > 256)
            return ApiCommon.Problem(400, "Invalid consent",
                "purposeCode (max 48), policyVersion (max 32) and capturedByMethod Admin|Phone|Paper|Online are required.");
        var guardian = await db.GuardianContacts.Include(g => g.Consents)
            .SingleOrDefaultAsync(g => g.Id == guardianId && g.RemovedAtUtc == null, ct);
        if (guardian is null) return ApiCommon.NotFound("Guardian");
        if (guardian.Consents.Any(c => c.PurposeCode == purpose && c.ConsentStatus == "Granted"))
            return ApiCommon.Problem(409, "Consent already recorded", "Revoke the existing consent for this purpose first.");
        var now = time.GetUtcNow();
        var consent = new ConsentRecord
        {
            Id = Guid.NewGuid(), GuardianContactId = guardian.Id, StudentProfileId = guardian.StudentProfileId,
            PurposeCode = purpose, PolicyVersion = version, CapturedByMethod = request.CapturedByMethod,
            EvidenceRef = ApiCommon.Clean(request.EvidenceRef), ConsentStatus = "Granted",
            RecordedByUserId = principal.UserId() ?? Guid.Empty, GrantedAtUtc = now
        };
        db.ConsentRecords.Add(consent);
        guardian.Consents.Add(consent);
        guardian.ConsentContactStatus = "Granted";
        guardian.UpdatedAtUtc = now;
        db.Audit(principal.UserId(), "GuardianConsentRecorded", "StudentProfile", guardian.StudentProfileId,
            $"Consent '{purpose}' ({version}) recorded via {request.CapturedByMethod}.",
            after: new { GuardianId = guardian.Id, ConsentId = consent.Id }, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/admin/students/{guardian.StudentProfileId}/guardians",
            ToDto(guardian, Protector(protection)));
    }

    private static async Task<IResult> RevokeConsent(Guid consentId, RevokeConsentRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, IDataProtectionProvider protection, TimeProvider time,
        CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length is < 10 or > 500)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required.");
        var consent = await db.ConsentRecords.SingleOrDefaultAsync(c => c.Id == consentId, ct);
        if (consent is null) return ApiCommon.NotFound("Consent");
        if (consent.ConsentStatus == "Revoked") return ApiCommon.Problem(409, "Already revoked");
        var now = time.GetUtcNow();
        consent.ConsentStatus = "Revoked";
        consent.RevokedAtUtc = now;
        consent.RevocationReason = reason;
        var guardian = await db.GuardianContacts.Include(g => g.Consents).SingleAsync(g => g.Id == consent.GuardianContactId, ct);
        guardian.ConsentContactStatus = guardian.Consents.Any(c => c.ConsentStatus == "Granted") ? "Granted" : "Revoked";
        guardian.UpdatedAtUtc = now;
        db.Audit(principal.UserId(), "GuardianConsentRevoked", "StudentProfile", consent.StudentProfileId, reason,
            after: new { GuardianId = guardian.Id, ConsentId = consent.Id }, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto(guardian, Protector(protection)));
    }
}
