using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Admin;
using URGuru.Api.Classes;
using URGuru.Api.Identity;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

public sealed class AdminStudentGuardianTests
{
    private static readonly Guid BioStream = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid MathsStream = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid Biology = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid CombinedMaths = Guid.Parse("66666666-6666-6666-6666-666666666664");

    [Fact]
    public async Task Admin_adds_student_who_sets_password_from_invitation_and_admin_can_reset_it()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (selfRegistered, selfProfileId, _) = await kit.Student("self@example.test");

        // Validation.
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/students", new CreateStudentRequest(
            "not-an-email", "X", 12, "Tamil", BioStream, null, null, null)), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/students", new CreateStudentRequest(
            "new@example.test", "New Student", 12, "Tamil", BioStream, null, null, [CombinedMaths])), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/students", new CreateStudentRequest(
            "self@example.test", "Dup", 12, "Tamil", BioStream, null, null, null)), HttpStatusCode.Conflict);
        await Expect(await selfRegistered.PostAsJsonAsync("/api/v1/admin/students", new CreateStudentRequest(
            "x@example.test", "X", 12, "Tamil", BioStream, null, null, null)), HttpStatusCode.Forbidden);

        var invite = await Read<StudentInvitationResponse>(await admin.PostAsJsonAsync("/api/v1/admin/students",
            new CreateStudentRequest("new@example.test", "Nimal Fernando", 13, "Sinhala", BioStream, "Royal College",
                "Colombo", [Biology])), HttpStatusCode.Created);
        Assert.True(invite.EmailSent);
        var token = kit.Host.Email.ResetToken!;
        var detail = await Read<AdminStudentDetail>(await admin.GetAsync($"/api/v1/admin/students/{invite.StudentId}"),
            HttpStatusCode.OK);
        Assert.Equal("InvitationPending", detail.Student.Status);
        Assert.False(detail.PasswordSet);
        Assert.Matches(@"^ST-\d{4}$", detail.Student.StudentCode);
        Assert.Equal(["Biology"], detail.Student.Subjects);
        Assert.Contains(detail.History, h => h.ActionType == "StudentCreatedByAdmin");
        // Self-registered students get codes too, and codes are unique.
        var selfCode = await kit.Db(db => db.StudentProfiles.Where(s => s.Id == selfProfileId).Select(s => s.StudentCode).SingleAsync());
        Assert.Matches(@"^ST-\d{4}$", selfCode);
        Assert.NotEqual(selfCode, detail.Student.StudentCode);

        // The admin never sets a password: the student uses the emailed link.
        Assert.Equal(HttpStatusCode.Unauthorized, (await kit.Anonymous.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("new@example.test", "Valid!Pass123"))).StatusCode);
        await Expect(await admin.PostAsync($"/api/v1/admin/students/{invite.StudentId}/invitation", null), HttpStatusCode.Accepted);
        token = kit.Host.Email.ResetToken!;
        await Expect(await kit.Anonymous.PostAsJsonAsync("/api/v1/auth/reset-password",
            new ResetRequest("new@example.test", token, "Valid!Pass123")), HttpStatusCode.NoContent);
        var student = await kit.Authed("new@example.test");
        Assert.Equal("Active", (await Read<AdminStudentDetail>(await admin.GetAsync(
            $"/api/v1/admin/students/{invite.StudentId}"), HttpStatusCode.OK)).Student.Status);
        await Expect(await admin.PostAsync($"/api/v1/admin/students/{invite.StudentId}/invitation", null), HttpStatusCode.Conflict);

        // Forgotten password: admin sends a reset link and signs the student out everywhere.
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/students/{invite.StudentId}/password-reset",
            new AdminPasswordResetRequest("short")), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/students/{invite.StudentId}/password-reset",
            new AdminPasswordResetRequest("Student called support: forgot password")), HttpStatusCode.Accepted);
        Assert.Equal(HttpStatusCode.Unauthorized, (await student.GetAsync("/api/v1/notifications")).StatusCode);
        await Expect(await kit.Anonymous.PostAsJsonAsync("/api/v1/auth/reset-password",
            new ResetRequest("new@example.test", kit.Host.Email.ResetToken!, "Another!Pass456")), HttpStatusCode.NoContent);
        await kit.Authed("new@example.test", "Another!Pass456");
        var history = (await Read<AdminStudentDetail>(await admin.GetAsync($"/api/v1/admin/students/{invite.StudentId}"),
            HttpStatusCode.OK)).History;
        Assert.Contains(history, h => h.ActionType == "StudentPasswordResetByAdmin");
    }

    [Fact]
    public async Task Admin_lists_filters_sorts_counts_edits_and_exports_students()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (_, aliceId, aliceUserId) = await kit.Student("alice@example.test");
        await kit.Student("bob@example.test");
        await kit.Db(async db =>
        {
            (await db.Users.SingleAsync(u => u.Email == "alice@example.test")).FullName = "=HYPERLINK(evil)";
            (await db.Users.SingleAsync(u => u.Email == "bob@example.test")).FullName = "Bob Silva";
            return 0;
        });
        await Read<StudentInvitationResponse>(await admin.PostAsJsonAsync("/api/v1/admin/students",
            new CreateStudentRequest("carol@example.test", "Carol Perera", 12, "English", MathsStream, null, null,
                [CombinedMaths])), HttpStatusCode.Created);
        await admin.PatchAsJsonAsync($"/api/v1/admin/users/{aliceUserId}/status",
            new UserStatusRequest("Suspended", "Repeated policy violation"));

        var all = await Read<PagedResult<AdminStudentRow>>(await admin.GetAsync("/api/v1/admin/students?sort=name"),
            HttpStatusCode.OK);
        Assert.Equal(3, all.TotalCount);
        Assert.Equal(["=HYPERLINK(evil)", "Bob Silva", "Carol Perera"], all.Items.Select(r => r.FullName).ToArray());
        var za = await Read<PagedResult<AdminStudentRow>>(await admin.GetAsync("/api/v1/admin/students?sort=-name"),
            HttpStatusCode.OK);
        Assert.Equal("Carol Perera", za.Items[0].FullName);
        Assert.Equal("Suspended", Assert.Single((await Read<PagedResult<AdminStudentRow>>(await admin.GetAsync(
            "/api/v1/admin/students?status=Suspended"), HttpStatusCode.OK)).Items).Status);
        Assert.Equal("Carol Perera", Assert.Single((await Read<PagedResult<AdminStudentRow>>(await admin.GetAsync(
            "/api/v1/admin/students?search=Combined"), HttpStatusCode.OK)).Items).FullName); // subject search
        var code = all.Items[1].StudentCode;
        Assert.Equal("Bob Silva", Assert.Single((await Read<PagedResult<AdminStudentRow>>(await admin.GetAsync(
            $"/api/v1/admin/students?search={code}"), HttpStatusCode.OK)).Items).FullName);
        await Expect(await admin.GetAsync("/api/v1/admin/students?sort=bogus"), HttpStatusCode.BadRequest);

        var stats = await Read<AdminStudentStats>(await admin.GetAsync("/api/v1/admin/students/stats"), HttpStatusCode.OK);
        Assert.Equal(3, stats.Total);
        Assert.Equal(1, stats.Active);
        Assert.Equal(1, stats.Suspended);
        Assert.Equal(1, stats.InvitationPending);
        Assert.Equal(2, stats.NeedsAttention);

        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/students/{aliceId}",
            new UpdateStudentRequest(null, 13, null, null, null, null, null, "short")), HttpStatusCode.BadRequest);
        var edited = await Read<AdminStudentDetail>(await admin.PatchAsJsonAsync($"/api/v1/admin/students/{aliceId}",
            new UpdateStudentRequest("Alice Raj", 13, "English", null, "Jaffna Hindu", null, [Biology],
                "Corrected details after parent call")), HttpStatusCode.OK);
        Assert.Equal(13, edited.Student.Grade);
        Assert.Equal("Alice Raj", edited.Student.FullName);
        Assert.Contains(edited.History, h => h.ActionType == "StudentUpdatedByAdmin");
        Assert.Contains(edited.History, h => h.ActionType == "UserSuspended");

        await kit.Db(async db => (await db.Users.SingleAsync(u => u.Id == aliceUserId)).FullName = "=HYPERLINK(evil)");
        var csv = await admin.GetAsync("/api/v1/admin/students/export.csv?sort=code");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        var text = await csv.Content.ReadAsStringAsync();
        Assert.StartsWith("Student code,Full name", text.TrimStart('﻿'));
        Assert.Contains("\"'=HYPERLINK(evil)\"", text); // formula neutralised
        Assert.Contains("Carol Perera", text);
    }

    [Fact]
    public async Task Admin_links_guardians_with_encrypted_contacts_and_consent_lifecycle()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (_, studentId, _) = await kit.Student("ward@example.test");

        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/students/{studentId}/guardians",
            new SaveGuardianRequest("Mrs Kumar", "Mother", null, null, null, null, null)), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/students/{studentId}/guardians",
            new SaveGuardianRequest("Mrs Kumar", "Aunt-ish", "+94 77 123 4567", null, null, null, null)), HttpStatusCode.BadRequest);
        var mother = await Read<GuardianDto>(await admin.PostAsJsonAsync($"/api/v1/admin/students/{studentId}/guardians",
            new SaveGuardianRequest("Mrs Kumar", "Mother", "+94 77 123 4567", "mother@example.test", null, null, true)),
            HttpStatusCode.Created);
        Assert.True(mother.IsPrimary);
        Assert.True(mother.Verified);
        Assert.Equal("+94 77 123 4567", mother.Phone);
        var stored = await kit.Db(db => db.GuardianContacts.Where(g => g.Id == mother.Id)
            .Select(g => new { g.FullNameEncrypted, g.PhoneEncrypted }).SingleAsync());
        Assert.DoesNotContain("Kumar", stored.FullNameEncrypted);
        Assert.DoesNotContain("123", stored.PhoneEncrypted);

        var father = await Read<GuardianDto>(await admin.PostAsJsonAsync($"/api/v1/admin/students/{studentId}/guardians",
            new SaveGuardianRequest("Mr Kumar", "Father", null, "father@example.test", "Email", true, null)),
            HttpStatusCode.Created);
        var guardians = await Read<List<GuardianDto>>(await admin.GetAsync($"/api/v1/admin/students/{studentId}/guardians"),
            HttpStatusCode.OK);
        Assert.Single(guardians, g => g.IsPrimary);
        Assert.Equal(father.Id, guardians.Single(g => g.IsPrimary).Id);
        Assert.True((await Read<AdminStudentDetail>(await admin.GetAsync($"/api/v1/admin/students/{studentId}"),
            HttpStatusCode.OK)).Student.GuardianLinked);

        var consented = await Read<GuardianDto>(await admin.PostAsJsonAsync($"/api/v1/admin/guardians/{mother.Id}/consents",
            new RecordConsentRequest("PlatformUse", "2026.1", "Paper", "FORM-001")), HttpStatusCode.Created);
        Assert.Equal("Granted", consented.ConsentStatus);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/guardians/{mother.Id}/consents",
            new RecordConsentRequest("PlatformUse", "2026.1", "Paper", null)), HttpStatusCode.Conflict);
        var revoked = await Read<GuardianDto>(await admin.PostAsJsonAsync(
            $"/api/v1/admin/consents/{consented.Consents[0].Id}/revoke",
            new RevokeConsentRequest("Parent withdrew consent by phone")), HttpStatusCode.OK);
        Assert.Equal("Revoked", revoked.ConsentStatus);

        var list = await Read<PagedResult<AdminGuardianRow>>(await admin.GetAsync("/api/v1/admin/guardians?consentStatus=Revoked"),
            HttpStatusCode.OK);
        Assert.Equal("Mrs Kumar", Assert.Single(list.Items).FullName);

        await Expect(await admin.DeleteAsync($"/api/v1/admin/guardians/{mother.Id}"), HttpStatusCode.BadRequest);
        await Expect(await admin.DeleteAsync($"/api/v1/admin/guardians/{mother.Id}?reason=Duplicate%20contact%20entry"),
            HttpStatusCode.NoContent);
        await Expect(await admin.DeleteAsync($"/api/v1/admin/guardians/{father.Id}?reason=Moved%20abroad%20per%20school"),
            HttpStatusCode.NoContent);
        Assert.False((await Read<AdminStudentDetail>(await admin.GetAsync($"/api/v1/admin/students/{studentId}"),
            HttpStatusCode.OK)).Student.GuardianLinked);
        // Consent evidence is retained after unlinking.
        Assert.Equal(1, await kit.Db(db => db.ConsentRecords.CountAsync()));
    }
}
