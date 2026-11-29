using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using URGuru.Api.Classes;
using URGuru.Api.Identity;
using URGuru.Api.LiveSessions;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.LiveClasses;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class LiveSessionTests
{
    private static readonly Guid BiologyId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid BioSyllabusId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private const string FakeApiKey = "FAKE_LIVEKIT_KEY";
    private const string FakeApiSecret = "FAKE_LIVEKIT_SECRET_AT_LEAST_32_CHARS_LONG!";

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static AuthFlowTests.AuthHost CreateLiveHost(FakeLiveVideoProvider fakeProvider) =>
        new(customizeServices: services =>
        {
            services.RemoveAll<ILiveVideoProvider>();
            services.AddSingleton<ILiveVideoProvider>(fakeProvider);
        });

    private static async Task<(Guid TeacherProfileId, Guid BatchId, string TeacherToken)> SeedApprovedTeacherAndBatchAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email = "live-teacher@example.test",
        string nic = "199012345678")
    {
        var reg = new RegisterTeacherRequest(email, "Valid!Pass123", "Live Teacher", nic, "A/L Bio",
            new DateOnly(1990, 5, 2), "+94771234567", "Colombo");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher", reg)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        Guid teacherProfileId;
        Guid batchId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            if (!await db.SyllabusVersions.AnyAsync(s => s.Id == BioSyllabusId))
            {
                db.SyllabusVersions.Add(new SyllabusVersion
                {
                    Id = BioSyllabusId,
                    SubjectId = BiologyId,
                    VersionName = "Biology 2019",
                    EffectiveYear = 2019,
                    IsCurrent = true
                });
            }

            var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
            var teacher = await db.TeacherProfiles.SingleAsync(t => t.UserId == userId);
            teacher.VerificationStatus = VerificationStatus.Approved;
            teacherProfileId = teacher.Id;

            var classOffering = new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = teacher.Id,
                Title = "A/L Biology Live",
                Description = "Live interactive biology class",
                Grade = 12,
                Medium = "English",
                Status = ClassStatus.Published
            };
            db.ClassOfferings.Add(classOffering);

            var todayColombo = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5));
            var batch = new ClassBatch
            {
                Id = Guid.NewGuid(),
                ClassOfferingId = classOffering.Id,
                BatchName = "Batch 2026",
                Capacity = 20,
                Status = BatchStatus.Ongoing,
                StartsOn = todayColombo.AddDays(-2),
                EndsOn = todayColombo.AddDays(30)
            };
            db.ClassBatches.Add(batch);
            batchId = batch.Id;
            await db.SaveChangesAsync();
        }

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        return (teacherProfileId, batchId, token.AccessToken);
    }

    private static async Task<(Guid StudentProfileId, Guid UserId, string Token)> SeedEnrolledStudentAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        Guid batchId,
        string email = "live-student@example.test",
        EnrollmentStatus status = EnrollmentStatus.Active,
        DateTimeOffset? accessStartsAtUtc = null,
        DateTimeOffset? accessEndsAtUtc = null)
    {
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        Guid studentProfileId;
        Guid userId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
            var sp = await db.StudentProfiles.SingleAsync(s => s.UserId == userId);
            studentProfileId = sp.Id;

            if (status != EnrollmentStatus.Cancelled || accessStartsAtUtc.HasValue)
            {
                db.Enrollments.Add(new Enrollment
                {
                    Id = Guid.NewGuid(),
                    StudentId = sp.Id,
                    BatchId = batchId,
                    Status = status,
                    AccessStartsAtUtc = accessStartsAtUtc ?? DateTimeOffset.UtcNow.AddDays(-1),
                    AccessEndsAtUtc = accessEndsAtUtc
                });
                await db.SaveChangesAsync();
            }
        }

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        return (studentProfileId, userId, token.AccessToken);
    }

    [Fact]
    public async Task Teacher_can_schedule_list_reschedule_and_both_teacher_and_entitled_student_can_join()
    {
        var fakeProvider = new FakeLiveVideoProvider();
        using var host = CreateLiveHost(fakeProvider);
        using var client = CreateClient(host);

        var (_, batchId, teacherToken) = await SeedApprovedTeacherAndBatchAsync(host, client);
        var (studentId, _, studentToken) = await SeedEnrolledStudentAsync(host, client, batchId);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var start = DateTimeOffset.UtcNow.AddMinutes(5);
        var end = start.AddMinutes(60);

        var createResp = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new ScheduleLiveSessionRequest("Cell Biology Revision", "Unit 1 recap", start, end));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<LiveSessionResponse>();
        Assert.NotNull(created);
        Assert.Equal("Scheduled", created!.Status);

        // Overlapping session for same batch is rejected with 409
        var overlapResp = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new ScheduleLiveSessionRequest("Overlap Session", null, start.AddMinutes(15), end.AddMinutes(15)));
        Assert.Equal(HttpStatusCode.Conflict, overlapResp.StatusCode);

        // Reschedule session
        var newStart = DateTimeOffset.UtcNow.AddMinutes(2);
        var newEnd = newStart.AddMinutes(60);
        var patchResp = await client.PatchAsJsonAsync($"/api/v1/teacher/sessions/{created.Id}",
            new UpdateLiveSessionRequest("Cell Biology Live", null, newStart, newEnd, "Starting earlier"));
        Assert.Equal(HttpStatusCode.OK, patchResp.StatusCode);

        // Verify notification and change log
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            Assert.True(await db.LiveSessionChangeLogs.AnyAsync(c => c.LiveSessionId == created.Id && c.ChangeType == "Rescheduled"));
            Assert.True(await db.Notifications.AnyAsync(n => n.RelatedEntityId == created.Id && n.Type == "LiveSessionRescheduled"));
        }

        // Student can list sessions
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var listResp = await client.GetAsync($"/api/v1/batches/{batchId}/sessions");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var page = await listResp.Content.ReadFromJsonAsync<LiveSessionPagedResult<LiveSessionResponse>>();
        Assert.Single(page!.Items);

        // Teacher joins -> transitions Scheduled -> Active and gets screen_share grant
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var teacherJoinResp = await client.PostAsync($"/api/v1/sessions/{created.Id}/join", null);
        Assert.Equal(HttpStatusCode.OK, teacherJoinResp.StatusCode);
        var teacherJoin = await teacherJoinResp.Content.ReadFromJsonAsync<JoinLiveSessionResponse>();
        Assert.Equal("Teacher", teacherJoin!.Role);
        Assert.Contains("screen_share", teacherJoin.CanPublishSources);
        Assert.Equal(1, fakeProvider.EnsureRoomCount);

        // Student joins -> gets camera + microphone only (no screen_share)
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var studentJoinResp = await client.PostAsync($"/api/v1/sessions/{created.Id}/join", null);
        Assert.Equal(HttpStatusCode.OK, studentJoinResp.StatusCode);
        var studentJoin = await studentJoinResp.Content.ReadFromJsonAsync<JoinLiveSessionResponse>();
        Assert.Equal("Student", studentJoin!.Role);
        Assert.Equal($"s_{studentId:N}", studentJoin.ParticipantIdentity);
        Assert.DoesNotContain("screen_share", studentJoin.CanPublishSources);
        Assert.Contains("camera", studentJoin.CanPublishSources);
        Assert.Contains("microphone", studentJoin.CanPublishSources);
    }

    [Fact]
    public async Task Unenrolled_refunded_or_unowned_users_are_denied_without_leaking_existence()
    {
        var fakeProvider = new FakeLiveVideoProvider();
        using var host = CreateLiveHost(fakeProvider);
        using var client = CreateClient(host);

        var (_, batchId, teacherToken) = await SeedApprovedTeacherAndBatchAsync(host, client);
        var (_, _, refundedToken) = await SeedEnrolledStudentAsync(host, client, batchId, "refunded@example.test", EnrollmentStatus.Refunded);
        var (_, _, otherTeacherToken) = await SeedApprovedTeacherAndBatchAsync(host, client, "other-teacher@example.test", "199112345678");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var createResp = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new ScheduleLiveSessionRequest("Bio Session", null, DateTimeOffset.UtcNow.AddMinutes(1), DateTimeOffset.UtcNow.AddMinutes(61)));
        var session = await createResp.Content.ReadFromJsonAsync<LiveSessionResponse>();

        // Refunded student cannot list or join
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refundedToken);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/batches/{batchId}/sessions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/v1/sessions/{session!.Id}/join", null)).StatusCode);

        // Non-owning teacher cannot moderate, reschedule, cancel, or read attendance
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherTeacherToken);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/v1/sessions/{session.Id}/join", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/teacher/sessions/{session.Id}/attendance")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/v1/teacher/sessions/{session.Id}/cancel",
            new CancelLiveSessionRequest("Not mine"))).StatusCode);
    }

    [Fact]
    public async Task Join_window_and_provider_failure_are_enforced()
    {
        var fakeProvider = new FakeLiveVideoProvider();
        using var host = CreateLiveHost(fakeProvider);
        using var client = CreateClient(host);

        var (_, batchId, teacherToken) = await SeedApprovedTeacherAndBatchAsync(host, client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // Session 2 hours in the future (outside 15-minute pre-join window)
        var futureStart = DateTimeOffset.UtcNow.AddHours(2);
        var createResp = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new ScheduleLiveSessionRequest("Future Session", null, futureStart, futureStart.AddHours(1)));
        var futureSession = await createResp.Content.ReadFromJsonAsync<LiveSessionResponse>();
        Assert.False(futureSession!.CanJoinNow);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/sessions/{futureSession.Id}/join", null)).StatusCode);

        // Session open now, but provider fails EnsureRoomAsync -> 502 and status stays Scheduled
        var nowStart = DateTimeOffset.UtcNow.AddMinutes(1);
        var openResp = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new ScheduleLiveSessionRequest("Now Session", null, nowStart, nowStart.AddHours(1)));
        var openSession = await openResp.Content.ReadFromJsonAsync<LiveSessionResponse>();

        fakeProvider.FailEnsureRoom = true;
        var failedJoin = await client.PostAsync($"/api/v1/sessions/{openSession!.Id}/join", null);
        Assert.Equal(HttpStatusCode.BadGateway, failedJoin.StatusCode);

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var dbSession = await db.LiveSessions.SingleAsync(s => s.Id == openSession.Id);
        Assert.Equal(LiveSessionStatus.Scheduled, dbSession.Status);
    }

    [Fact]
    public async Task Moderation_screen_share_mute_remove_and_cancel_work_and_block_removed_student()
    {
        var fakeProvider = new FakeLiveVideoProvider();
        using var host = CreateLiveHost(fakeProvider);
        using var client = CreateClient(host);

        var (_, batchId, teacherToken) = await SeedApprovedTeacherAndBatchAsync(host, client);
        var (studentId, _, studentToken) = await SeedEnrolledStudentAsync(host, client, batchId);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var createResp = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new ScheduleLiveSessionRequest("Moderation Class", null, DateTimeOffset.UtcNow.AddMinutes(1), DateTimeOffset.UtcNow.AddMinutes(61)));
        var session = await createResp.Content.ReadFromJsonAsync<LiveSessionResponse>();

        // Teacher joins to activate session
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/sessions/{session!.Id}/join", null)).StatusCode);

        // Grant screen share to student
        var grantResp = await client.PutAsJsonAsync(
            $"/api/v1/teacher/sessions/{session.Id}/participants/{studentId}/screen-share",
            new SetParticipantScreenShareRequest(true));
        Assert.Equal(HttpStatusCode.OK, grantResp.StatusCode);
        Assert.Contains("screen_share", fakeProvider.LastUpdatedPublishSources!);

        // Student joins and now gets screen_share in token
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var studentJoin = await (await client.PostAsync($"/api/v1/sessions/{session.Id}/join", null))
            .Content.ReadFromJsonAsync<JoinLiveSessionResponse>();
        Assert.Contains("screen_share", studentJoin!.CanPublishSources);

        // Teacher mutes student microphone (by source lookup)
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        fakeProvider.ParticipantsInRoom.Add(new LiveRoomParticipant("PA_S1", $"s_{studentId:N}",
            [new LiveRoomTrack("TR_MIC_1", "AUDIO", "MICROPHONE", false)]));
        var muteResp = await client.PostAsJsonAsync(
            $"/api/v1/teacher/sessions/{session.Id}/participants/{studentId}/mute",
            new MuteParticipantTrackRequest(null, "microphone", true));
        Assert.Equal(HttpStatusCode.NoContent, muteResp.StatusCode);
        Assert.Equal("TR_MIC_1", fakeProvider.LastMutedTrackSid);

        // Teacher removes student -> disconnects and blocks fresh join with 403
        var removeResp = await client.PostAsJsonAsync(
            $"/api/v1/teacher/sessions/{session.Id}/participants/{studentId}/remove",
            new RemoveParticipantRequest("Disruptive"));
        Assert.Equal(HttpStatusCode.OK, removeResp.StatusCode);
        Assert.Equal($"s_{studentId:N}", fakeProvider.LastRemovedIdentity);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/v1/sessions/{session.Id}/join", null)).StatusCode);

        // Teacher cancels active session -> closes LiveKit room and rejects future joins
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var cancelResp = await client.PostAsJsonAsync(
            $"/api/v1/teacher/sessions/{session.Id}/cancel",
            new CancelLiveSessionRequest("Technical issue"));
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
        Assert.Equal(1, fakeProvider.DeleteRoomCount);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/sessions/{session.Id}/join", null)).StatusCode);
    }

    [Fact]
    public async Task Webhook_records_reconnect_intervals_deduplicates_and_rejects_invalid_signatures()
    {
        var fakeProvider = new FakeLiveVideoProvider();
        using var host = CreateLiveHost(fakeProvider);
        using var client = CreateClient(host);

        var (_, batchId, teacherToken) = await SeedApprovedTeacherAndBatchAsync(host, client);
        var (studentId, _, _) = await SeedEnrolledStudentAsync(host, client, batchId);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var createResp = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new ScheduleLiveSessionRequest("Attendance Class", null, DateTimeOffset.UtcNow.AddMinutes(1), DateTimeOffset.UtcNow.AddMinutes(61)));
        var session = await createResp.Content.ReadFromJsonAsync<LiveSessionResponse>();
        var roomName = LiveSessionService.GetDeterministicRoomName(session!.Id);

        // Invalid signature -> 401
        client.DefaultRequestHeaders.Authorization = null;
        var invalidReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/live/provider/events")
        {
            Content = new StringContent("""{"id":"EV_BAD","event":"participant_joined"}""", Encoding.UTF8, "application/webhook+json")
        };
        invalidReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "invalid.jwt.token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(invalidReq)).StatusCode);

        var t0 = DateTimeOffset.UtcNow;
        await SendSignedWebhookAsync(client, "EV_1", "participant_joined", t0, roomName, $"s_{studentId:N}");
        // Duplicate delivery of EV_1 -> idempotent 200, no duplicate interval
        await SendSignedWebhookAsync(client, "EV_1", "participant_joined", t0, roomName, $"s_{studentId:N}");
        await SendSignedWebhookAsync(client, "EV_2", "participant_left", t0.AddSeconds(120), roomName, $"s_{studentId:N}");
        // Reconnect
        await SendSignedWebhookAsync(client, "EV_3", "participant_joined", t0.AddSeconds(180), roomName, $"s_{studentId:N}");
        await SendSignedWebhookAsync(client, "EV_4", "participant_left", t0.AddSeconds(240), roomName, $"s_{studentId:N}");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var attResp = await client.GetAsync($"/api/v1/teacher/sessions/{session.Id}/attendance");
        Assert.Equal(HttpStatusCode.OK, attResp.StatusCode);
        var attPage = await attResp.Content.ReadFromJsonAsync<LiveSessionPagedResult<StudentLiveAttendanceSummaryDto>>();
        Assert.Single(attPage!.Items);
        var summary = attPage.Items[0];
        Assert.Equal(studentId, summary.StudentId);
        Assert.Equal(180, summary.TotalAttendedSeconds);
        Assert.Equal(2, summary.Intervals.Count);
    }

    [Fact]
    public async Task OpenApi_exposes_all_live_session_and_supporting_moderation_routes()
    {
        using var host = CreateLiveHost(new FakeLiveVideoProvider());
        using var client = CreateClient(host);

        var res = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var json = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/api/v1/teacher/batches/{batchId}/sessions", out _));
        Assert.True(paths.TryGetProperty("/api/v1/batches/{batchId}/sessions", out _));
        Assert.True(paths.TryGetProperty("/api/v1/teacher/sessions/{sessionId}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/teacher/sessions/{sessionId}/cancel", out _));
        Assert.True(paths.TryGetProperty("/api/v1/sessions/{sessionId}/join", out _));
        Assert.True(paths.TryGetProperty("/api/v1/live/provider/events", out _));
        Assert.True(paths.TryGetProperty("/api/v1/teacher/sessions/{sessionId}/attendance", out _));
        Assert.True(paths.TryGetProperty("/api/v1/teacher/sessions/{sessionId}/participants/{studentId}/screen-share", out _));
        Assert.True(paths.TryGetProperty("/api/v1/teacher/sessions/{sessionId}/participants/{studentId}/mute", out _));
        Assert.True(paths.TryGetProperty("/api/v1/teacher/sessions/{sessionId}/participants/{studentId}/remove", out _));
        Assert.True(paths.TryGetProperty("/api/v1/teacher/sessions/{sessionId}/end", out _));
    }

    private static async Task SendSignedWebhookAsync(
        HttpClient client,
        string eventId,
        string eventType,
        DateTimeOffset createdAt,
        string roomName,
        string participantIdentity)
    {
        var body = JsonSerializer.Serialize(new
        {
            id = eventId,
            @event = eventType,
            createdAt = createdAt.ToUnixTimeSeconds(),
            room = new { sid = "RM_1", name = roomName },
            participant = new { sid = "PA_1", identity = participantIdentity }
        });

        var sha256 = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        var header = LiveKitJwtHelper.Base64UrlEncode(Encoding.UTF8.GetBytes("""{"alg":"HS256","typ":"JWT"}"""));
        var payload = LiveKitJwtHelper.Base64UrlEncode(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            iss = FakeApiKey,
            nbf = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds(),
            exp = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds(),
            sha256
        })));
        var signingInput = $"{header}.{payload}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(FakeApiSecret));
        var sig = LiveKitJwtHelper.Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(signingInput)));

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/live/provider/events")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/webhook+json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", $"{signingInput}.{sig}");
        var resp = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    private sealed class FakeLiveVideoProvider : ILiveVideoProvider
    {
        public bool IsAvailable => true;
        public string ClientUrl => "wss://ur-guru-dev-we56t21i.livekit.cloud";
        public bool FailEnsureRoom { get; set; }
        public int EnsureRoomCount { get; private set; }
        public int DeleteRoomCount { get; private set; }
        public IReadOnlyCollection<string>? LastUpdatedPublishSources { get; private set; }
        public string? LastMutedTrackSid { get; private set; }
        public string? LastRemovedIdentity { get; private set; }
        public List<LiveRoomParticipant> ParticipantsInRoom { get; } = [];

        public LiveJoinTokenResult CreateJoinToken(LiveJoinTokenRequest request)
        {
            var expires = DateTimeOffset.UtcNow.AddMinutes(10);
            var token = LiveKitJwtHelper.CreateAccessToken(
                FakeApiKey, FakeApiSecret, request.ParticipantIdentity, request.ParticipantRoleLabel,
                DateTimeOffset.UtcNow, expires,
                new LiveKitVideoGrant
                {
                    Room = request.RoomName,
                    RoomJoin = true,
                    CanPublish = request.CanPublish,
                    CanSubscribe = request.CanSubscribe,
                    CanPublishSources = request.CanPublishSources.ToArray()
                });
            return new LiveJoinTokenResult(token, expires);
        }

        public Task EnsureRoomAsync(string roomName, TimeSpan? emptyTimeout = null, CancellationToken cancellationToken = default)
        {
            if (FailEnsureRoom) throw new LiveProviderException("Simulated provider failure", 502);
            EnsureRoomCount++;
            return Task.CompletedTask;
        }

        public Task DeleteRoomAsync(string roomName, CancellationToken cancellationToken = default)
        {
            DeleteRoomCount++;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<LiveRoomParticipant>> ListParticipantsAsync(string roomName, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LiveRoomParticipant>>(ParticipantsInRoom);

        public Task UpdateParticipantPermissionsAsync(string roomName, string participantIdentity, bool canPublish, bool canSubscribe, IReadOnlyCollection<string> canPublishSources, CancellationToken cancellationToken = default)
        {
            LastUpdatedPublishSources = canPublishSources;
            return Task.CompletedTask;
        }

        public Task MutePublishedTrackAsync(string roomName, string participantIdentity, string trackSid, bool muted, CancellationToken cancellationToken = default)
        {
            LastMutedTrackSid = trackSid;
            return Task.CompletedTask;
        }

        public Task RemoveParticipantAsync(string roomName, string participantIdentity, CancellationToken cancellationToken = default)
        {
            LastRemovedIdentity = participantIdentity;
            return Task.CompletedTask;
        }

        public LiveWebhookVerificationResult VerifyAndParseWebhook(string rawBody, string? authorizationHeader)
        {
            var token = authorizationHeader?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true
                ? authorizationHeader["Bearer ".Length..].Trim()
                : authorizationHeader?.Trim() ?? "";

            if (!LiveKitJwtHelper.VerifyWebhookToken(token, rawBody, FakeApiKey, FakeApiSecret, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1), out var err))
            {
                return new LiveWebhookVerificationResult(false, err, null);
            }

            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;
            return new LiveWebhookVerificationResult(true, null, new LiveWebhookEventPayload(
                root.GetProperty("id").GetString()!,
                root.GetProperty("event").GetString()!,
                root.TryGetProperty("createdAt", out var c) ? DateTimeOffset.FromUnixTimeSeconds(c.GetInt64()) : null,
                root.GetProperty("room").GetProperty("sid").GetString(),
                root.GetProperty("room").GetProperty("name").GetString(),
                root.GetProperty("participant").GetProperty("sid").GetString(),
                root.GetProperty("participant").GetProperty("identity").GetString()));
        }
    }
}
