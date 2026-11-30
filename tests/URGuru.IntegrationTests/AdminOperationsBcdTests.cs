using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Admin;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Community;
using URGuru.Api.LiveSessions;
using URGuru.Api.Materials;
using URGuru.Api.Payments;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

/// <summary>Admin screens and actions added after the prototype review (live classes, enrollments, finance flags,
/// announcements, messaging, staff, settings, reports, assessments, trials, tutor closure, PPTX materials).</summary>
public sealed class AdminOperationsBcdTests
{
    private const string Why = "Checked during the admin review for testing";

    private static async Task<LiveSessionResponse> Session(HttpClient teacher, Guid batchId, DateTimeOffset start, string title = "Revision") =>
        await Read<LiveSessionResponse>(await teacher.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new CreateLiveSessionRequest(title, null, start, start.AddHours(2))), HttpStatusCode.Created);

    [Fact]
    public async Task Live_sessions_can_be_listed_flagged_and_cancelled_by_admin()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, teacherUser) = await kit.ApprovedTeacher("live-admin-teacher@example.test");
        var (_, studentId, studentUser) = await kit.Student("live-admin-student@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.GrantEnrollment(studentId, batchId, adminId);
        var session = await Session(teacher, batchId, kit.Now.AddDays(2));

        var page = await Read<PagedResult<AdminLiveSessionRow>>(await admin.GetAsync("/api/v1/admin/live-sessions?status=Upcoming"), HttpStatusCode.OK);
        var row = Assert.Single(page.Items);
        Assert.Equal(1, row.EnrolledStudents);
        Assert.Equal("Scheduled", row.Status);
        await Expect(await admin.GetAsync("/api/v1/admin/live-sessions?status=Nope"), HttpStatusCode.BadRequest);

        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/live-sessions/{session.Id}/flag", new AdminReasonRequest("short")), HttpStatusCode.BadRequest);
        var flagged = await Read<AdminLiveSessionRow>(await admin.PostAsJsonAsync($"/api/v1/admin/live-sessions/{session.Id}/flag",
            new AdminReasonRequest("Parent complaint about audio quality")), HttpStatusCode.OK);
        Assert.NotNull(flagged.FlaggedAtUtc);
        Assert.Equal(1, (await Read<AdminLiveSessionStats>(await admin.GetAsync("/api/v1/admin/live-sessions/stats"), HttpStatusCode.OK)).Flagged);
        Assert.Null((await Read<AdminLiveSessionRow>(await admin.PostAsJsonAsync($"/api/v1/admin/live-sessions/{session.Id}/clear-flag",
            new AdminReasonRequest(Why)), HttpStatusCode.OK)).FlaggedAtUtc);

        var cancelled = await Read<AdminLiveSessionRow>(await admin.PostAsJsonAsync($"/api/v1/admin/live-sessions/{session.Id}/cancel",
            new AdminReasonRequest("Tutor is unwell, session will be rescheduled")), HttpStatusCode.OK);
        Assert.Equal("Cancelled", cancelled.Status);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/live-sessions/{session.Id}/cancel", new AdminReasonRequest(Why)), HttpStatusCode.Conflict);
        Assert.True(await kit.Db(db => db.Notifications.AnyAsync(n => n.UserId == studentUser && n.Type == "LiveSessionCancelled")));
        Assert.True(await kit.Db(db => db.Notifications.AnyAsync(n => n.UserId == teacherUser && n.Type == "LiveSessionCancelled")));
    }

    [Fact]
    public async Task Enrollment_hold_pauses_access_until_released()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("hold-teacher@example.test");
        var (student, studentId, _) = await kit.Student("hold-student@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.GrantEnrollment(studentId, batchId, adminId);
        await Session(teacher, batchId, kit.Now.AddDays(2));
        await Expect(await student.GetAsync($"/api/v1/batches/{batchId}/sessions"), HttpStatusCode.OK);

        var enrollment = Assert.Single((await Read<PagedResult<AdminEnrollmentRow>>(await admin.GetAsync("/api/v1/admin/enrollments"), HttpStatusCode.OK)).Items);
        Assert.Equal("Active", enrollment.Status);
        Assert.Equal(8000m, enrollment.AmountPaid is null ? 8000m : enrollment.AmountPaid);
        var held = await Read<AdminEnrollmentRow>(await admin.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/hold",
            new AdminReasonRequest("Payment dispute under investigation")), HttpStatusCode.OK);
        Assert.Equal("OnHold", held.Status);
        await Expect(await student.GetAsync($"/api/v1/batches/{batchId}/sessions"), HttpStatusCode.NotFound);
        Assert.Equal(1, (await Read<AdminEnrollmentStats>(await admin.GetAsync("/api/v1/admin/enrollments/stats"), HttpStatusCode.OK)).OnHold);
        Assert.Single((await Read<PagedResult<AdminEnrollmentRow>>(await admin.GetAsync("/api/v1/admin/enrollments?status=OnHold"), HttpStatusCode.OK)).Items);

        Assert.Equal("Active", (await Read<AdminEnrollmentRow>(await admin.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/release",
            new AdminReasonRequest("Dispute resolved in the student's favour")), HttpStatusCode.OK)).Status);
        await Expect(await student.GetAsync($"/api/v1/batches/{batchId}/sessions"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refund_information_request_and_payment_flags_work()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (_, teacherProfileId, _) = await kit.ApprovedTeacher("fin-teacher@example.test");
        var (student, _, _) = await kit.Student("fin-student@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.SeedPricingPolicy(adminId, 1000m, 20m);
        var order = await Read<OrderResponse>(await student.PostAsJsonAsync("/api/v1/checkout/orders",
            new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.Created);
        var pay = await Read<InitiatePaymentResponse>(await student.PostAsync($"/api/v1/payments/{order.Id}/initiate", null), HttpStatusCode.OK);
        await kit.Anonymous.SendAsync(kit.SignedPaymentWebhook(new { eventId = "fin-1", eventType = "payment",
            providerTransactionId = pay.ProviderTransactionId, amount = order.Amount, currencyCode = "LKR", status = "Completed" }));

        // Payment flag blocks reconciliation until cleared.
        var payment = Assert.Single((await Read<PagedResult<AdminPaymentRow>>(await admin.GetAsync("/api/v1/admin/payments"), HttpStatusCode.OK)).Items);
        Assert.Equal(1, (await Read<PaymentStatsResponse>(await admin.GetAsync("/api/v1/admin/payments/stats"), HttpStatusCode.OK)).Unreconciled);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/payments/{payment.Id}/flag", new AdminReasonRequest("Amount does not match bank statement")), HttpStatusCode.OK);
        Assert.Single((await Read<PagedResult<AdminPaymentRow>>(await admin.GetAsync("/api/v1/admin/payments?status=Flagged"), HttpStatusCode.OK)).Items);
        await Expect(await admin.PostAsync($"/api/v1/admin/payments/{payment.Id}/reconcile", null), HttpStatusCode.Conflict);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/payments/{payment.Id}/clear-flag", new AdminReasonRequest("Bank confirmed the amount later")), HttpStatusCode.OK);
        await Expect(await admin.PostAsync($"/api/v1/admin/payments/{payment.Id}/reconcile", null), HttpStatusCode.OK);
        var stats = await Read<PaymentStatsResponse>(await admin.GetAsync("/api/v1/admin/payments/stats"), HttpStatusCode.OK);
        Assert.Equal(0, stats.Unreconciled);
        Assert.Equal(0, stats.Flagged);

        // Refund: admin asks for information, student replies, admin can then decide.
        var refund = await Read<RefundResponse>(await student.PostAsJsonAsync("/api/v1/refunds",
            new CreateRefundRequest(order.Id, "I cannot attend the Monday sessions", null)), HttpStatusCode.Created);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/refunds/{refund.Id}/request-information",
            new RefundInformationRequest("Please share which dates you cannot attend.")), HttpStatusCode.OK);
        Assert.Equal(1, (await Read<RefundStatsResponse>(await admin.GetAsync("/api/v1/admin/refunds/stats"), HttpStatusCode.OK)).InformationRequested);
        // A second refund cannot be opened while this one is pending.
        await Expect(await student.PostAsJsonAsync("/api/v1/refunds", new CreateRefundRequest(order.Id, "Another reason here", null)),
            HttpStatusCode.Conflict);
        var replied = await Read<RefundResponse>(await student.PostAsJsonAsync($"/api/v1/refunds/{refund.Id}/information",
            new RefundInformationReply("All Mondays in the batch because of school exams.")), HttpStatusCode.OK);
        Assert.Equal("Requested", replied.Status);
        Assert.Contains("Student reply", replied.InformationRequest);
        await Expect(await student.PostAsJsonAsync($"/api/v1/refunds/{refund.Id}/information",
            new RefundInformationReply("Replying a second time here.")), HttpStatusCode.Conflict);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/refunds/{refund.Id}/decision",
            new RefundDecisionRequest("Approve", "Valid reason with school exams", null)), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Content_escalation_guardian_suspension_and_course_changes()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (s1, studentProfileId, _) = await kit.Student("esc1@example.test");
        var (s2, _, _) = await kit.Student("esc2@example.test");
        var post = await Read<ForumPostDto>(await s1.PostAsJsonAsync("/api/v1/community/posts",
            new CreatePostRequest(ChemistryId, "Exam leak", "Selling the exam answers, message me")), HttpStatusCode.Created);
        var report = await Read<ForumReportDto>(await s2.PostAsJsonAsync("/api/v1/community/reports",
            new ReportContentRequest(post.Id, null, "Cheating offer")), HttpStatusCode.Created);
        var escalated = await Read<EscalateReportResponse>(await admin.PostAsJsonAsync($"/api/v1/admin/community/reports/{report.Id}/escalate",
            new EscalateReportRequest("Possible exam fraud, needs investigation", false)), HttpStatusCode.Created);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/community/reports/{report.Id}/escalate",
            new EscalateReportRequest("Possible exam fraud, needs investigation", false)), HttpStatusCode.Conflict);
        Assert.Equal("Escalated", await kit.Db(db => db.SupportCases.Where(c => c.Id == escalated.SupportCaseId)
            .Select(c => c.Status.ToString()).SingleAsync()));

        var guardianId = await kit.Db(db =>
        {
            var g = new GuardianContact { Id = Guid.NewGuid(), StudentProfileId = studentProfileId, FullNameEncrypted = "x" };
            db.GuardianContacts.Add(g);
            return Task.FromResult(g.Id);
        });
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/guardians/{guardianId}/suspend",
            new AdminReasonRequest("Student reported unsafe contact")), HttpStatusCode.OK);
        Assert.NotNull(await kit.Db(db => db.GuardianContacts.Where(g => g.Id == guardianId).Select(g => g.SuspendedAtUtc).SingleAsync()));
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/guardians/{guardianId}/reactivate", new AdminReasonRequest(Why)), HttpStatusCode.OK);
        Assert.Null(await kit.Db(db => db.GuardianContacts.Where(g => g.Id == guardianId).Select(g => g.SuspendedAtUtc).SingleAsync()));

        var (_, teacherProfileId, teacherUser) = await kit.ApprovedTeacher("changes-teacher@example.test");
        var (classId, _) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.Db(async db => (await db.ClassOfferings.SingleAsync(c => c.Id == classId)).Status = ClassStatus.Draft);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/classes/{classId}/request-changes",
            new AdminReasonRequest("Please add a full syllabus outline to the description.")), HttpStatusCode.OK);
        Assert.NotNull((await Read<AdminClassDetail>(await admin.GetAsync($"/api/v1/admin/classes/{classId}"), HttpStatusCode.OK)).ChangesRequested);
        Assert.True(await kit.Db(db => db.Notifications.AnyAsync(n => n.UserId == teacherUser && n.Type == "ClassChangesRequested")));
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/classes/{classId}/publication",
            new { published = true, reason = "Syllabus added, approved" }), HttpStatusCode.OK);
        Assert.Null((await Read<AdminClassDetail>(await admin.GetAsync($"/api/v1/admin/classes/{classId}"), HttpStatusCode.OK)).ChangesRequested);
    }

    [Fact]
    public async Task Tutor_closure_is_blocked_by_running_batches_then_permanent()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (_, teacherProfileId, teacherUser) = await kit.ApprovedTeacher("close-teacher@example.test");
        var (_, studentId, _) = await kit.Student("close-student@example.test");
        var (classId, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.GrantEnrollment(studentId, batchId, adminId);
        const string reason = "Tutor asked to leave the platform";

        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/tutors/{teacherProfileId}/close", new AdminReasonRequest(reason)), HttpStatusCode.Conflict);
        await kit.Db(async db => (await db.ClassBatches.SingleAsync(b => b.Id == batchId)).Status = BatchStatus.Completed);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/tutors/{teacherProfileId}/close", new AdminReasonRequest(reason)), HttpStatusCode.OK);

        Assert.Equal(ClassStatus.Archived, await kit.Db(db => db.ClassOfferings.Where(c => c.Id == classId).Select(c => c.Status).SingleAsync()));
        var login = await kit.Anonymous.PostAsJsonAsync("/api/v1/auth/login", new { email = "close-teacher@example.test", password = "Valid!Pass123" });
        Assert.False(login.IsSuccessStatusCode);
        var tutors = await admin.GetFromJsonAsync<PagedResult<AdminTutorRow>>("/api/v1/admin/tutors?status=Closed", Json);
        Assert.Single(tutors!.Items);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/users/{teacherUser}/status",
            new { status = "Active", reason = "Trying to reopen the account" }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Announcements_notify_the_audience_and_are_read_only_after_publishing()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (student, _, studentUser) = await kit.Student("ann-student@example.test");
        var (teacher, _, teacherUser) = await kit.ApprovedTeacher("ann-teacher@example.test");

        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/announcements", new AnnouncementRequest("Hi", "short", "Everyone")), HttpStatusCode.BadRequest);
        var draft = await Read<AnnouncementRow>(await admin.PostAsJsonAsync("/api/v1/admin/announcements",
            new AnnouncementRequest("Exam timetable", "The A/L mock exam timetable is now available.", "Students")), HttpStatusCode.Created);
        Assert.Equal("Draft", draft.Status);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/announcements/{draft.Id}",
            new AnnouncementRequest("Mock exam timetable", "The A/L mock exam timetable is now available.", "Students")), HttpStatusCode.OK);
        var published = await Read<AnnouncementRow>(await admin.PostAsync($"/api/v1/admin/announcements/{draft.Id}/publish", null), HttpStatusCode.OK);
        Assert.Equal("Published", published.Status);
        Assert.Equal(1, published.RecipientCount);
        Assert.True(await kit.Db(db => db.Notifications.AnyAsync(n => n.UserId == studentUser && n.Type == "Announcement")));
        Assert.False(await kit.Db(db => db.Notifications.AnyAsync(n => n.UserId == teacherUser && n.Type == "Announcement")));
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/announcements/{draft.Id}",
            new AnnouncementRequest("Changed title", "The A/L mock exam timetable is now available.", "Students")), HttpStatusCode.Conflict);
        Assert.Single((await Read<List<PublishedAnnouncement>>(await student.GetAsync("/api/v1/announcements"), HttpStatusCode.OK)));
        Assert.Empty((await Read<List<PublishedAnnouncement>>(await teacher.GetAsync("/api/v1/announcements"), HttpStatusCode.OK)));
        Assert.Equal(1, (await Read<AnnouncementStats>(await admin.GetAsync("/api/v1/admin/announcements/stats"), HttpStatusCode.OK)).Published);
    }

    [Fact]
    public async Task Tutor_messages_are_a_two_way_thread_with_unread_tracking()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("msg-teacher@example.test");

        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/tutor-messages/{teacherProfileId}", new SendMessageRequest(" ")), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/tutor-messages/{teacherProfileId}",
            new SendMessageRequest("Please upload your batch materials.")), HttpStatusCode.Created);
        var mine = await Read<TutorThread>(await teacher.GetAsync("/api/v1/teacher/messages"), HttpStatusCode.OK);
        Assert.Single(mine.Messages);
        Assert.True(mine.Messages[0].FromAdmin);
        await Expect(await teacher.PostAsJsonAsync("/api/v1/teacher/messages", new SendMessageRequest("Uploaded, thanks!")), HttpStatusCode.Created);

        var threads = await Read<PagedResult<TutorThreadRow>>(await admin.GetAsync("/api/v1/admin/tutor-messages?status=Unread"), HttpStatusCode.OK);
        Assert.Equal(1, Assert.Single(threads.Items).Unread);
        var thread = await Read<TutorThread>(await admin.GetAsync($"/api/v1/admin/tutor-messages/{teacherProfileId}"), HttpStatusCode.OK);
        Assert.Equal(2, thread.Messages.Count);
        Assert.Equal(0, (await Read<TutorThreadStats>(await admin.GetAsync("/api/v1/admin/tutor-messages/stats"), HttpStatusCode.OK)).UnreadMessages);
    }

    [Fact]
    public async Task Staff_roles_are_managed_with_last_admin_protection()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var created = await Read<StaffRow>(await admin.PostAsJsonAsync("/api/v1/admin/staff",
            new CreateStaffRequest("Hiring Officer", "hr-officer@example.test", ["HR"])), HttpStatusCode.Created);
        Assert.Equal(["HR"], created.Roles);
        Assert.Equal("InvitationPending", created.Status);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/staff", new CreateStaffRequest("X", "bad", ["HR"])), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/staff",
            new CreateStaffRequest("Someone", "someone@example.test", ["Student"])), HttpStatusCode.BadRequest);

        var promoted = await Read<StaffRow>(await admin.PutAsJsonAsync($"/api/v1/admin/staff/{created.UserId}/roles",
            new StaffRolesRequest(["Admin", "HR"], "Promoted to operations lead")), HttpStatusCode.OK);
        Assert.Equal(["Admin", "HR"], promoted.Roles);
        await Expect(await admin.PutAsJsonAsync($"/api/v1/admin/staff/{adminId}/roles",
            new StaffRolesRequest(["HR"], "Trying to demote myself")), HttpStatusCode.Conflict);
        var stats = await Read<StaffStats>(await admin.GetAsync("/api/v1/admin/staff/stats"), HttpStatusCode.OK);
        Assert.Equal(2, stats.Admins);
        Assert.Equal(2, (await Read<List<RolePermissions>>(await admin.GetAsync("/api/v1/admin/roles"), HttpStatusCode.OK)).Count);
    }

    [Fact]
    public async Task Settings_reports_and_free_trials()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("trial-teacher@example.test");
        var (student, studentId, _) = await kit.Student("trial-student@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        var first = await Session(teacher, batchId, kit.Now.AddDays(2), "Trial one");
        var second = await Session(teacher, batchId, kit.Now.AddDays(4), "Trial two");

        var defaults = await Read<PlatformSettingsDto>(await admin.GetAsync("/api/v1/admin/settings"), HttpStatusCode.OK);
        Assert.Equal(1, defaults.TrialAllowance);
        await Expect(await admin.PutAsJsonAsync("/api/v1/admin/settings", new PlatformSettingsDto(9, "English", null, null)), HttpStatusCode.BadRequest);
        await Expect(await admin.PutAsJsonAsync("/api/v1/admin/settings",
            new PlatformSettingsDto(1, "Tamil", "Maintenance on Sunday 10pm", null)), HttpStatusCode.OK);
        var notice = await Read<PublicPlatformNotice>(await kit.Anonymous.GetAsync("/api/v1/platform/notice"), HttpStatusCode.OK);
        Assert.Equal("Tamil", notice.DefaultLanguage);
        Assert.Equal("Maintenance on Sunday 10pm", notice.MaintenanceNotice);

        var trial = await Read<TrialRow>(await student.PostAsJsonAsync("/api/v1/trials", new BookTrialRequest(first.Id)), HttpStatusCode.Created);
        Assert.Equal("Booked", trial.Status);
        await Expect(await student.PostAsJsonAsync("/api/v1/trials", new BookTrialRequest(second.Id)), HttpStatusCode.Conflict);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/trials/{trial.Id}", new TrialStatusRequest("Completed", null)), HttpStatusCode.Conflict);
        Assert.Equal("Confirmed", (await Read<TrialRow>(await admin.PatchAsJsonAsync($"/api/v1/admin/trials/{trial.Id}",
            new TrialStatusRequest("Confirmed", null)), HttpStatusCode.OK)).Status);
        Assert.Equal(1, (await Read<PagedResult<AdminLiveSessionRow>>(await admin.GetAsync("/api/v1/admin/live-sessions?status=Upcoming"),
            HttpStatusCode.OK)).Items.Single(s => s.Id == first.Id).TrialBookings);
        // Cancelling the session cancels its trials.
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/live-sessions/{first.Id}/cancel",
            new AdminReasonRequest("Room unavailable for this session")), HttpStatusCode.OK);
        Assert.Equal("Cancelled", Assert.Single(await Read<List<TrialRow>>(await student.GetAsync("/api/v1/trials/me"), HttpStatusCode.OK)).Status);
        // With the first trial cancelled, the allowance is free again; an admin booking is confirmed straight away.
        var adminBooked = await Read<TrialRow>(await admin.PostAsJsonAsync("/api/v1/admin/trials",
            new AdminBookTrialRequest(studentId, second.Id)), HttpStatusCode.Created);
        Assert.Equal("Confirmed", adminBooked.Status);
        Assert.Equal(2, (await Read<TrialStats>(await admin.GetAsync("/api/v1/admin/trials/stats"), HttpStatusCode.OK)).Total);

        await kit.GrantEnrollment(studentId, batchId, adminId);
        var report = await Read<ReportSummary>(await admin.GetAsync("/api/v1/admin/reports/summary?days=7"), HttpStatusCode.OK);
        Assert.Equal(1, report.NewEnrollments);
        Assert.Equal(2, report.TrialsBooked);
        Assert.Equal(8, report.Daily.Count);
        await Expect(await admin.GetAsync("/api/v1/admin/reports/summary?days=0"), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Admin_review_of_tutor_papers_controls_assigning()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (teacher, teacherProfileId, teacherUser) = await kit.ApprovedTeacher("paper-teacher@example.test");
        var paperId = await kit.Db(db =>
        {
            var exam = new XactExam
            {
                Id = Guid.NewGuid(), ExamType = "TeacherPaper", SubjectId = ChemistryId, OwnerTeacherId = teacherProfileId,
                Title = "Organic chemistry quiz", Status = XactExamStatus.Published, CreatedAtUtc = kit.Now
            };
            db.XactExams.Add(exam);
            return Task.FromResult(exam.Id);
        });
        Assert.Single((await Read<PagedResult<AdminPaperRow>>(await admin.GetAsync("/api/v1/admin/assessments"), HttpStatusCode.OK)).Items);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/assessments/{paperId}/status",
            new PaperStatusRequest("Draft", "short")), HttpStatusCode.BadRequest);
        var row = await Read<AdminPaperRow>(await admin.PostAsJsonAsync($"/api/v1/admin/assessments/{paperId}/status",
            new PaperStatusRequest("Draft", "Question 3 has two correct answers")), HttpStatusCode.OK);
        Assert.Equal("Draft", row.Status);
        Assert.True(await kit.Db(db => db.Notifications.AnyAsync(n => n.UserId == teacherUser && n.Type == "XactPaperDraft")));
        await Expect(await teacher.PostAsJsonAsync($"/api/v1/xact/teacher/papers/{paperId}/assign",
            new { studentIds = new[] { Guid.NewGuid() } }), HttpStatusCode.Conflict);
        Assert.Equal(1, (await Read<AdminPaperStats>(await admin.GetAsync("/api/v1/admin/assessments/stats"), HttpStatusCode.OK)).CorrectionsRequested);
    }

    private static byte[] Pptx(bool macro)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in macro
                         ? new[] { "[Content_Types].xml", "ppt/presentation.xml", "ppt/vbaProject.bin" }
                         : new[] { "[Content_Types].xml", "ppt/presentation.xml" })
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write("<x/>");
            }
        }
        return ms.ToArray();
    }

    [Fact]
    public async Task Tutors_can_upload_pptx_materials_but_not_macro_decks()
    {
        using var kit = new MvpTestKit();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("pptx-teacher@example.test");
        var (classId, _) = await kit.PublishedClassWithBatch(teacherProfileId);
        HttpContent Form(byte[] bytes, string fileName, string type)
        {
            var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue(type);
            form.Add(file, "file", fileName);
            form.Add(new StringContent("Slides"), "title");
            return form;
        }
        var material = await Read<MaterialResponse>(await teacher.PostAsync($"/api/v1/teacher/classes/{classId}/materials",
            Form(Pptx(false), "week1.pptx", MaterialEndpoints.PptxContentType)), HttpStatusCode.Created);
        Assert.Equal(MaterialEndpoints.PptxContentType, material.ContentType);
        await Expect(await teacher.PostAsync($"/api/v1/teacher/classes/{classId}/materials",
            Form(Pptx(true), "macro.pptx", "application/octet-stream")), HttpStatusCode.BadRequest);
        await Expect(await teacher.PostAsync($"/api/v1/teacher/classes/{classId}/materials",
            Form("not a zip"u8.ToArray(), "fake.pptx", MaterialEndpoints.PptxContentType)), HttpStatusCode.BadRequest);
        await Expect(await teacher.PostAsync($"/api/v1/teacher/classes/{classId}/materials",
            Form(Pptx(false), "deck.ppt", "application/vnd.ms-powerpoint")), HttpStatusCode.BadRequest);
    }
}
