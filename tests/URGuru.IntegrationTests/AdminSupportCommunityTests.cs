using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Admin;
using URGuru.Api.Classes;
using URGuru.Api.Community;
using URGuru.Api.Demos;
using URGuru.Api.Notifications;
using URGuru.Api.Support;
using URGuru.Modules.Media.Domain;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

public sealed class AdminSupportCommunityTests
{
    [Fact]
    public async Task Admin_publication_demo_moderation_capacity_and_suspension()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("pub-teacher@example.test");
        var (student, studentProfileId, studentUserId) = await kit.Student("pub-student@example.test");
        var (classId, batchId) = await kit.PublishedClassWithBatch(teacherProfileId, capacity: 5);
        await kit.GrantEnrollment(studentProfileId, batchId, adminId);

        // Teacher publication hides profile + classes from public discovery.
        Assert.Equal(HttpStatusCode.OK, (await kit.Anonymous.GetAsync($"/api/v1/classes/{classId}")).StatusCode);
        await Read<TeacherPublicationResponse>(await admin.PatchAsJsonAsync(
            $"/api/v1/admin/teachers/{teacherProfileId}/publication",
            new TeacherPublicationRequest(false, "Profile review")), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.NotFound, (await kit.Anonymous.GetAsync($"/api/v1/classes/{classId}")).StatusCode);
        await Read<TeacherPublicationResponse>(await admin.PatchAsJsonAsync(
            $"/api/v1/admin/teachers/{teacherProfileId}/publication",
            new TeacherPublicationRequest(true, "Review passed")), HttpStatusCode.OK);

        // Class publication.
        Assert.Equal("Draft", (await Read<ClassPublicationResponse>(await admin.PatchAsJsonAsync(
            $"/api/v1/admin/classes/{classId}/publication", new ClassPublicationRequest(false, "Pricing check")),
            HttpStatusCode.OK)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await kit.Anonymous.GetAsync($"/api/v1/classes/{classId}")).StatusCode);
        Assert.Equal("Published", (await Read<ClassPublicationResponse>(await admin.PatchAsJsonAsync(
            $"/api/v1/admin/classes/{classId}/publication", new ClassPublicationRequest(true, "OK")),
            HttpStatusCode.OK)).Status);

