using System.Text;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using URGuru.Api.Persistence;
using URGuru.Api.Identity;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Profiles.Domain;
using URGuru.BuildingBlocks.Core;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Assessment;
using URGuru.Modules.AuditReporting;
using URGuru.Modules.Catalog;
using URGuru.Modules.Classes;
using URGuru.Modules.Commerce;
using URGuru.Modules.Identity;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Identity.Infrastructure;
using URGuru.Modules.LearningResources;
using URGuru.Modules.LiveSessions;
using URGuru.Modules.Media;
using URGuru.Modules.Notifications;
using URGuru.Modules.Payouts;
using URGuru.Modules.Profiles;
using URGuru.Modules.QuestionBank;
using URGuru.Modules.Safeguarding;
using URGuru.Modules.Community;

var builder = WebApplication.CreateBuilder(args);

// The Windows Event Log provider can fail requests under non-admin development accounts.
// Console/debug logging keeps local diagnostics available without requiring Event Log access.
if (builder.Environment.IsDevelopment() && OperatingSystem.IsWindows())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddConsole();
    builder.Logging.AddDebug();
}

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<IClock, SystemClock>();

// Persistence registration: single coordinated DbContext for the modular monolith
var connectionString = builder.Configuration.GetConnectionString("SqlServer")
    ?? throw new InvalidOperationException("Connection string 'SqlServer' is required.");

builder.Services.AddDbContext<URGuruDbContext>(options =>
{
    options.UseSqlServer(connectionString, sql =>
    {
        sql.MigrationsAssembly(typeof(URGuruDbContext).Assembly.FullName);
    });
});

// ASP.NET Core Identity with EF Core
builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 8;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;
})
.AddRoles<ApplicationRole>()
.AddEntityFrameworkStores<URGuruDbContext>()
.AddDefaultTokenProviders();

builder.Services.AddScoped<AuthService>();
builder.Services.AddSingleton<IEmailNotificationSender, UnavailableIdentityEmailSender>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
});

// JWT Bearer Authentication & Token Validation
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
builder.Services.Configure<JwtOptions>(jwtSection);
var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddSingleton(jwtOptions);

// In non-development environments, a secure signing key and issuer/audience are mandatory
if (!builder.Environment.IsDevelopment())
{
    if (string.IsNullOrWhiteSpace(jwtOptions.Key) || jwtOptions.Key.Length < 32 || jwtOptions.Key.Contains("DEV_ONLY"))
    {
        throw new InvalidOperationException("A strong, non-development Jwt:Key (minimum 32 characters) must be configured in secrets/environment variables.");
    }
    if (string.IsNullOrWhiteSpace(jwtOptions.Issuer) || string.IsNullOrWhiteSpace(jwtOptions.Audience))
    {
        throw new InvalidOperationException("Jwt:Issuer and Jwt:Audience must be configured for non-development environments.");
    }
}

var signingKey = !string.IsNullOrWhiteSpace(jwtOptions.Key)
    ? Encoding.UTF8.GetBytes(jwtOptions.Key)
    : Encoding.UTF8.GetBytes("DEV_ONLY_INSECURE_SIGNING_KEY_CHANGE_IN_USER_SECRETS_1234567890!");
if (signingKey.Length < 32 || string.IsNullOrWhiteSpace(jwtOptions.Issuer) ||
    string.IsNullOrWhiteSpace(jwtOptions.Audience) || jwtOptions.ExpiryMinutes <= 0 ||
    jwtOptions.RefreshTokenExpiryDays <= 0)
    throw new InvalidOperationException("Valid Jwt issuer, audience, key and token lifetimes are required.");
builder.Services.AddSingleton(new AuthTokenIssuer(jwtOptions, signingKey));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.SaveToken = true;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(signingKey),
            ValidateLifetime = true,
            NameClaimType = "sub",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        // Real-time server-side security validation:
        // Ensures suspended users or revoked/unapproved tokens cannot access APIs using an old unexpired JWT.
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
                var userIdClaim = context.Principal?.FindFirstValue("sub");
                var sessionClaim = context.Principal?.FindFirstValue(AuthTokenIssuer.SessionClaim);
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    context.Fail("Invalid token user identifier.");
                    return;
                }

                var user = await userManager.FindByIdAsync(userId.ToString());
                if (user == null || !user.IsActive || user.SuspendedAtUtc is not null ||
                    !user.EmailConfirmed || await userManager.IsLockedOutAsync(user))
                {
                    context.Fail("User account is inactive or suspended.");
                    return;
                }
                if (context.Principal?.FindFirstValue(AuthTokenIssuer.SecurityStampClaim) !=
                    AuthTokenIssuer.HashSecurityStamp(user.SecurityStamp))
                {
                    context.Fail("Account security state changed.");
                    return;
                }
                var currentRoles = await userManager.GetRolesAsync(user);
                if (context.Principal?.FindAll("role").Any(claim => !currentRoles.Contains(claim.Value)) == true)
                {
                    context.Fail("Account roles changed.");
                    return;
                }
                if (!Guid.TryParse(sessionClaim, out var sessionId))
                {
                    context.Fail("Missing session.");
                    return;
                }
                var db = context.HttpContext.RequestServices.GetRequiredService<URGuruDbContext>();
                var activeSession = await db.UserSessions.AnyAsync(s => s.Id == sessionId &&
                    s.UserId == userId && s.RevokedAtUtc == null && s.ExpiresAtUtc > DateTimeOffset.UtcNow);
                if (!activeSession)
                {
                    context.Fail("Session is inactive.");
                    return;
                }
                if (context.Principal?.FindFirstValue(AuthTokenIssuer.TeacherVerifiedClaim) == "true" &&
                    !await db.TeacherProfiles.AnyAsync(p => p.UserId == userId &&
                        p.VerificationStatus == VerificationStatus.Approved))
                    context.Fail("Teacher verification is no longer active.");
            }
        };
    });

// Authorization Policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthorizationPolicies.StudentOnly, policy =>
        policy.RequireRole(UserRoles.Student));

    options.AddPolicy(AuthorizationPolicies.TeacherOnly, policy =>
        policy.RequireRole(UserRoles.Teacher));

    options.AddPolicy(AuthorizationPolicies.AdminOnly, policy =>
        policy.RequireRole(UserRoles.Admin));

    options.AddPolicy(AuthorizationPolicies.ApprovedTeacher, policy =>
        policy.RequireRole(UserRoles.Teacher).RequireClaim(AuthTokenIssuer.TeacherVerifiedClaim, "true"));

    options.AddPolicy(AuthorizationPolicies.ActiveUser, policy =>
        policy.RequireAuthenticatedUser().RequireClaim(AuthTokenIssuer.ActiveClaim, "true"));
});

var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (origins.Length > 0)
{
    builder.Services.AddCors(options => options.AddPolicy("AngularClients", policy =>
        policy.WithOrigins(origins).AllowAnyMethod().AllowAnyHeader().AllowCredentials()));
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
builder.Services.AddCommunityModule();

var app = builder.Build();
app.UseExceptionHandler();
app.UseHttpsRedirection();
if (origins.Length > 0) app.UseCors("AngularClients");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Process liveness probe.
app.MapHealthChecks("/health/live");
app.MapAuthEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "UR GURU v1"));
    app.MapGet("/_dev/modules", (IEnumerable<ModuleInfo> modules) =>
        Results.Ok(modules.OrderBy(m => m.Name)))
        .ExcludeFromDescription();
}

app.Run();

// Allows WebApplicationFactory-based integration tests.
public partial class Program { }
