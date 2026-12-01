using System.Text;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using URGuru.Api.Persistence;
using URGuru.Api.Identity;
using URGuru.Api.Users;
using URGuru.Api.Profiles;
using URGuru.Api.Curriculum;
using URGuru.Api.Classes;
using URGuru.Api.Discovery;
using URGuru.Api.Demos;
using URGuru.Api.Admin;
using URGuru.Api.Common;
using URGuru.Api.Community;
using URGuru.Api.LiveSessions;
using URGuru.Api.Materials;
using URGuru.Api.Notifications;
using URGuru.Api.Payments;
using URGuru.Api.Support;
using URGuru.Api.Xact;
using URGuru.Integrations.ExamMunnodi;
using URGuru.Integrations.Sandbox;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.ObjectStorage;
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
// Malformed JSON is a client error, including in Development with exception handling enabled.
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(options =>
    options.ThrowOnBadRequest = false);
// "v1" documents every route (used by tests and tooling). "admin-mvp13" is the only document shown in Swagger UI:
// the MVP-13 admin APIs from the tracker plus login, so a token can be obtained to try them.
string[] adminMvp13Routes =
[
    "POST api/v1/auth/login",
    "GET api/v1/admin/teachers/pending",
    "GET api/v1/admin/teachers/{teacherId}/verification",
    "POST api/v1/admin/teachers/{teacherId}/decision",
    "PATCH api/v1/admin/teachers/{teacherId}/publication",
    "PATCH api/v1/admin/classes/{classId}/publication",
    "GET api/v1/admin/demos/pending",
    "POST api/v1/admin/demos/{demoId}/decision",
    "PATCH api/v1/admin/batches/{batchId}/capacity",
    "POST api/v1/admin/refunds/{refundId}/decision",
    "POST api/v1/admin/refunds/{refundId}/record-completion",
    "POST api/v1/admin/payouts",
    "PATCH api/v1/admin/users/{userId}/status"
];
builder.Services.AddOpenApi(ConfigureOpenApi);
builder.Services.AddOpenApi("admin-mvp13", options =>
{
    ConfigureOpenApi(options);
    options.ShouldInclude = description =>
    {
        var path = System.Text.RegularExpressions.Regex.Replace(description.RelativePath ?? "", @"\{(\w+)(:[^}]*)?\}", "{$1}");
        return adminMvp13Routes.Contains($"{description.HttpMethod} {path.TrimEnd('/')}", StringComparer.OrdinalIgnoreCase);
    };
});

static void ConfigureOpenApi(Microsoft.AspNetCore.OpenApi.OpenApiOptions options)
{
    options.AddDocumentTransformer((document, context, cancellationToken) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Enter your JWT Bearer token to authorize requests."
        };
        return Task.CompletedTask;
    });

    options.AddOperationTransformer((operation, context, cancellationToken) =>
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var hasAuthorize = metadata.OfType<IAuthorizeData>().Any();
        var allowAnonymous = metadata.OfType<IAllowAnonymous>().Any();

        if (hasAuthorize && !allowAnonymous)
        {
            operation.Security ??= new List<OpenApiSecurityRequirement>();
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
            });
        }
        return Task.CompletedTask;
    });
}
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<IClock, SystemClock>();

// Persistence registration: single coordinated DbContext for the modular monolith
// Development-only escape hatch for machines without SQL Server: Database:UseInMemory=true.
// Data is lost on restart; never enabled outside Development.
var useInMemoryDatabase = builder.Environment.IsDevelopment() &&
    builder.Configuration.GetValue<bool>("Database:UseInMemory");
// Database:Provider=MySql uses a MySQL / MariaDB server (e.g. XAMPP) with ConnectionStrings:MySql; default is SQL Server.
var useMySql = !useInMemoryDatabase &&
    string.Equals(builder.Configuration["Database:Provider"], "MySql", StringComparison.OrdinalIgnoreCase);
