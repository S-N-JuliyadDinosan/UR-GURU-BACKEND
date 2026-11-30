using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Admin;
using URGuru.Api.Classes;
using URGuru.Api.LiveSessions;
using URGuru.Modules.Classes.Domain;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

public sealed class AdminCatalogTests
{
    private static readonly Guid Bio = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid Maths = Guid.Parse("55555555-5555-5555-5555-555555555555");

    [Fact]
    public async Task Admin_manages_subject_catalogue()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (student, _, _) = await kit.Student("catalog-student@example.test");

        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/catalog/subjects", new SaveSubjectRequest("i", "ICT", [Bio], null, null)), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/catalog/subjects", new SaveSubjectRequest("ICT", "ICT", [], null, null)), HttpStatusCode.BadRequest);
        var ict = await Read<CreatedResponse>(await admin.PostAsJsonAsync("/api/v1/admin/catalog/subjects",
            new SaveSubjectRequest("ict", "Information & Communication Technology", [Bio, Maths], null, "New A/L subject")), HttpStatusCode.Created);
        Assert.Equal("ICT", ict.Code);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/catalog/subjects",
            new SaveSubjectRequest("ICT", "Other", [Bio], null, null)), HttpStatusCode.Conflict);
        await Expect(await student.PostAsJsonAsync("/api/v1/admin/catalog/subjects",
            new SaveSubjectRequest("ART", "Art", [Bio], null, null)), HttpStatusCode.Forbidden);

        var list = await Read<List<CatalogSubjectRow>>(await admin.GetAsync("/api/v1/admin/catalog/subject-list"), HttpStatusCode.OK);
        Assert.Equal(2, list.Single(s => s.Code == "ICT").StreamIds.Count);
        // Usable immediately: it has a current syllabus, so the public curriculum endpoint lists it.
        var forStream = await Read<List<URGuru.Api.Curriculum.SubjectResponse>>(await student.GetAsync(
            $"/api/v1/curriculum/subjects?streamId={Bio}&grade=12&medium=Tamil"), HttpStatusCode.OK);
        Assert.Contains(forStream, s => s.Code == "ICT");

        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/catalog/subjects/{ict.Id}",
            new SaveSubjectRequest(null, null, null, false, "short")), HttpStatusCode.BadRequest);
        var off = await Read<CatalogSubjectRow>(await admin.PatchAsJsonAsync($"/api/v1/admin/catalog/subjects/{ict.Id}",
            new SaveSubjectRequest(null, "ICT", [Maths], false, "Paused until syllabus is approved")), HttpStatusCode.OK);
        Assert.False(off.IsActive);
        Assert.Equal([Maths], off.StreamIds);
        Assert.DoesNotContain(await Read<List<AdminSubjectOption>>(await admin.GetAsync("/api/v1/admin/catalog/subjects"), HttpStatusCode.OK),
            s => s.Code == "ICT");
    }

    [Fact]
    public async Task Admin_creates_course_batch_and_live_session_for_a_tutor()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("catalog-teacher@example.test");
        var (_, existingBatch) = await kit.PublishedClassWithBatch(teacherProfileId); // Mondays 16:00–18:00
        var pendingTutor = await Read<TutorInvitationResponse>(await admin.PostAsJsonAsync("/api/v1/admin/tutors",
            new CreateTutorRequest("pending-tutor@example.test", "Pending Tutor", "199012300123", new DateOnly(1990, 5, 3),
                "+94 77 123 4567", "Jaffna", "Tamil", null, null, null, null)), HttpStatusCode.Created);

        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/classes", new AdminCreateClassRequest(pendingTutor.TutorId,
            "Course", null, 12, "Tamil", [ChemistryId])), HttpStatusCode.NotFound); // not approved
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/classes", new AdminCreateClassRequest(teacherProfileId,
            "Course", null, 11, "Tamil", [ChemistryId])), HttpStatusCode.BadRequest);
        var course = await Read<CreatedResponse>(await admin.PostAsJsonAsync("/api/v1/admin/classes", new AdminCreateClassRequest(
            teacherProfileId, "Chemistry Paper Class", "Past papers", 13, "Tamil", [ChemistryId])), HttpStatusCode.Created);
        Assert.Matches(@"^CO-\d{4}$", course.Code!);
        Assert.Equal(ClassStatus.Draft, await kit.Db(db => db.ClassOfferings.Where(c => c.Id == course.Id).Select(c => c.Status).SingleAsync()));

        var today = DateOnly.FromDateTime(kit.Now.UtcDateTime);
        AdminCreateBatchRequest Batch(int capacity, params AdminBatchScheduleRequest[] slots) =>
            new("Sunday Batch", capacity, today.AddDays(1), today.AddDays(30), slots);
        var sunday = new AdminBatchScheduleRequest(DayOfWeek.Sunday, new TimeOnly(9, 0), new TimeOnly(11, 0));
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/classes/{course.Id}/batches", Batch(21, sunday)), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/classes/{course.Id}/batches", Batch(10)), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/classes/{course.Id}/batches",
            Batch(10, sunday, new AdminBatchScheduleRequest(DayOfWeek.Sunday, new TimeOnly(10, 0), new TimeOnly(12, 0)))), HttpStatusCode.BadRequest);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/classes/{course.Id}/batches",
            Batch(10, new AdminBatchScheduleRequest(DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(19, 0)))), HttpStatusCode.Conflict); // tutor busy
        var batch = await Read<CreatedResponse>(await admin.PostAsJsonAsync($"/api/v1/admin/classes/{course.Id}/batches", Batch(10, sunday)),
            HttpStatusCode.Created);

        // Sessions need a Scheduled batch; then the admin schedules one and the tutor is the host.
        var start = kit.Now.AddDays(3);
        var sessionRequest = new CreateLiveSessionRequest("Equilibrium revision", null, start, start.AddHours(2));
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/batches/{batch.Id}/sessions", sessionRequest), HttpStatusCode.Conflict);
        await Read<BatchStatusResponse>(await admin.PatchAsJsonAsync($"/api/v1/admin/batches/{batch.Id}/status",
            new BatchStatusRequest("Scheduled", "Ready for enrolment")), HttpStatusCode.OK);
        var session = await Read<LiveSessionResponse>(await admin.PostAsJsonAsync($"/api/v1/admin/batches/{batch.Id}/sessions", sessionRequest),
            HttpStatusCode.Created);
        var tutorSees = await Read<List<LiveSessionResponse>>(await teacher.GetAsync($"/api/v1/batches/{batch.Id}/sessions"), HttpStatusCode.OK);
        Assert.Equal(session.Id, Assert.Single(tutorSees).Id);
        Assert.True(await kit.Db(db => db.Notifications.AnyAsync(n => n.Type == "LiveSessionScheduledByAdmin" && n.RelatedEntityId == session.Id)));
        Assert.True(await kit.Db(db => db.Notifications.AnyAsync(n => n.Type == "ClassCreatedByAdmin")));

        // The course can now be published by the admin as before.
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/classes/{course.Id}/publication",
            new ClassPublicationRequest(true, "Content reviewed")), HttpStatusCode.OK);
        Assert.NotEqual(existingBatch, batch.Id);
    }
}