        // Demo moderation: uploaded demo awaiting review becomes public only after approval.
        var demoId = await kit.Db(db =>
        {
            var demo = new DemoVideo
            {
                Id = Guid.NewGuid(), TeacherProfileId = teacherProfileId, ClassOfferingId = classId, Title = "Intro",
                SecureStorageKey = "demos/x/y.mp4", FileSizeBytes = 12, DurationSeconds = 30, RightsDeclared = true,
                RightsEvidence = "Own recording", ProcessingStatus = DemoVideoProcessingStatus.Processing,
                UploadedAtUtc = kit.Now.AddMinutes(-5)
            };
            db.DemoVideos.Add(demo);
            return Task.FromResult(demo.Id);
        });
        var pending = await Read<PagedResult<PendingDemoRow>>(await admin.GetAsync("/api/v1/admin/demos/pending"),
            HttpStatusCode.OK);
        Assert.Equal(demoId, Assert.Single(pending.Items).Id);
        Assert.Empty(await Read<List<PublicDemoVideoDto>>(await kit.Anonymous.GetAsync($"/api/v1/classes/{classId}/demos"),
            HttpStatusCode.OK));
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/demos/{demoId}/decision",
            new DemoDecisionRequest("Maybe", "x")), HttpStatusCode.BadRequest);
        var decided = await Read<DemoDecisionResponse>(await admin.PostAsJsonAsync($"/api/v1/admin/demos/{demoId}/decision",
            new DemoDecisionRequest("Approve", "Meets guidelines")), HttpStatusCode.OK);
        Assert.Equal("Approved", decided.ModerationStatus);
        Assert.Single(await Read<List<PublicDemoVideoDto>>(await kit.Anonymous.GetAsync($"/api/v1/classes/{classId}/demos"),
            HttpStatusCode.OK));
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/demos/{demoId}/decision",
            new DemoDecisionRequest("Reject", "Changed mind")), HttpStatusCode.Conflict);

        // Capacity: max 20 and never below occupied seats.
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/capacity",
            new BatchCapacityRequest(21, "Too big")), HttpStatusCode.BadRequest);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/capacity",
            new BatchCapacityRequest(0, "Too small")), HttpStatusCode.BadRequest);
        var cap = await Read<BatchCapacityResponse>(await admin.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/capacity",
            new BatchCapacityRequest(1, "Small group")), HttpStatusCode.OK);
        Assert.Equal(1, cap.OccupiedSeats);
        Assert.Equal(0, cap.AvailableSeats);

        // Suspension revokes access immediately; reactivation requires a fresh login.
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/api/v1/notifications")).StatusCode);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/users/{adminId}/status",
            new UserStatusRequest("Suspended", "Trying to suspend myself")), HttpStatusCode.Conflict);
        var suspended = await Read<AdminUserRow>(await admin.PatchAsJsonAsync($"/api/v1/admin/users/{studentUserId}/status",
            new UserStatusRequest("Suspended", "Safety review pending")), HttpStatusCode.OK);
        Assert.NotNull(suspended.SuspendedAtUtc);
        Assert.Equal(HttpStatusCode.Unauthorized, (await student.GetAsync("/api/v1/notifications")).StatusCode);
        await Read<AdminUserRow>(await admin.PatchAsJsonAsync($"/api/v1/admin/users/{studentUserId}/status",
            new UserStatusRequest("Active", "Cleared after review")), HttpStatusCode.OK);
        var relogged = await kit.Authed("pub-student@example.test");
        Assert.Equal(HttpStatusCode.OK, (await relogged.GetAsync("/api/v1/notifications")).StatusCode);

        var users = await Read<PagedResult<AdminUserRow>>(await admin.GetAsync("/api/v1/admin/users?role=Teacher"),
            HttpStatusCode.OK);
        Assert.All(users.Items, u => Assert.Contains("Teacher", u.Roles));
        var audits = await Read<PagedResult<AuditLogRow>>(await admin.GetAsync(
            $"/api/v1/admin/audit-logs?entityId={studentUserId}"), HttpStatusCode.OK);
        Assert.Contains(audits.Items, a => a.ActionType == "UserSuspended");
        var dash = await Read<AdminDashboardResponse>(await admin.GetAsync("/api/v1/admin/dashboard/summary"),
            HttpStatusCode.OK);
        Assert.Equal(1, dash.PublishedClasses);
        await Expect(await teacher.GetAsync("/api/v1/admin/users"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Safeguarding_case_is_prioritised_audited_and_reporter_notified()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (student, _, _) = await kit.Student("reporter@example.test");
        var (other, _, _) = await kit.Student("other-reporter@example.test");

        await Expect(await student.PostAsJsonAsync("/api/v1/support/cases",
            new CreateSupportCaseRequest("Gossip", "x", "y")), HttpStatusCode.BadRequest);
        var created = await Read<MySupportCaseDto>(await student.PostAsJsonAsync("/api/v1/support/cases",
            new CreateSupportCaseRequest("Safeguarding", "Uncomfortable message", "A user sent me private messages.")),
            HttpStatusCode.Created);
        Assert.Single((await Read<PagedResult<MySupportCaseDto>>(await student.GetAsync("/api/v1/support/me/cases"),
            HttpStatusCode.OK)).Items);
        Assert.Empty((await Read<PagedResult<MySupportCaseDto>>(await other.GetAsync("/api/v1/support/me/cases"),
            HttpStatusCode.OK)).Items);
        await Expect(await student.GetAsync("/api/v1/admin/support/cases"), HttpStatusCode.Forbidden);

        var queue = await Read<PagedResult<AdminSupportCaseRow>>(await admin.GetAsync(
            "/api/v1/admin/support/cases?caseType=Safeguarding"), HttpStatusCode.OK);
        Assert.Equal("High", Assert.Single(queue.Items).Priority);
        Assert.True((await Read<UnreadCountResponse>(await admin.GetAsync("/api/v1/notifications/unread-count"),
            HttpStatusCode.OK)).UnreadCount >= 1);
        await Read<AdminSupportCaseDetail>(await admin.GetAsync($"/api/v1/admin/support/cases/{created.Id}"), HttpStatusCode.OK);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/support/cases/{created.Id}",
            new UpdateSupportCaseRequest(null, "Low", null, "Downgrade", null)), HttpStatusCode.BadRequest);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/support/cases/{created.Id}",
            new UpdateSupportCaseRequest("Escalated", null, null, "", null)), HttpStatusCode.BadRequest);
        var escalated = await Read<AdminSupportCaseDetail>(await admin.PatchAsJsonAsync(
            $"/api/v1/admin/support/cases/{created.Id}",
            new UpdateSupportCaseRequest("Escalated", "Critical", null, "Escalated to safeguarding lead", null)),
            HttpStatusCode.OK);
        Assert.Equal("Critical", escalated.Priority);
        var resolved = await Read<AdminSupportCaseDetail>(await admin.PatchAsJsonAsync(
            $"/api/v1/admin/support/cases/{created.Id}",
            new UpdateSupportCaseRequest("Resolved", null, null, "Account actioned", "We have taken action. Thank you.")),
            HttpStatusCode.OK);
        Assert.NotNull(resolved.ResolvedAtUtc);
        Assert.Equal(3, resolved.Actions.Count);
        var feed = await Read<PagedResult<NotificationDto>>(await student.GetAsync(
            "/api/v1/notifications?type=SupportCaseUpdated"), HttpStatusCode.OK);
        Assert.Contains(feed.Items, n => n.Message == "We have taken action. Thank you.");
        Assert.True(await kit.Db(db => db.AuditLogs.AnyAsync(a => a.ActionType == "SafeguardingCaseViewed")));
    }

    [Fact]
    public async Task Forum_posts_teacher_answers_reports_and_moderation()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (teacher, _, _) = await kit.ApprovedTeacher("forum-teacher@example.test");
        var (s1, _, _) = await kit.Student("forum1@example.test");
        var (s2, _, _) = await kit.Student("forum2@example.test");
        var (s3, _, _) = await kit.Student("forum3@example.test");

        await Expect(await s1.PostAsJsonAsync("/api/v1/community/posts",
            new CreatePostRequest(ChemistryId, "Link", "see https://example.com")), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync("/api/v1/community/posts",
            new CreatePostRequest(ChemistryId, "Admin", "hello")), HttpStatusCode.Forbidden);
        var post = await Read<ForumPostDto>(await s1.PostAsJsonAsync("/api/v1/community/posts",
            new CreatePostRequest(ChemistryId, "Benzene stability", "Why is benzene so stable?")), HttpStatusCode.Created);
        var answer = await Read<ForumCommentDto>(await teacher.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments",
            new CreateCommentRequest("Resonance delocalises the pi electrons.", null)), HttpStatusCode.Created);
        Assert.True(answer.IsTeacherAnswer);
        var reply = await Read<ForumCommentDto>(await s2.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments",
            new CreateCommentRequest("Thanks!", answer.Id)), HttpStatusCode.Created);
        Assert.False(reply.IsTeacherAnswer);
        Assert.Equal(2, (await Read<List<ForumCommentDto>>(await s3.GetAsync($"/api/v1/community/posts/{post.Id}/comments"),
            HttpStatusCode.OK)).Count);
        var listed = await Read<PagedResult<ForumPostDto>>(await s3.GetAsync($"/api/v1/community/posts?subjectId={ChemistryId}"),
            HttpStatusCode.OK);
        Assert.Equal(2, Assert.Single(listed.Items).CommentCount);

        // Three distinct reporters auto-flag; duplicate reports are rejected.
        await Read<ForumReportDto>(await s2.PostAsJsonAsync("/api/v1/community/reports",
            new ReportContentRequest(post.Id, null, "Off topic")), HttpStatusCode.Created);
        await Expect(await s2.PostAsJsonAsync("/api/v1/community/reports",
            new ReportContentRequest(post.Id, null, "Again")), HttpStatusCode.Conflict);
        await s3.PostAsJsonAsync("/api/v1/community/reports", new ReportContentRequest(post.Id, null, "Spam"));
        await teacher.PostAsJsonAsync("/api/v1/community/reports", new ReportContentRequest(post.Id, null, "Spam"));
        Assert.Equal("Flagged", (await Read<PagedResult<ForumPostDto>>(await s3.GetAsync("/api/v1/community/posts"),
            HttpStatusCode.OK)).Items.Single().Status);

        var reports = await Read<PagedResult<AdminForumReportRow>>(await admin.GetAsync(
            "/api/v1/admin/community/reports?status=Pending"), HttpStatusCode.OK);
        Assert.Equal(3, reports.TotalCount);
        var moderated = await Read<ModerationResult>(await admin.PatchAsJsonAsync(
            $"/api/v1/admin/community/content/{post.Id}/status",
            new ModerateContentRequest("Post", "Hidden", "Violates forum rules")), HttpStatusCode.OK);
        Assert.Equal(3, moderated.ReportsResolved);
        Assert.Empty((await Read<PagedResult<ForumPostDto>>(await s3.GetAsync("/api/v1/community/posts"),
            HttpStatusCode.OK)).Items);
        await Expect(await s3.GetAsync($"/api/v1/community/posts/{post.Id}/comments"), HttpStatusCode.NotFound);
        await Expect(await s1.PatchAsJsonAsync($"/api/v1/admin/community/content/{post.Id}/status",
            new ModerateContentRequest("Post", "Active", "undo")), HttpStatusCode.Forbidden);
    }
}
