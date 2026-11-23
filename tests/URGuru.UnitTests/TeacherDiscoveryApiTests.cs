using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using URGuru.Modules.Classes.Infrastructure.Persistence;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class TeacherDiscoveryApiTests
{
    [Fact]
    public async Task PublicTeacherRoutesExposeOnlyApprovedActiveTeacherData()
    {
        var database = "teacher-discovery-" + Guid.NewGuid();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<IdentityDbContext>>();
                services.RemoveAll<DbContextOptions<ProfilesDbContext>>();
                services.RemoveAll<DbContextOptions<ClassesDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ProfilesDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ClassesDbContext>>();
                services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database));
                services.AddDbContext<ProfilesDbContext>(o => o.UseInMemoryDatabase(database));
                services.AddDbContext<ClassesDbContext>(o => o.UseInMemoryDatabase(database));
            });
        });
        var teacherId = Guid.NewGuid();
        var hiddenTeacherId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var hiddenUserId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var batchId = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var profiles = scope.ServiceProvider.GetRequiredService<ProfilesDbContext>();
            var classes = scope.ServiceProvider.GetRequiredService<ClassesDbContext>();
            identity.UserAccount.AddRange(
                new() { UserId = userId, AccountStatus = "Active", Email = "private@example.test" },
                new() { UserId = hiddenUserId, AccountStatus = "Suspended" });
            profiles.TeacherProfile.AddRange(
                new() { TeacherId = teacherId, UserId = userId, ApprovalStatus = "Approved", PublicName = "Visible teacher" },
                new() { TeacherId = hiddenTeacherId, UserId = hiddenUserId, ApprovalStatus = "Approved", PublicName = "Hidden teacher" });
            profiles.TeacherSubject.Add(new() { TeacherSubjectId = Guid.NewGuid(), TeacherId = teacherId,
                SubjectId = subjectId, MediumCode = "en", ApprovalStatus = "Approved" });
            classes.ClassOffering.Add(new() { ClassId = classId, TeacherId = teacherId, SubjectId = subjectId,
                Status = "Published", Title = "Biology", TrialAvailable = true });
            classes.ClassBatch.Add(new() { BatchId = batchId, ClassId = classId, Status = "Open", PriceAmount = 1000 });
            classes.ClassSchedule.Add(new() { ScheduleId = Guid.NewGuid(), BatchId = batchId, IsActive = true,
                Weekday = 1, LocalStart = new TimeOnly(9, 0), LocalEnd = new TimeOnly(10, 0) });
            await identity.SaveChangesAsync();
            await profiles.SaveChangesAsync();
            await classes.SaveChangesAsync();
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        using var search = await client.GetAsync($"/api/v1/teachers?subjectId={subjectId}&mediumCode=en&maxFee=1000&weekday=1");
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        using var searchJson = JsonDocument.Parse(await search.Content.ReadAsStringAsync());
        Assert.Equal(1, searchJson.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(teacherId.ToString(), searchJson.RootElement.GetProperty("items")[0].GetProperty("teacherId").GetString());
        Assert.DoesNotContain("private@example.test", searchJson.RootElement.ToString());

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/teachers/{hiddenTeacherId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/teachers/{teacherId}/subjects")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/teachers/{teacherId}/classes")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/teachers/{teacherId}/availability")).StatusCode);
    }
}