if (useMySql)
{
    var mySqlConnection = builder.Configuration.GetConnectionString("MySql") is { Length: > 0 } cs
        ? cs : throw new InvalidOperationException("Connection string 'MySql' is required when Database:Provider=MySql.");
    builder.Services.AddDbContext<URGuruDbContext, MySqlURGuruDbContext>(options => options.UseURGuruMySql(mySqlConnection));
}
else if (useInMemoryDatabase)
{
    // Saved to a JSON file after each change and reloaded on start, so dev/test data survives restarts.
    var snapshotPath = builder.Configuration["Database:SnapshotPath"] is { Length: > 0 } configured
        ? configured : Path.Combine(builder.Environment.ContentRootPath, "artifacts", "dev-database.json");
    builder.Services.AddSingleton(sp => new DevelopmentSnapshot(sp, sp.GetRequiredService<ILogger<DevelopmentSnapshot>>(), snapshotPath));
    builder.Services.AddSingleton<DevelopmentSnapshotInterceptor>();
    builder.Services.AddDbContext<URGuruDbContext>((sp, options) => options.UseInMemoryDatabase("urguru-dev")
        .AddInterceptors(sp.GetRequiredService<DevelopmentSnapshotInterceptor>()));
}
else
{
    var connectionString = builder.Configuration.GetConnectionString("SqlServer")
        ?? throw new InvalidOperationException("Connection string 'SqlServer' is required.");

    builder.Services.AddDbContext<URGuruDbContext>(options =>
    {
        options.UseSqlServer(connectionString, sql =>
        {
            sql.MigrationsAssembly(typeof(URGuruDbContext).Assembly.FullName);
        });
    });
}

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
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<StudentProfileService>();
builder.Services.AddScoped<CurriculumService>();
builder.Services.AddScoped<TeacherProfileService>();
builder.Services.AddScoped<DiscoveryService>();
builder.Services.AddScoped<TeacherIdentityDocumentService>();
builder.Services.AddScoped<TeacherApplicationService>();
builder.Services.AddScoped<TeacherPrecheckService>();
builder.Services.AddScoped<TeacherInterviewService>();
builder.Services.AddScoped<TeacherFinalReviewService>();
builder.Services.AddScoped<ClassService>();
builder.Services.AddScoped<BatchLifecycleService>();
builder.Services.AddOptions<BackgroundJobOptions>().BindConfiguration(BackgroundJobOptions.SectionName);
builder.Services.AddScoped<BackgroundJobs>();
if (builder.Configuration.GetValue("BackgroundJobs:Enabled", true))
    builder.Services.AddHostedService<BackgroundJobsHostedService>();
if (builder.Configuration.GetValue("BatchLifecycle:SweepEnabled", true))
    builder.Services.AddHostedService<BatchLifecycleHostedService>();
builder.Services.AddOptions<DemoOptions>().BindConfiguration(DemoOptions.SectionName)
    .Validate(o => o.MaxFileSizeBytes is >= 1024 and <= 1073741824 &&
        o.UploadExpiryMinutes is >= 1 and <= 120 && o.PlaybackExpirySeconds is >= 1 and <= 300 &&
        o.AllowedContentTypes.Length > 0, "Invalid demo video settings.").ValidateOnStart();

var storageSection = builder.Configuration.GetSection(PrivateStorageOptions.SectionName);
builder.Services.Configure<PrivateStorageOptions>(storageSection);
var storageOptions = storageSection.Get<PrivateStorageOptions>() ?? new PrivateStorageOptions();

// MVP feature options and provider ports (Live, Payments, XACT). Vendors are not procured yet (ADR-002):
// Development binds signed sandboxes; other environments fail closed with 503 until a real adapter is configured.
builder.Services.AddOptions<CheckoutOptions>().BindConfiguration(CheckoutOptions.SectionName);
builder.Services.AddOptions<MaterialOptions>().BindConfiguration(MaterialOptions.SectionName);
builder.Services.AddOptions<SandboxProviderOptions>().BindConfiguration(SandboxProviderOptions.SectionName);
builder.Services.AddOptions<ExamMunnodiOptions>().BindConfiguration(ExamMunnodiOptions.SectionName);
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<IPaymentGateway, SandboxPaymentGateway>();
    builder.Services.AddSingleton<ILiveVideoProvider, SandboxLiveVideoProvider>();
}
else
{
    builder.Services.AddSingleton<IPaymentGateway, UnavailablePaymentGateway>();
    builder.Services.AddSingleton<ILiveVideoProvider, UnavailableLiveVideoProvider>();
}
var examMunnodiBaseUrl = builder.Configuration[$"{ExamMunnodiOptions.SectionName}:BaseUrl"];
if (!string.IsNullOrWhiteSpace(examMunnodiBaseUrl))
{
    builder.Services.AddHttpClient<IXactQuestionSource, ExamMunnodiQuestionSource>((sp, client) =>
    {
        var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ExamMunnodiOptions>>().Value;
        client.BaseAddress = new Uri(o.BaseUrl);
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(o.TimeoutSeconds, 1, 60));
        if (!string.IsNullOrWhiteSpace(o.ApiKey)) client.DefaultRequestHeaders.Add("X-Api-Key", o.ApiKey);
    });
}
else if (builder.Environment.IsDevelopment())
    builder.Services.AddSingleton<IXactQuestionSource, SandboxXactQuestionSource>();
