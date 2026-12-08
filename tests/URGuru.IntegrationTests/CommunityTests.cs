using System;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Community;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Community.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class CommunityTests
{
    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task<(ApplicationUser User, string Token)> CreateUserWithRoleAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email,
        string role,
        string fullName,
        bool isTeacherApproved = false)
    {
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                FullName = fullName,
                EmailConfirmed = true,
                IsActive = true,
                SecurityStamp = Guid.NewGuid().ToString()
            };
            var createResult = await userManager.CreateAsync(user, "Valid!Pass123");
            Assert.True(createResult.Succeeded);
            var roleResult = await userManager.AddToRoleAsync(user, role);
            Assert.True(roleResult.Succeeded);

            if (role == UserRoles.Teacher)
            {
                db.TeacherProfiles.Add(new TeacherProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    NicNumber = "198512345678",
                    Headline = "Teacher Headline",
                    VerificationStatus = isTeacherApproved ? VerificationStatus.Approved : VerificationStatus.Pending,
                    DateOfBirth = new DateOnly(1985, 5, 12),
                    ContactNumber = "+94771234567",
                    DistrictCity = "Colombo"
                });
            }
            else if (role == UserRoles.Student)
            {
                db.StudentProfiles.Add(new StudentProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    Grade = 12,
                    Medium = "Tamil"
                });
            }

            await db.SaveChangesAsync();
        }

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        return (null!, token.AccessToken);
    }

    private static async Task<Subject> SeedSubjectAsync(
        AuthFlowTests.AuthHost host,
        string code = "BIO",
        string name = "Biology",
        bool isActive = true)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var subject = new Subject
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = name,
            IsActive = isActive
        };
        db.Subjects.Add(subject);
        await db.SaveChangesAsync();
        return subject;
    }

    private static void SetAuth(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    // 1. Post creation, validation, active A/L subject validation, and subject filtering
    [Fact]
    public async Task Post_creation_validation_active_subject_validation_and_subject_filtering()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var activeSubject1 = await SeedSubjectAsync(host, "BIO", "Biology", isActive: true);
        var activeSubject2 = await SeedSubjectAsync(host, "CHEM", "Chemistry", isActive: true);
        var inactiveSubject = await SeedSubjectAsync(host, "HIST", "History", isActive: false);

        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "student1@example.test", UserRoles.Student, "Student One");
        SetAuth(client, studentToken);

        // Valid creation
        var createReq = new CreateForumPostRequest(activeSubject1.Id, "Question on Photosynthesis", "Can someone explain the light-dependent reactions?");
        var createRes = await client.PostAsJsonAsync("/api/v1/community/posts", createReq);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var created = await createRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>();
        Assert.NotNull(created);
        Assert.Equal("Question on Photosynthesis", created.Title);
        Assert.Equal(activeSubject1.Id, created.SubjectId);
        Assert.Equal("S. O.", created.AuthorDisplayName);
        Assert.Equal(UserRoles.Student, created.AuthorRole);
        Assert.False(created.IsTeacherVerified);
        Assert.Equal(0, created.ActiveCommentCount);

        // Inactive subject rejected
        var (_, s2Token) = await CreateUserWithRoleAsync(host, client, "student-val2@example.test", UserRoles.Student, "Student Val 2");
        SetAuth(client, s2Token);
        var inactiveRes = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(inactiveSubject.Id, "Title", "Content"));
        Assert.Equal(HttpStatusCode.BadRequest, inactiveRes.StatusCode);

        // Non-existent subject rejected
        var notFoundRes = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(Guid.NewGuid(), "Title", "Content"));
        Assert.Equal(HttpStatusCode.BadRequest, notFoundRes.StatusCode);

        // Empty title rejected
        var (_, s3Token) = await CreateUserWithRoleAsync(host, client, "student-val3@example.test", UserRoles.Student, "Student Val 3");
        SetAuth(client, s3Token);
        var emptyTitleRes = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(activeSubject1.Id, "   ", "Content"));
        Assert.Equal(HttpStatusCode.BadRequest, emptyTitleRes.StatusCode);

        // Title exceeding 200 chars rejected
        var longTitleRes = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(activeSubject1.Id, new string('A', 201), "Content"));
        Assert.Equal(HttpStatusCode.BadRequest, longTitleRes.StatusCode);

        // Empty content rejected
        var (_, s4Token) = await CreateUserWithRoleAsync(host, client, "student-val4@example.test", UserRoles.Student, "Student Val 4");
        SetAuth(client, s4Token);
        var emptyContentRes = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(activeSubject1.Id, "Title", "   "));
        Assert.Equal(HttpStatusCode.BadRequest, emptyContentRes.StatusCode);

        // Content exceeding 4000 chars rejected
        var longContentRes = await client.PostAsJsonAsync("/api/v1/community/posts",
            new CreateForumPostRequest(activeSubject1.Id, "Title", new string('A', 4001)));
        Assert.Equal(HttpStatusCode.BadRequest, longContentRes.StatusCode);

        // Subject filtering: Querying Subject 1 returns post, Subject 2 returns empty
        var getSub1 = await client.GetAsync($"/api/v1/community/posts?subjectId={activeSubject1.Id}");
        Assert.Equal(HttpStatusCode.OK, getSub1.StatusCode);
        var pageSub1 = await getSub1.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>();
        Assert.NotNull(pageSub1);
        Assert.Single(pageSub1.Items);

        var getSub2 = await client.GetAsync($"/api/v1/community/posts?subjectId={activeSubject2.Id}");
        Assert.Equal(HttpStatusCode.OK, getSub2.StatusCode);
        var pageSub2 = await getSub2.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>();
        Assert.NotNull(pageSub2);
        Assert.Empty(pageSub2.Items);
    }

    // 2. Pagination boundaries and deterministic ordering
    [Fact]
    public async Task Pagination_boundaries_and_deterministic_ordering()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host, "BIO", "Biology", isActive: true);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "student-paging@example.test", UserRoles.Student, "Paging Student");
        SetAuth(client, studentToken);

        // Seed 5 posts directly into DB with sequential timestamps
        var baseTime = new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == "student-paging@example.test");
            for (int i = 1; i <= 5; i++)
            {
                db.ForumPosts.Add(new ForumPost
                {
                    Id = Guid.NewGuid(),
                    SubjectId = subject.Id,
                    AuthorUserId = user.Id,
                    Title = $"Post {i}",
                    Content = $"Content {i}",
                    Status = ForumStatus.Active,
                    CreatedAtUtc = baseTime.AddMinutes(i)
                });
            }
            await db.SaveChangesAsync();
        }

        // Page 1 with pageSize 2: Expect newest first (Post 5, Post 4)
        var res1 = await client.GetAsync($"/api/v1/community/posts?subjectId={subject.Id}&page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var page1 = await res1.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>();
        Assert.NotNull(page1);
        Assert.Equal(5, page1.TotalCount);
        Assert.Equal(3, page1.TotalPages);
        Assert.Equal(1, page1.Page);
        Assert.Equal(2, page1.PageSize);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal("Post 5", page1.Items[0].Title);
        Assert.Equal("Post 4", page1.Items[1].Title);

        // Page 2 with pageSize 2: Expect Post 3, Post 2
        var res2 = await client.GetAsync($"/api/v1/community/posts?subjectId={subject.Id}&page=2&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var page2 = await res2.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>();
        Assert.NotNull(page2);
        Assert.Equal(2, page2.Items.Count);
        Assert.Equal("Post 3", page2.Items[0].Title);
        Assert.Equal("Post 2", page2.Items[1].Title);

        // Page size capped at 100
        var resMax = await client.GetAsync($"/api/v1/community/posts?subjectId={subject.Id}&page=1&pageSize=500");
        Assert.Equal(HttpStatusCode.OK, resMax.StatusCode);
        var pageMax = await resMax.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>();
        Assert.NotNull(pageMax);
        Assert.Equal(100, pageMax.PageSize);
    }

    // 3. Anonymous access rejection and role restrictions
    [Fact]
    public async Task Anonymous_access_rejection_and_role_restrictions()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var dummyId = Guid.NewGuid();

        // Anonymous access rejected across all endpoints
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/community/posts?subjectId={subject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "T", "C"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/community/posts/{dummyId}/comments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync($"/api/v1/community/posts/{dummyId}/comments", new CreateForumCommentRequest("C", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(dummyId, null, "Reason"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PatchAsJsonAsync($"/api/v1/admin/community/content/{dummyId}/status", new UpdateContentStatusRequest(ForumStatus.Hidden, "Reason"))).StatusCode);

        // Role restriction: Admin user cannot post to forum (requires Student or Teacher)
        var (_, adminToken) = await CreateUserWithRoleAsync(host, client, "admin-poster@example.test", UserRoles.Admin, "Admin Poster");
        SetAuth(client, adminToken);
        var adminPostRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Title", "Content"));
        Assert.Equal(HttpStatusCode.Forbidden, adminPostRes.StatusCode);
    }

    // 4. Threaded replies and rejection of cross-post or inactive parents
    [Fact]
    public async Task Threaded_replies_and_rejection_of_cross_post_or_inactive_parents()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "thread-student@example.test", UserRoles.Student, "Thread Student");
        SetAuth(client, studentToken);

        // Create Post 1 and Post 2
        var p1Res = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Post 1", "Content 1"));
        var post1 = (await p1Res.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        var p2Res = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Post 2", "Content 2"));
        var post2 = (await p2Res.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        // Add root comment C1 to Post 1
        var c1Res = await client.PostAsJsonAsync($"/api/v1/community/posts/{post1.Id}/comments", new CreateForumCommentRequest("Root Comment C1", null));
        Assert.Equal(HttpStatusCode.Created, c1Res.StatusCode);
        var comment1 = (await c1Res.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

        // Add reply C2 to Comment C1 on Post 1
        var c2Res = await client.PostAsJsonAsync($"/api/v1/community/posts/{post1.Id}/comments", new CreateForumCommentRequest("Reply C2 to C1", comment1.Id));
        Assert.Equal(HttpStatusCode.Created, c2Res.StatusCode);
        var comment2 = (await c2Res.Content.ReadFromJsonAsync<ForumCommentResponse>())!;
        Assert.Equal(comment1.Id, comment2.ParentCommentId);

        // Add comment C3 on Post 2
        var c3Res = await client.PostAsJsonAsync($"/api/v1/community/posts/{post2.Id}/comments", new CreateForumCommentRequest("Comment C3 on Post 2", null));
        var comment3 = (await c3Res.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

        // Cross-post rejection: Trying to reply to C3 (from Post 2) while posting to Post 1
        var crossPostRes = await client.PostAsJsonAsync($"/api/v1/community/posts/{post1.Id}/comments", new CreateForumCommentRequest("Cross post reply", comment3.Id));
        Assert.Equal(HttpStatusCode.BadRequest, crossPostRes.StatusCode);

        // Moderated parent rejection: Moderate C1 to Hidden, then attempt to reply to it
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var c1Db = await db.ForumComments.SingleAsync(c => c.Id == comment1.Id);
            c1Db.Status = ForumStatus.Hidden;
            await db.SaveChangesAsync();
        }

        var replyInactiveRes = await client.PostAsJsonAsync($"/api/v1/community/posts/{post1.Id}/comments", new CreateForumCommentRequest("Reply to hidden C1", comment1.Id));
        Assert.Equal(HttpStatusCode.BadRequest, replyInactiveRes.StatusCode);
    }

    // 5. Verified versus unverified teacher attribution
    [Fact]
    public async Task Verified_versus_unverified_teacher_attribution()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);

        var (_, approvedTeacherToken) = await CreateUserWithRoleAsync(host, client, "approved-teacher@example.test", UserRoles.Teacher, "Mr. Silva", isTeacherApproved: true);
        var (_, pendingTeacherToken) = await CreateUserWithRoleAsync(host, client, "pending-teacher@example.test", UserRoles.Teacher, "Mr. Fernando", isTeacherApproved: false);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "student-attr@example.test", UserRoles.Student, "Nimal Perera");

        // Approved Teacher creates post
        SetAuth(client, approvedTeacherToken);
        var approvedRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Physics Mechanics Guide", "Here is a breakdown."));
        Assert.Equal(HttpStatusCode.Created, approvedRes.StatusCode);
        var approvedPost = (await approvedRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;
        Assert.Equal("Mr. Silva", approvedPost.AuthorDisplayName);
        Assert.Equal(UserRoles.Teacher, approvedPost.AuthorRole);
        Assert.True(approvedPost.IsTeacherVerified);

        // Pending Teacher creates post
        SetAuth(client, pendingTeacherToken);
        var pendingRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Pending Teacher Note", "Some notes."));
        Assert.Equal(HttpStatusCode.Created, pendingRes.StatusCode);
        var pendingPost = (await pendingRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;
        Assert.Equal("Mr. Fernando", pendingPost.AuthorDisplayName);
        Assert.Equal(UserRoles.Teacher, pendingPost.AuthorRole);
        Assert.False(pendingPost.IsTeacherVerified);

        // Student creates post
        SetAuth(client, studentToken);
        var studentRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Student Question", "Help needed."));
        Assert.Equal(HttpStatusCode.Created, studentRes.StatusCode);
        var studentPost = (await studentRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;
        Assert.Equal("N. P.", studentPost.AuthorDisplayName);
        Assert.Equal(UserRoles.Student, studentPost.AuthorRole);
        Assert.False(studentPost.IsTeacherVerified);
    }

    // 6. No sensitive author fields in responses
    [Fact]
    public async Task No_sensitive_author_fields_in_responses()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, teacherToken) = await CreateUserWithRoleAsync(host, client, "secret-teacher@example.test", UserRoles.Teacher, "Safe Teacher Name", isTeacherApproved: true);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "secret-student@example.test", UserRoles.Student, "Private Student Fullname");
        var (_, anonStudentToken) = await CreateUserWithRoleAsync(host, client, "anon-student@example.test", UserRoles.Student, "   ");

        // Teacher post & comment
        SetAuth(client, teacherToken);
        var postRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Teacher Post", "Safe Content"));
        var post = (await postRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("Teacher Comment", null));

        // Student with full name posts and comments: Display name must be safe initials "P. S. F."
        SetAuth(client, studentToken);
        var sPostRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Student Post", "Student Content"));
        var sPost = (await sPostRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;
        Assert.Equal("P. S. F.", sPost.AuthorDisplayName);

        var sCommentRes = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("Student Comment", null));
        var sComment = (await sCommentRes.Content.ReadFromJsonAsync<ForumCommentResponse>())!;
        Assert.Equal("P. S. F.", sComment.AuthorDisplayName);

        // Student with whitespace name falls back to "Student"
        SetAuth(client, anonStudentToken);
        var anonPostRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Anon Student Post", "Anon Content"));
        var anonPost = (await anonPostRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;
        Assert.Equal("Student", anonPost.AuthorDisplayName);

        // Read raw JSON from posts endpoint
        var rawPostsJson = await client.GetStringAsync($"/api/v1/community/posts?subjectId={subject.Id}");
        Assert.DoesNotContain("secret-teacher@example.test", rawPostsJson);
        Assert.DoesNotContain("secret-student@example.test", rawPostsJson);
        Assert.DoesNotContain("Private Student Fullname", rawPostsJson);
        Assert.DoesNotContain("198512345678", rawPostsJson); // NIC
        Assert.DoesNotContain("+94771234567", rawPostsJson); // Phone
        Assert.DoesNotContain("PasswordHash", rawPostsJson);
        Assert.DoesNotContain("SecurityStamp", rawPostsJson);
        Assert.DoesNotContain("authorUserId", rawPostsJson, StringComparison.OrdinalIgnoreCase);

        // Read raw JSON from comments endpoint
        var rawCommentsJson = await client.GetStringAsync($"/api/v1/community/posts/{post.Id}/comments");
        Assert.DoesNotContain("secret-teacher@example.test", rawCommentsJson);
        Assert.DoesNotContain("secret-student@example.test", rawCommentsJson);
        Assert.DoesNotContain("Private Student Fullname", rawCommentsJson);
        Assert.DoesNotContain("198512345678", rawCommentsJson);
        Assert.DoesNotContain("+94771234567", rawCommentsJson);
        Assert.DoesNotContain("authorUserId", rawCommentsJson, StringComparison.OrdinalIgnoreCase);
    }

    // 7. Report target XOR validation, missing targets, and duplicate protection
    [Fact]
    public async Task Report_target_XOR_validation_missing_targets_and_duplicate_protection()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "reporting-student@example.test", UserRoles.Student, "Reporting Student");
        SetAuth(client, studentToken);

        var postRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Post to Report", "Post content"));
        var post = (await postRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        var commentRes = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("Comment to Report", null));
        var comment = (await commentRes.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

        // Both PostId and CommentId provided -> 400
        var bothRes = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(post.Id, comment.Id, "Reason"));
        Assert.Equal(HttpStatusCode.BadRequest, bothRes.StatusCode);

        // Neither PostId nor CommentId provided -> 400
        var neitherRes = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(null, null, "Reason"));
        Assert.Equal(HttpStatusCode.BadRequest, neitherRes.StatusCode);

        // Missing/non-existent PostId -> 404
        var notFoundPostRes = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(Guid.NewGuid(), null, "Reason"));
        Assert.Equal(HttpStatusCode.NotFound, notFoundPostRes.StatusCode);

        // Missing/non-existent CommentId -> 404
        var notFoundCommentRes = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(null, Guid.NewGuid(), "Reason"));
        Assert.Equal(HttpStatusCode.NotFound, notFoundCommentRes.StatusCode);

        // Empty reason -> 400
        var emptyReasonRes = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(post.Id, null, "   "));
        Assert.Equal(HttpStatusCode.BadRequest, emptyReasonRes.StatusCode);

        // Valid post report
        var validPostReport = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(post.Id, null, "Inappropriate language"));
        Assert.Equal(HttpStatusCode.Created, validPostReport.StatusCode);

        // Duplicate post report by same user -> 409 Conflict
        var dupPostReport = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(post.Id, null, "Repeated report"));
        Assert.Equal(HttpStatusCode.Conflict, dupPostReport.StatusCode);

        // Valid comment report
        var validCommentReport = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(null, comment.Id, "Spam link"));
        Assert.Equal(HttpStatusCode.Created, validCommentReport.StatusCode);

        // Duplicate comment report by same user -> 409 Conflict
        var dupCommentReport = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(null, comment.Id, "Repeated comment report"));
        Assert.Equal(HttpStatusCode.Conflict, dupCommentReport.StatusCode);
    }

    // 8. Admin hide/delete workflow, report updates, audit reason, admin identity, and timestamps
    [Fact]
    public async Task Admin_hide_delete_workflow_report_updates_audit_reason_and_timestamps()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "author-student@example.test", UserRoles.Student, "Author Student");
        var (_, reporterToken) = await CreateUserWithRoleAsync(host, client, "reporter-student@example.test", UserRoles.Student, "Reporter Student");
        var (adminUser, adminToken) = await CreateUserWithRoleAsync(host, client, "community-admin@example.test", UserRoles.Admin, "Platform Admin");

        // Author creates post
        SetAuth(client, studentToken);
        var postRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Offensive Post", "Inappropriate text"));
        var post = (await postRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        // Reporter reports post
        SetAuth(client, reporterToken);
        await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(post.Id, null, "Violates safety guidelines"));

        // Admin moderates post to Hidden
        SetAuth(client, adminToken);
        var modRes = await client.PatchAsJsonAsync($"/api/v1/admin/community/content/{post.Id}/status",
            new UpdateContentStatusRequest(ForumStatus.Hidden, "Confirmed community guidelines violation."));
        Assert.Equal(HttpStatusCode.OK, modRes.StatusCode);
        var modDto = await modRes.Content.ReadFromJsonAsync<ModerateContentResponse>();
        Assert.NotNull(modDto);
        Assert.Equal(post.Id, modDto.ContentId);
        Assert.Equal("Post", modDto.ContentType);
        Assert.Equal("Hidden", modDto.Status);
        Assert.Equal(1, modDto.ActionedReportsCount);

        // Verify DB updates
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var postDb = await db.ForumPosts.SingleAsync(p => p.Id == post.Id);
            Assert.Equal(ForumStatus.Hidden, postDb.Status);
            Assert.NotNull(postDb.UpdatedAtUtc);

            var reportDb = await db.ForumReports.SingleAsync(r => r.ForumPostId == post.Id);
            Assert.Equal(ForumReportStatus.Actioned, reportDb.Status);
            Assert.NotNull(reportDb.ReviewedAtUtc);
            Assert.NotNull(reportDb.ReviewedByAdminId);

            var auditLog = await db.AuditLogs.SingleAsync(a => a.EntityId == post.Id.ToString());
            Assert.Equal("Community.ModerateContent", auditLog.ActionType);
            Assert.Equal("ForumPost", auditLog.EntityType);
            Assert.Contains("Confirmed community guidelines violation.", auditLog.Description);
        }
    }

    // 9. Non-admin moderation returns 403
    [Fact]
    public async Task Non_admin_moderation_returns_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "student-mod@example.test", UserRoles.Student, "Student Mod");
        var (_, teacherToken) = await CreateUserWithRoleAsync(host, client, "teacher-mod@example.test", UserRoles.Teacher, "Teacher Mod");

        SetAuth(client, studentToken);
        var postRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Some Post", "Some Content"));
        var post = (await postRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        // Student attempt -> 403
        var studentModRes = await client.PatchAsJsonAsync($"/api/v1/admin/community/content/{post.Id}/status",
            new UpdateContentStatusRequest(ForumStatus.Hidden, "Reason"));
        Assert.Equal(HttpStatusCode.Forbidden, studentModRes.StatusCode);

        // Teacher attempt -> 403
        SetAuth(client, teacherToken);
        var teacherModRes = await client.PatchAsJsonAsync($"/api/v1/admin/community/content/{post.Id}/status",
            new UpdateContentStatusRequest(ForumStatus.Hidden, "Reason"));
        Assert.Equal(HttpStatusCode.Forbidden, teacherModRes.StatusCode);
    }

    // 10. Per-user post rate limit returns 429 when exceeded
    [Fact]
    public async Task Per_user_post_rate_limit_returns_429_when_exceeded()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "rate-limit-student@example.test", UserRoles.Student, "Rate Student");
        SetAuth(client, studentToken);

        // 1st post within minute -> 201
        var res1 = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Post 1", "Content 1"));
        Assert.Equal(HttpStatusCode.Created, res1.StatusCode);

        // 2nd post within minute -> 201
        var res2 = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Post 2", "Content 2"));
        Assert.Equal(HttpStatusCode.Created, res2.StatusCode);

        // 3rd post within minute -> 429 Too Many Requests
        var res3 = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Post 3", "Content 3"));
        Assert.Equal(HttpStatusCode.TooManyRequests, res3.StatusCode);
    }

    // 11. Hidden/deleted posts and comments remain absent from public responses and counts
    [Fact]
    public async Task Hidden_and_deleted_posts_and_comments_remain_absent_from_public_responses()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "filter-student@example.test", UserRoles.Student, "Filter Student");
        SetAuth(client, studentToken);

        // Create 2 posts: Post A and Post B
        var pARes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Post A (Active)", "Content A"));
        var postA = (await pARes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        var pBRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Post B (Hidden)", "Content B"));
        var postB = (await pBRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        // Add 2 comments to Post A: Comment A1 and Comment A2 (reply to A1)
        var cA1Res = await client.PostAsJsonAsync($"/api/v1/community/posts/{postA.Id}/comments", new CreateForumCommentRequest("Comment A1", null));
        var commentA1 = (await cA1Res.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

        var cA2Res = await client.PostAsJsonAsync($"/api/v1/community/posts/{postA.Id}/comments", new CreateForumCommentRequest("Comment A2 (Reply)", commentA1.Id));
        var commentA2 = (await cA2Res.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

        // Moderate Post B to Hidden
        // Moderate Comment A1 to Deleted
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var pB = await db.ForumPosts.SingleAsync(p => p.Id == postB.Id);
            pB.Status = ForumStatus.Hidden;

            var cA1 = await db.ForumComments.SingleAsync(c => c.Id == commentA1.Id);
            cA1.Status = ForumStatus.Deleted;

            await db.SaveChangesAsync();
        }

        // Check posts listing: Post B is completely absent
        var listRes = await client.GetAsync($"/api/v1/community/posts?subjectId={subject.Id}");
        var postList = (await listRes.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>())!;
        Assert.Single(postList.Items);
        Assert.Equal(postA.Id, postList.Items[0].Id);
        // Comment count on Post A only counts active comments (Comment A2 is active, A1 is deleted -> count is 1)
        Assert.Equal(1, postList.Items[0].ActiveCommentCount);

        // Getting comments on Hidden Post B returns 404
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/community/posts/{postB.Id}/comments")).StatusCode);

        // Getting comments on Post A:
        // Moderated parent A1 is omitted from response.
        // Active reply A2 is preserved at top-level with its own content without leaking A1's deleted content.
        var commentsRes = await client.GetAsync($"/api/v1/community/posts/{postA.Id}/comments");
        Assert.Equal(HttpStatusCode.OK, commentsRes.StatusCode);
        var commentsList = (await commentsRes.Content.ReadFromJsonAsync<CommunityPagedResult<ForumCommentResponse>>())!;
        Assert.Single(commentsList.Items);
        Assert.Equal(commentA2.Id, commentsList.Items[0].Id);
        Assert.Null(commentsList.Items[0].ParentCommentId); // Promoted to root
    }

    // 12. Comments cannot be added to hidden/deleted posts
    [Fact]
    public async Task Comments_cannot_be_added_to_hidden_or_deleted_posts()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "inactive-post-student@example.test", UserRoles.Student, "Student");
        SetAuth(client, studentToken);

        var postRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Post to Hide", "Content"));
        var post = (await postRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        // Moderate to Hidden
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var pDb = await db.ForumPosts.SingleAsync(p => p.Id == post.Id);
            pDb.Status = ForumStatus.Hidden;
            await db.SaveChangesAsync();
        }

        // Attempting to comment on hidden post -> 404
        var addCommentRes = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("Comment", null));
        Assert.Equal(HttpStatusCode.NotFound, addCommentRes.StatusCode);
    }

    // 13. Moderation succeeds and is audited when no reports exist
    [Fact]
    public async Task Moderation_succeeds_and_is_audited_when_no_reports_exist()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "unreported-student@example.test", UserRoles.Student, "Student");
        var (_, adminToken) = await CreateUserWithRoleAsync(host, client, "clean-admin@example.test", UserRoles.Admin, "Admin");

        SetAuth(client, studentToken);
        var postRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Unreported Post", "Content"));
        var post = (await postRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        var commentRes = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("Unreported Comment", null));
        var comment = (await commentRes.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

        // Admin moderates comment directly (0 reports exist)
        SetAuth(client, adminToken);
        var modRes = await client.PatchAsJsonAsync($"/api/v1/admin/community/content/{comment.Id}/status?contentType=comment",
            new UpdateContentStatusRequest(ForumStatus.Deleted, "Direct administrative spam cleanup."));

        Assert.Equal(HttpStatusCode.OK, modRes.StatusCode);
        var modDto = await modRes.Content.ReadFromJsonAsync<ModerateContentResponse>();
        Assert.NotNull(modDto);
        Assert.Equal(comment.Id, modDto.ContentId);
        Assert.Equal("Comment", modDto.ContentType);
        Assert.Equal("Deleted", modDto.Status);
        Assert.Equal(0, modDto.ActionedReportsCount);

        // Verify AuditLog exists in database
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var auditLog = await db.AuditLogs.SingleAsync(a => a.EntityId == comment.Id.ToString());
            Assert.Equal("Community.ModerateContent", auditLog.ActionType);
            Assert.Equal("ForumComment", auditLog.EntityType);
            Assert.Contains("Direct administrative spam cleanup.", auditLog.Description);
        }
    }

    // 14. Reply nesting depth boundary enforcement
    [Fact]
    public async Task Reply_nesting_depth_boundary_enforcement()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "depth-student@example.test", UserRoles.Student, "Depth Student");
        SetAuth(client, studentToken);

        var pRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Depth Post", "Depth Content"));
        var post = (await pRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        // Level 0: Root comment
        var c0Res = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("Root Comment (Level 0)", null));
        Assert.Equal(HttpStatusCode.Created, c0Res.StatusCode);
        var c0 = (await c0Res.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

        // Level 1: Reply to Root (Level 0) -> Allowed
        var c1Res = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("Reply (Level 1)", c0.Id));
        Assert.Equal(HttpStatusCode.Created, c1Res.StatusCode);
        var c1 = (await c1Res.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

        // Level 2: Reply to Level 1 -> Allowed
        var c2Res = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("Reply to Reply (Level 2)", c1.Id));
        Assert.Equal(HttpStatusCode.Created, c2Res.StatusCode);
        var c2 = (await c2Res.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

        // Level 3: Reply to Level 2 -> Rejected (depth 2 exceeded)
        var c3Res = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("Reply to Level 2 (Level 3 - Should fail)", c2.Id));
        Assert.Equal(HttpStatusCode.BadRequest, c3Res.StatusCode);

        // Verify thread structure in GET /comments
        var listRes = await client.GetAsync($"/api/v1/community/posts/{post.Id}/comments");
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var list = (await listRes.Content.ReadFromJsonAsync<CommunityPagedResult<ForumCommentResponse>>())!;
        Assert.Single(list.Items);
        var rootItem = list.Items[0];
        Assert.Equal(c0.Id, rootItem.Id);
        Assert.Single(rootItem.Replies);
        var l1Item = rootItem.Replies[0];
        Assert.Equal(c1.Id, l1Item.Id);
        Assert.Single(l1Item.Replies);
        var l2Item = l1Item.Replies[0];
        Assert.Equal(c2.Id, l2Item.Id);
        Assert.Empty(l2Item.Replies);
    }

    // 15. Comment pagination and bounded thread retrieval
    [Fact]
    public async Task Comment_pagination_and_bounded_thread_retrieval()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var subject = await SeedSubjectAsync(host);
        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "paged-comments@example.test", UserRoles.Student, "Comment Pager");
        SetAuth(client, studentToken);

        var pRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Paged Thread Post", "Content"));
        var post = (await pRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

        // Seed 5 root comments with 1 reply each directly into DB
        var baseTime = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == "paged-comments@example.test");
            for (int i = 1; i <= 5; i++)
            {
                var root = new ForumComment
                {
                    Id = Guid.NewGuid(),
                    ForumPostId = post.Id,
                    AuthorUserId = user.Id,
                    Content = $"Root {i}",
                    Status = ForumStatus.Active,
                    CreatedAtUtc = baseTime.AddMinutes(i * 10)
                };
                db.ForumComments.Add(root);

                var reply = new ForumComment
                {
                    Id = Guid.NewGuid(),
                    ForumPostId = post.Id,
                    AuthorUserId = user.Id,
                    ParentCommentId = root.Id,
                    Content = $"Reply to Root {i}",
                    Status = ForumStatus.Active,
                    CreatedAtUtc = baseTime.AddMinutes(i * 10 + 1)
                };
                db.ForumComments.Add(reply);
            }
            await db.SaveChangesAsync();
        }

        // Page 1 with pageSize 2: Expect Root 1 and Root 2 with their replies
        var p1Res = await client.GetAsync($"/api/v1/community/posts/{post.Id}/comments?page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, p1Res.StatusCode);
        var p1 = (await p1Res.Content.ReadFromJsonAsync<CommunityPagedResult<ForumCommentResponse>>())!;
        Assert.Equal(5, p1.TotalCount);
        Assert.Equal(3, p1.TotalPages);
        Assert.Equal(1, p1.Page);
        Assert.Equal(2, p1.PageSize);
        Assert.Equal(2, p1.Items.Count);
        Assert.Equal("Root 1", p1.Items[0].Content);
        Assert.Single(p1.Items[0].Replies);
        Assert.Equal("Reply to Root 1", p1.Items[0].Replies[0].Content);
        Assert.Equal("Root 2", p1.Items[1].Content);
        Assert.Single(p1.Items[1].Replies);

        // Page 2 with pageSize 2: Expect Root 3 and Root 4
        var p2Res = await client.GetAsync($"/api/v1/community/posts/{post.Id}/comments?page=2&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, p2Res.StatusCode);
        var p2 = (await p2Res.Content.ReadFromJsonAsync<CommunityPagedResult<ForumCommentResponse>>())!;
        Assert.Equal(2, p2.Items.Count);
        Assert.Equal("Root 3", p2.Items[0].Content);
        Assert.Equal("Root 4", p2.Items[1].Content);

        // Page 3 with pageSize 2: Expect Root 5
        var p3Res = await client.GetAsync($"/api/v1/community/posts/{post.Id}/comments?page=3&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, p3Res.StatusCode);
        var p3 = (await p3Res.Content.ReadFromJsonAsync<CommunityPagedResult<ForumCommentResponse>>())!;
        Assert.Single(p3.Items);
        Assert.Equal("Root 5", p3.Items[0].Content);
    }

    [Fact]
    public async Task Admin_Lists_Community_Reports_With_Auth_And_Status_Filtering()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/community/reports")).StatusCode);

        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "report-student@example.test", UserRoles.Student, "Report Student");
        var (_, adminToken) = await CreateUserWithRoleAsync(host, client, "report-admin@example.test", UserRoles.Admin, "Report Admin");
        var subject = await SeedSubjectAsync(host, "BIO", "Biology", isActive: true);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/community/reports")).StatusCode);

        Guid postId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var studentUser = await db.Users.SingleAsync(u => u.Email == "report-student@example.test");
            var post = new ForumPost
            {
                Id = Guid.NewGuid(),
                SubjectId = subject.Id,
                AuthorUserId = studentUser.Id,
                Title = "Reported Post",
                Content = "Post content needing review",
                Status = ForumStatus.Active,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            db.ForumPosts.Add(post);
            db.ForumReports.Add(new ForumReport
            {
                Id = Guid.NewGuid(),
                ReportedByUserId = studentUser.Id,
                ForumPostId = post.Id,
                Reason = "Spam content",
                Status = ForumReportStatus.Pending,
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
            postId = post.Id;
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var pendingRes = await client.GetAsync("/api/v1/admin/community/reports?status=Pending");
        Assert.Equal(HttpStatusCode.OK, pendingRes.StatusCode);
        var pendingPage = (await pendingRes.Content.ReadFromJsonAsync<CommunityPagedResult<AdminCommunityReportResponse>>())!;
        Assert.Single(pendingPage.Items);
        Assert.Equal("Post", pendingPage.Items[0].ContentType);
        Assert.Equal(postId, pendingPage.Items[0].ContentId);
        Assert.Equal("Spam content", pendingPage.Items[0].ReportReason);

        var modRes = await client.PatchAsJsonAsync($"/api/v1/admin/community/content/{postId}/status?contentType=post",
            new UpdateContentStatusRequest(ForumStatus.Hidden, "Confirmed spam"));
        Assert.Equal(HttpStatusCode.OK, modRes.StatusCode);

        var actionedRes = await client.GetAsync("/api/v1/admin/community/reports?status=Actioned");
        Assert.Equal(HttpStatusCode.OK, actionedRes.StatusCode);
        var actionedPage = (await actionedRes.Content.ReadFromJsonAsync<CommunityPagedResult<AdminCommunityReportResponse>>())!;
        Assert.Single(actionedPage.Items);
        Assert.Equal("Actioned", actionedPage.Items[0].ReportStatus);
    }

    [Fact]
    public async Task Forum_filters_and_posts_support_unfiltered_stream_subject_combined_dedup_pagination_and_validation()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "feed-student@example.test", UserRoles.Student, "Feed Student");
        var (_, adminToken) = await CreateUserWithRoleAsync(host, client, "feed-admin@example.test", UserRoles.Admin, "Feed Admin");

        Guid bioStreamId, mathsStreamId, bioSubId, chemSubId, cmathSubId;
        Guid hiddenPostId, postBioId, postChem1Id, postChem2Id, postCmathId;

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var studentUser = await db.Users.SingleAsync(u => u.Email == "feed-student@example.test");

            var bioStream = new URGuru.Modules.Catalog.Domain.Stream { Id = Guid.NewGuid(), Code = "BIO", Name = "Biological Science", IsActive = true };
            var mathsStream = new URGuru.Modules.Catalog.Domain.Stream { Id = Guid.NewGuid(), Code = "MATHS", Name = "Physical Science (Maths)", IsActive = true };
            var inactiveStream = new URGuru.Modules.Catalog.Domain.Stream { Id = Guid.NewGuid(), Code = "OLD", Name = "Inactive Stream", IsActive = false };
            db.Streams.AddRange(bioStream, mathsStream, inactiveStream);

            var bioSub = new Subject { Id = Guid.NewGuid(), Code = "BIO", Name = "Biology", IsActive = true };
            var chemSub = new Subject { Id = Guid.NewGuid(), Code = "CHEM", Name = "Chemistry", IsActive = true };
            var cmathSub = new Subject { Id = Guid.NewGuid(), Code = "CMATH", Name = "Combined Mathematics", IsActive = true };
            db.Subjects.AddRange(bioSub, chemSub, cmathSub);

            // Chemistry belongs to BOTH BIO and MATHS streams
            db.StreamSubjects.AddRange(
                new StreamSubject { StreamId = bioStream.Id, SubjectId = bioSub.Id, IsMandatory = true },
                new StreamSubject { StreamId = bioStream.Id, SubjectId = chemSub.Id, IsMandatory = true },
                new StreamSubject { StreamId = mathsStream.Id, SubjectId = chemSub.Id, IsMandatory = true },
                new StreamSubject { StreamId = mathsStream.Id, SubjectId = cmathSub.Id, IsMandatory = true }
            );

            var baseTime = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
            var p1 = new ForumPost
            {
                Id = Guid.NewGuid(),
                SubjectId = bioSub.Id,
                AuthorUserId = studentUser.Id,
                Title = "Bio Question",
                Content = "Cell division question",
                Status = ForumStatus.Active,
                CreatedAtUtc = baseTime
            };
            var p2 = new ForumPost
            {
                Id = Guid.NewGuid(),
                SubjectId = chemSub.Id,
                AuthorUserId = studentUser.Id,
                Title = "Chem Question 1",
                Content = "Shared subject post 1",
                Status = ForumStatus.Active,
                CreatedAtUtc = baseTime.AddMinutes(1)
            };
            var p3 = new ForumPost
            {
                Id = Guid.NewGuid(),
                SubjectId = cmathSub.Id,
                AuthorUserId = studentUser.Id,
                Title = "Maths Question",
                Content = "Integration question",
                Status = ForumStatus.Active,
                CreatedAtUtc = baseTime.AddMinutes(2)
            };
            var p4 = new ForumPost
            {
                Id = Guid.NewGuid(),
                SubjectId = chemSub.Id,
                AuthorUserId = studentUser.Id,
                Title = "Chem Question 2",
                Content = "Newest shared subject post",
                Status = ForumStatus.Active,
                CreatedAtUtc = baseTime.AddMinutes(3)
            };
            var hidden = new ForumPost
            {
                Id = Guid.NewGuid(),
                SubjectId = bioSub.Id,
                AuthorUserId = studentUser.Id,
                Title = "Hidden Bio Question",
                Content = "Should not appear",
                Status = ForumStatus.Hidden,
                CreatedAtUtc = baseTime.AddMinutes(4)
            };
            db.ForumPosts.AddRange(p1, p2, p3, p4, hidden);
            await db.SaveChangesAsync();

            bioStreamId = bioStream.Id;
            mathsStreamId = mathsStream.Id;
            bioSubId = bioSub.Id;
            chemSubId = chemSub.Id;
            cmathSubId = cmathSub.Id;
            postBioId = p1.Id;
            postChem1Id = p2.Id;
            postCmathId = p3.Id;
            postChem2Id = p4.Id;
            hiddenPostId = hidden.Id;
        }

        // Admin cannot access student/teacher forum filters
        SetAuth(client, adminToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/community/filters")).StatusCode);

        // Student loads filter options
        SetAuth(client, studentToken);
        var filtersRes = await client.GetAsync("/api/v1/community/filters");
        Assert.Equal(HttpStatusCode.OK, filtersRes.StatusCode);
        var filters = (await filtersRes.Content.ReadFromJsonAsync<ForumFilterOptionsResponse>())!;
        Assert.Contains(filters.Streams, s => s.Id == bioStreamId);
        Assert.Contains(filters.Streams, s => s.Id == mathsStreamId);
        Assert.DoesNotContain(filters.Streams, s => s.Code == "OLD");
        Assert.Contains(filters.Subjects, s => s.Id == bioSubId);
        Assert.Contains(filters.Subjects, s => s.Id == chemSubId);
        Assert.Contains(filters.Subjects, s => s.Id == cmathSubId);
        var chemOption = filters.Subjects.Single(s => s.Id == chemSubId);
        Assert.Contains(bioStreamId, chemOption.StreamIds);
        Assert.Contains(mathsStreamId, chemOption.StreamIds);

        // 1. No filters -> all 4 active posts, deduplicated, newest-first, hidden excluded, with subject metadata
        var allRes = await client.GetAsync("/api/v1/community/posts");
        Assert.Equal(HttpStatusCode.OK, allRes.StatusCode);
        var allPage = (await allRes.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>())!;
        Assert.Equal(4, allPage.TotalCount);
        Assert.Equal([postChem2Id, postCmathId, postChem1Id, postBioId], allPage.Items.Select(i => i.Id).ToArray());
        Assert.DoesNotContain(allPage.Items, i => i.Id == hiddenPostId);
        Assert.Equal("Chemistry", allPage.Items[0].SubjectName);
        Assert.Equal("CHEM", allPage.Items[0].SubjectCode);

        // 2. Pagination across unfiltered feed
        var p1Res = await client.GetAsync("/api/v1/community/posts?page=1&pageSize=2");
        var p1Page = (await p1Res.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>())!;
        Assert.Equal(4, p1Page.TotalCount);
        Assert.Equal(2, p1Page.TotalPages);
        Assert.Equal([postChem2Id, postCmathId], p1Page.Items.Select(i => i.Id).ToArray());

        var p2Res = await client.GetAsync("/api/v1/community/posts?page=2&pageSize=2");
        var p2Page = (await p2Res.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>())!;
        Assert.Equal([postChem1Id, postBioId], p2Page.Items.Select(i => i.Id).ToArray());

        // 3. Stream only -> BIO stream includes Biology + shared Chemistry (3 posts)
        var bioStreamRes = await client.GetAsync($"/api/v1/community/posts?streamId={bioStreamId}");
        var bioStreamPage = (await bioStreamRes.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>())!;
        Assert.Equal(3, bioStreamPage.TotalCount);
        Assert.Equal([postChem2Id, postChem1Id, postBioId], bioStreamPage.Items.Select(i => i.Id).ToArray());

        // 4. Subject only -> Chemistry (2 posts)
        var chemSubRes = await client.GetAsync($"/api/v1/community/posts?subjectId={chemSubId}");
        var chemSubPage = (await chemSubRes.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>())!;
        Assert.Equal(2, chemSubPage.TotalCount);
        Assert.Equal([postChem2Id, postChem1Id], chemSubPage.Items.Select(i => i.Id).ToArray());

        // 5. Combined valid stream + matching subject -> intersection
        var combinedRes = await client.GetAsync($"/api/v1/community/posts?streamId={mathsStreamId}&subjectId={chemSubId}");
        var combinedPage = (await combinedRes.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>())!;
        Assert.Equal(2, combinedPage.TotalCount);

        // 6. Combined valid stream + non-member subject -> 200 OK empty intersection
        var mismatchRes = await client.GetAsync($"/api/v1/community/posts?streamId={bioStreamId}&subjectId={cmathSubId}");
        Assert.Equal(HttpStatusCode.OK, mismatchRes.StatusCode);
        var mismatchPage = (await mismatchRes.Content.ReadFromJsonAsync<CommunityPagedResult<ForumPostSummaryResponse>>())!;
        Assert.Empty(mismatchPage.Items);
        Assert.Equal(0, mismatchPage.TotalCount);

        // 7. Validation: malformed GUID -> 400, empty GUID -> 400, unknown GUID -> 404
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/community/posts?streamId=not-a-guid")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/community/posts?streamId={Guid.Empty}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/community/posts?streamId={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/community/posts?subjectId={Guid.NewGuid()}")).StatusCode);
    }
}
