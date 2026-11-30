using System.Net;
using System.Net.Http.Json;
using URGuru.Api.Admin;
using URGuru.Api.Classes;
using URGuru.Api.Identity;
using URGuru.Api.Profiles;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

public sealed class AdminTutorTests
{
    private static readonly Guid Chemistry = Guid.Parse("66666666-6666-6666-6666-666666666662");

    private static CreateTutorRequest Tutor(string email, string nic = "199012345678") => new(email, "Arun Kumar", nic,
        new DateOnly(1990, 5, 1), "+94 77 123 4567", "Jaffna", "Tamil", [Chemistry], "School teacher", 6, "A/L Chemistry");

    [Fact]
    public async Task Admin_added_tutor_stays_pending_until_the_existing_verification_workflow_approves()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();

        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/tutors", Tutor("bad-email")), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/tutors", Tutor("young@example.test") with
            { DateOfBirth = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-16) }), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/tutors", Tutor("x@example.test") with { TeachingMedium = "French" }),
            HttpStatusCode.BadRequest);

        var created = await Read<TutorInvitationResponse>(await admin.PostAsJsonAsync("/api/v1/admin/tutors",
            Tutor("arun@example.test")), HttpStatusCode.Created);
        Assert.True(created.EmailSent);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/tutors", Tutor("arun@example.test")), HttpStatusCode.Conflict);
        var detail = await Read<AdminTutorDetail>(await admin.GetAsync($"/api/v1/admin/tutors/{created.TutorId}"), HttpStatusCode.OK);
        Assert.Equal("InvitationPending", detail.Tutor.Status);
        Assert.False(detail.Tutor.Verified);
        Assert.Matches(@"^TE-\d{4}$", detail.Tutor.TutorCode);
        Assert.Equal("••••••••5678", detail.NicMasked);
        Assert.Equal(["Chemistry"], detail.Tutor.Subjects);

        // Tutor sets the password from the emailed link and sees a pre-filled draft application.
        await Expect(await kit.Anonymous.PostAsJsonAsync("/api/v1/auth/reset-password",
            new ResetRequest("arun@example.test", kit.Host.Email.ResetToken!, "Valid!Pass123")), HttpStatusCode.NoContent);
        var tutor = await kit.Authed("arun@example.test");
        var application = await Read<TeacherApplicationResponse>(await tutor.GetAsync("/api/v1/teachers/me/application"),
            HttpStatusCode.OK);
        Assert.Equal("Draft", application.Stage);
        Assert.Equal("Tamil", application.TeachingMedium);
        Assert.Contains(Chemistry, application.SubjectIds);
        Assert.False(application.NicFrontUploaded); // documents are still the tutor's job
        // Not approved: cannot create classes.
        Assert.Equal(HttpStatusCode.Forbidden, (await tutor.PostAsJsonAsync("/api/v1/teacher/classes", new { })).StatusCode);
        Assert.Equal("PendingVerification", Assert.Single((await Read<PagedResult<AdminTutorRow>>(await admin.GetAsync(
            "/api/v1/admin/tutors?status=PendingVerification"), HttpStatusCode.OK)).Items).Status);
        Assert.Contains(detail.History, h => h.ActionType == "TutorCreatedByAdmin");
    }

    [Fact]
    public async Task Verification_queue_groups_applications_by_review_stage()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        await kit.ApprovedTeacher("approved@example.test");
        var a = await Read<TutorInvitationResponse>(await admin.PostAsJsonAsync("/api/v1/admin/tutors", Tutor("a@example.test")), HttpStatusCode.Created);
        var b = await Read<TutorInvitationResponse>(await admin.PostAsJsonAsync("/api/v1/admin/tutors", Tutor("b@example.test", "199112345678")), HttpStatusCode.Created);
        await kit.Db(async db =>
        {
            var submitted = await db.TeacherProfiles.FindAsync(a.TutorId);
            submitted!.ApplicationStage = "Submitted";
            submitted.ApplicationSubmittedAtUtc = kit.Now;
            (await db.TeacherProfiles.FindAsync(b.TutorId))!.ApplicationStage = "InterviewPassed";
            return 0;
        });

        var stats = await Read<TutorVerificationStats>(await admin.GetAsync("/api/v1/admin/tutor-verification/stats"), HttpStatusCode.OK);
        Assert.Equal(2, stats.Total); // approved tutors are excluded
        Assert.Equal(1, stats.AwaitingPrecheck);
        Assert.Equal(1, stats.AwaitingFinal);
        var precheck = await Read<PagedResult<AdminTutorRow>>(await admin.GetAsync(
            "/api/v1/admin/tutor-verification?status=AwaitingPrecheck"), HttpStatusCode.OK);
        Assert.Equal(a.TutorId, Assert.Single(precheck.Items).TutorId);
        await Expect(await admin.GetAsync("/api/v1/admin/tutor-verification?status=Approved"), HttpStatusCode.BadRequest);
        Assert.StartsWith("Tutor code", (await (await admin.GetAsync("/api/v1/admin/tutor-verification/export.csv"))
            .Content.ReadAsStringAsync()).TrimStart('﻿'));

        // The existing pre-check decision moves the application on.
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/teacher-applications/{a.TutorId}/precheck",
            new PrecheckDecisionRequest("Prechecked", "NIC evidence verified")), HttpStatusCode.OK);
        Assert.Equal(1, (await Read<TutorVerificationStats>(await admin.GetAsync("/api/v1/admin/tutor-verification/stats"),
            HttpStatusCode.OK)).Interview);
    }

    [Fact]
    public async Task Admin_lists_counts_edits_hides_resets_and_exports_tutors()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (_, teacherId, _) = await kit.ApprovedTeacher("nisha@example.test");
        var (_, studentId, _) = await kit.Student("pupil@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherId);
        await kit.GrantEnrollment(studentId, batchId, adminId);
        await Read<TutorInvitationResponse>(await admin.PostAsJsonAsync("/api/v1/admin/tutors", Tutor("pending@example.test")),
            HttpStatusCode.Created);

        var all = await Read<PagedResult<AdminTutorRow>>(await admin.GetAsync("/api/v1/admin/tutors?sort=code"), HttpStatusCode.OK);
        Assert.Equal(2, all.TotalCount);
        var nisha = all.Items.Single(r => r.TutorId == teacherId);
        Assert.Equal("Active", nisha.Status);
        Assert.Equal(1, nisha.Students);
        Assert.Equal(1, nisha.Classes);
        await Expect(await admin.GetAsync("/api/v1/admin/tutors?status=Bogus"), HttpStatusCode.BadRequest);

        var stats = await Read<AdminTutorStats>(await admin.GetAsync("/api/v1/admin/tutors/stats"), HttpStatusCode.OK);
        Assert.Equal(2, stats.Total);
        Assert.Equal(1, stats.Active);
        Assert.Equal(1, stats.PendingVerification);

        // Hide from public search via the existing publication endpoint.
        await admin.PatchAsJsonAsync($"/api/v1/admin/teachers/{teacherId}/publication",
            new TeacherPublicationRequest(false, "Profile photo review"));
        Assert.Equal("Hidden", (await Read<AdminTutorDetail>(await admin.GetAsync($"/api/v1/admin/tutors/{teacherId}"),
            HttpStatusCode.OK)).Tutor.Status);

        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/tutors/{teacherId}", new UpdateTutorRequest(
            null, null, null, null, null, null, null, null, null, "200012345678", null, "Fix NIC typo please")), HttpStatusCode.Conflict);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/tutors/{teacherId}", new UpdateTutorRequest(
            "Nisha P", null, null, null, null, null, null, null, null, null, null, "short")), HttpStatusCode.BadRequest);
        var edited = await Read<AdminTutorDetail>(await admin.PatchAsJsonAsync($"/api/v1/admin/tutors/{teacherId}",
            new UpdateTutorRequest("Nisha Perera", "+94 71 000 1111", "Kandy", "Physics & Chemistry", null, "Sinhala",
                [Chemistry], null, 4, null, null, "Updated after tutor phone call")), HttpStatusCode.OK);
        Assert.Equal("Nisha Perera", edited.Tutor.FullName);
        Assert.Equal("Sinhala", edited.Tutor.TeachingMedium);
        Assert.Equal("Kandy", edited.DistrictCity);
        Assert.Contains(edited.History, h => h.ActionType == "TutorUpdatedByAdmin");
        Assert.Single(edited.ClassList);

        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/tutors/{teacherId}/password-reset",
            new AdminPasswordResetRequest("Tutor forgot the password")), HttpStatusCode.Accepted);
        await Expect(await admin.PostAsync($"/api/v1/admin/tutors/{teacherId}/invitation", null), HttpStatusCode.Conflict);

        var csv = await (await admin.GetAsync("/api/v1/admin/tutors/export.csv")).Content.ReadAsStringAsync();
        Assert.StartsWith("Tutor code,Full name", csv.TrimStart('﻿'));
        Assert.Contains("Nisha Perera", csv);
    }
}
