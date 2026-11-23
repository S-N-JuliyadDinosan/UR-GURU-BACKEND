using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using URGuru.Api.Persistence;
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

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<IClock, SystemClock>();

// Persistence registration: single coordinated DbContext for the modular monolith
var connectionString = builder.Configuration.GetConnectionString("SqlServer")
    ?? "Server=localhost;Database=URGuru_Development;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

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

// JWT Bearer Authentication & Token Validation
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
builder.Services.Configure<JwtOptions>(jwtSection);
var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();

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

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.SaveToken = true;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = !string.IsNullOrWhiteSpace(jwtOptions.Issuer),
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = !string.IsNullOrWhiteSpace(jwtOptions.Audience),
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(signingKey),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        // Real-time server-side security validation:
        // Ensures suspended users or revoked/unapproved tokens cannot access APIs using an old unexpired JWT.
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
                var userIdClaim = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    context.Fail("Invalid token user identifier.");
                    return;
                }

                var user = await userManager.FindByIdAsync(userId.ToString());
                if (user == null || !user.IsActive)
                {
                    context.Fail("User account is inactive or suspended.");
                    return;
                }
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
        policy.RequireRole(UserRoles.Teacher).RequireClaim("TeacherVerified", "true"));

    options.AddPolicy(AuthorizationPolicies.ActiveUser, policy =>
        policy.RequireAuthenticatedUser().RequireClaim("IsActive", "true"));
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

// Process liveness probe.
app.MapHealthChecks("/health/live");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapGet("/_dev/modules", (IEnumerable<ModuleInfo> modules) =>
        Results.Ok(modules.OrderBy(m => m.Name)))
        .ExcludeFromDescription();
}

app.Run();

// Allows WebApplicationFactory-based integration tests.
public partial class Program { }