else
    builder.Services.AddSingleton<IXactQuestionSource, UnavailableXactQuestionSource>();

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<IPrivateStorageProvider, LocalPrivateStorageProvider>();
}
else
{
    // Do not silently fall back to local storage in Production.
    // Cloud storage must be explicitly configured in non-Development environments.
    builder.Services.AddSingleton<IPrivateStorageProvider, UnavailablePrivateStorageProvider>();
}
builder.Services.AddOptions<IdentityEmailOptions>()
    .BindConfiguration("IdentityEmail")
    .Validate(o => o.UseDevelopmentMailbox || !o.Enabled || (!string.IsNullOrWhiteSpace(o.Host) &&
        o.Port is > 0 and <= 65535 && o.TimeoutSeconds is > 0 and <= 120 &&
        System.Net.Mail.MailAddress.TryCreate(o.FromAddress, out _) &&
        (string.IsNullOrWhiteSpace(o.Username) == string.IsNullOrWhiteSpace(o.Password))),
        "Enabled identity email requires a host, valid port/from address/timeout and paired credentials.")
    .Validate(o => o.UseDevelopmentMailbox || !o.Enabled || o.EnableSsl ||
        (builder.Environment.IsDevelopment() &&
         (o.Host == "localhost" || o.Host == "127.0.0.1" || o.Host == "::1")),
        "SMTP requires STARTTLS except for a loopback development mail server.")
    .Validate(o => !o.UseDevelopmentMailbox || builder.Environment.IsDevelopment(),
        "The mock mailbox may only be enabled in Development.")
    .Validate(o => o.UseDevelopmentMailbox || !o.Enabled || o.FromAddress != "noreply@your-verified-domain.com",
        "Replace the placeholder sender with a Resend-verified sender before enabling SMTP.")
    .ValidateOnStart();
