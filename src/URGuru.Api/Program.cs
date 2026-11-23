using Microsoft.AspNetCore.Authentication.JwtBearer;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.Identity;
using URGuru.Modules.Profiles;
using URGuru.Modules.Catalog;
using URGuru.Modules.Classes;
using URGuru.Modules.LiveSessions;
using URGuru.Modules.LearningResources;
using URGuru.Modules.QuestionBank;
using URGuru.Modules.Assessment;
using URGuru.Modules.Media;
using URGuru.Modules.Commerce;
using URGuru.Modules.Payouts;
using URGuru.Modules.Notifications;
using URGuru.Modules.Safeguarding;
using URGuru.Modules.AuditReporting;
using URGuru.Api.Endpoints;
using URGuru.Api.Infrastructure.Auth;
using URGuru.Api.Infrastructure.Evidence;
using Microsoft.AspNetCore.Identity;
using URGuru.Modules.Identity.Domain.Entities;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment())
{
    // Windows Event Log may require elevated rights on developer machines.
    builder.Logging.ClearProviders();
    builder.Logging.AddConsole();
}

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<IClock, SystemClock>();

var tokenIssuer = new LocalTokenIssuer(builder.Configuration, builder.Environment);
builder.Services.AddSingleton(tokenIssuer);
builder.Services.AddSingleton<ChallengeHasher>();
builder.Services.AddSingleton<MfaService>();
builder.Services.AddSingleton<AdminAuditCoordinator>();
builder.Services.AddSingleton<PrivateEvidenceStore>();
builder.Services.AddScoped<IPasswordHasher<UserAccount>, PasswordHasher<UserAccount>>();
builder.Services.AddScoped<IEmailDelivery, SmtpEmailDelivery>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = tokenIssuer.ValidationParameters;
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userIdText = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? context.Principal?.FindFirstValue("sub");
                var sessionText = context.Principal?.FindFirstValue("sid");
                if (!Guid.TryParse(userIdText, out var userId) ||
                    !Guid.TryParse(sessionText, out var sessionId))
                {
                    context.Fail("Invalid session claims.");
                    return;
                }
                var identity = context.HttpContext.RequestServices.GetRequiredService<IdentityDbContext>();
                var active = await identity.AuthSession.AsNoTracking().AnyAsync(s =>
                    s.SessionId == sessionId && s.UserId == userId && s.RevokedAt == null &&
                    s.ExpiresAt > DateTime.UtcNow);
                var accountActive = await identity.UserAccount.AsNoTracking().AnyAsync(u =>
                    u.UserId == userId && u.AccountStatus == "Active");
                if (!active || !accountActive)
                {
                    context.Fail("Session is no longer active.");
                    return;
                }
                var currentRoles = await IdentityEndpoints.RolesFor(userId, identity, context.HttpContext.RequestAborted);
                if (context.Principal!.FindAll(ClaimTypes.Role).Any(role => !currentRoles.Contains(role.Value)))
                    context.Fail("Role assignment has changed.");
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Student", policy => policy.RequireAuthenticatedUser().RequireRole("Student"));
    options.AddPolicy("Teacher", policy => policy.RequireAuthenticatedUser().RequireRole("Teacher"));
    options.AddPolicy("Admin", policy => policy.RequireAuthenticatedUser().RequireRole("Admin"));
    options.AddPolicy("StudentOrTeacher", policy => policy.RequireAuthenticatedUser().RequireRole("Student", "Teacher"));
});

var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (origins.Length > 0)
{
    builder.Services.AddCors(options => options.AddPolicy("AngularClients", policy =>
        policy.WithOrigins(origins).AllowAnyMethod().AllowAnyHeader()));
}

// Module registration: single API executable, not 14 hosted microservices.
builder.Services.AddIdentityModule();
builder.Services.AddProfilesModule();
builder.Services.AddCatalogModule();
builder.Services.AddClassesModule();
builder.Services.AddLiveSessionsModule();
builder.Services.AddLearningResourcesModule();
builder.Services.AddQuestionBankModule();
builder.Services.AddAssessmentModule();
builder.Services.AddMediaModule();
builder.Services.AddCommerceModule();
builder.Services.AddPayoutsModule();
builder.Services.AddNotificationsModule();
builder.Services.AddSafeguardingModule();
builder.Services.AddAuditReportingModule();

var app = builder.Build();
app.UseExceptionHandler();
app.UseHttpsRedirection();
if (origins.Length > 0) app.UseCors("AngularClients");
app.UseAuthentication();
app.UseAuthorization();

// Process liveness only. Do not treat this as a production-ready provider/DB readiness probe.
app.MapHealthChecks("/health/live");
app.MapTeacherDiscoveryEndpoints();
app.MapStudentProfileEndpoints();
app.MapTeacherSelfEndpoints();
app.MapIdentityEndpoints();
app.MapAdminIdentityReadEndpoints();
app.MapMfaEndpoints();
app.MapAdminIdentityMutationEndpoints();
app.MapLearningPreferencesEndpoints();
app.MapPrivateEvidenceEndpoints();
app.MapTeacherVerificationEndpoints();
app.MapAdminTeacherVerificationEndpoints();
app.MapIdentityCheckEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "UR GURU API v1"));
    app.MapGet("/_dev/modules", (IEnumerable<ModuleInfo> modules) =>
        Results.Ok(modules.OrderBy(m => m.Name)))
        .ExcludeFromDescription();
}

app.Run();

// Allows future WebApplicationFactory-based integration tests.
public partial class Program { }