builder.Services.AddSingleton<IEmailNotificationSender>(services =>
{
    var settings = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityEmailOptions>>();
    var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("IdentityEmail");
    if (settings.Value.UseDevelopmentMailbox && builder.Environment.IsDevelopment())
    {
        logger.LogInformation("Identity email transport resolved: DevelopmentEmailSender. Mailbox: {Mailbox}",
            Path.Combine(builder.Environment.ContentRootPath, "artifacts", "identity-email"));
        return new DevelopmentEmailSender(builder.Environment, settings.Value.PasswordLinkBaseUrl);
    }
    logger.LogInformation("Identity email transport resolved: SmtpIdentityEmailSender. Enabled: {Enabled}",
        settings.Value.Enabled);
    return new SmtpIdentityEmailSender(settings);
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
    options.AddPolicy("public-read", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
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
builder.Services.AddSingleton(TimeProvider.System);

var otpSection = builder.Configuration.GetSection(OtpOptions.SectionName);
builder.Services.Configure<OtpOptions>(otpSection);
var otpOptions = otpSection.Get<OtpOptions>() ?? new OtpOptions();
if (!builder.Environment.IsDevelopment())
{
    if (string.IsNullOrWhiteSpace(otpOptions.Secret) || otpOptions.Secret.Length < 32 || otpOptions.Secret.Contains("DEV_ONLY"))
    {
        throw new InvalidOperationException("A strong, non-development Otp:Secret (minimum 32 characters) must be configured in secrets/environment variables.");
    }
}
if (string.IsNullOrWhiteSpace(otpOptions.Secret) || otpOptions.Secret.Length < 32 ||
    otpOptions.Secret == jwtOptions.Key || otpOptions.ExpiryMinutes <= 0 ||
    otpOptions.MaxFailedAttempts <= 0 || otpOptions.ResendCooldownSeconds < 0 || otpOptions.MaxSendsPerHour <= 0)
{
    throw new InvalidOperationException("Valid Otp:Secret (distinct from Jwt:Key, minimum 32 characters) and positive OTP policy limits are required.");
}
builder.Services.AddSingleton(otpOptions);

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
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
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
                    s.UserId == userId && s.RevokedAtUtc == null && s.ExpiresAtUtc > DateTimeOffset.UtcNow &&
                    s.SecurityStampHash == AuthTokenIssuer.HashSecurityStamp(user.SecurityStamp));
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

    options.AddPolicy(AuthorizationPolicies.HrOnly, policy =>
        policy.RequireRole(UserRoles.Hr));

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

if (useMySql)
{
    await MySqlDbContextOptionsExtensions.EnsureUtf8DatabaseAsync(app.Configuration.GetConnectionString("MySql")!);
    using (var scope = app.Services.CreateScope())
        await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Database.MigrateAsync();
    app.Logger.LogInformation("MySQL database is up to date.");
    if (app.Environment.IsDevelopment())
    {
        // First run on an empty database: bring over the old in-memory dev data if its JSON file exists,
        // otherwise create the sample accounts. Later runs keep whatever is in MySQL.
        using var scope = app.Services.CreateScope();
        if (!await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Users.AnyAsync())
        {
            var jsonPath = builder.Configuration["Database:SnapshotPath"] is { Length: > 0 } configured
                ? configured : Path.Combine(app.Environment.ContentRootPath, "artifacts", "dev-database.json");
            var import = new DevelopmentSnapshot(app.Services, app.Services.GetRequiredService<ILogger<DevelopmentSnapshot>>(), jsonPath);
            if (!await import.LoadAsync()) await DevelopmentSeed.RunAsync(app.Services, app.Logger);
        }
        await DevelopmentSeed.EnsureReferenceDataAsync(app.Services, app.Logger);
        if (app.Configuration.GetValue("Database:SeedDemoData", true))
            await DemoDataSeed.RunAsync(app.Services, app.Logger); // once; skipped when already present
    }
}
else if (useInMemoryDatabase)
{
    var snapshot = app.Services.GetRequiredService<DevelopmentSnapshot>();
    // Restore previous test data; only seed sample data when there is no saved file yet.
    if (!await snapshot.LoadAsync()) await DevelopmentSeed.RunAsync(app.Services, app.Logger);
    await DevelopmentSeed.EnsureReferenceDataAsync(app.Services, app.Logger);
    await snapshot.SaveAsync();
    app.Lifetime.ApplicationStopping.Register(() => snapshot.SaveAsync().GetAwaiter().GetResult());
    app.Logger.LogWarning("Development data is saved to {Path}. Delete this file to reset to fresh sample data.", snapshot.FilePath);
}
app.UseExceptionHandler();
app.UseHttpsRedirection();
if (origins.Length > 0) app.UseCors("AngularClients");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Process liveness probe.
app.MapHealthChecks("/health/live");
app.MapAuthEndpoints();
app.MapUserEndpoints();
app.MapStudentProfileEndpoints();
app.MapCurriculumEndpoints();
app.MapTeacherProfileEndpoints();
app.MapClassEndpoints();
app.MapDiscoveryEndpoints();
app.MapDemoEndpoints();
app.MapLiveSessionEndpoints();
app.MapPaymentEndpoints();
app.MapAdminFinanceEndpoints();
app.MapMaterialEndpoints();
app.MapXactCatalogEndpoints();
app.MapXactExamEndpoints();
app.MapXactTeacherEndpoints();
app.MapNotificationEndpoints();
app.MapSupportEndpoints();
app.MapCommunityEndpoints();
app.MapAdminEndpoints();
app.MapAdminStudentEndpoints();
app.MapAdminTutorEndpoints();
app.MapAdminClassEndpoints();
app.MapAdminCatalogEndpoints();
app.MapBatchLifecycleEndpoints();
app.MapBackgroundJobEndpoints();
app.MapAdminOperationsEndpoints();
app.MapAdminCommunicationEndpoints();
app.MapGuardianEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/admin-mvp13.json", "UR GURU · Admin MVP-13"));
    app.MapGet("/_dev/modules", (IEnumerable<ModuleInfo> modules) =>
        Results.Ok(modules.OrderBy(m => m.Name)))
        .ExcludeFromDescription();
}

app.Run();

// Allows WebApplicationFactory-based integration tests.
public partial class Program { }
