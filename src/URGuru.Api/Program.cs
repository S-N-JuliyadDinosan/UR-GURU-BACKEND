using System.Text;
using URGuru.Api.Ai;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using URGuru.Api.Admin;
using URGuru.Api.Persistence;
using URGuru.Api.Identity;
using URGuru.Api.Users;
using URGuru.Api.Profiles;
using URGuru.Api.Curriculum;
using URGuru.Api.Classes;
using URGuru.Api.Discovery;
using URGuru.Api.Demos;
using URGuru.Api.DemoSeeders;
using URGuru.Api.Resources;
using URGuru.Api.Community;
using URGuru.Api.Notifications;
using URGuru.Api.LiveSessions;
using URGuru.Api.Payments;
using URGuru.Api.Xact;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.LiveClasses;
using URGuru.Integrations.ExamMunnodi;
using URGuru.Integrations.ObjectStorage;
using URGuru.Integrations.Payments;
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

if (builder.Environment.IsDevelopment() &&
    string.Equals(Environment.GetEnvironmentVariable("URGURU_DEMO_MODE"), "true", StringComparison.OrdinalIgnoreCase))
{
    builder.Configuration.AddJsonFile("appsettings.Demo.json", optional: true, reloadOnChange: false);
}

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
builder.Services.AddOpenApi(options =>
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
});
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
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<AdminReadService>();
builder.Services.AddSingleton(
    builder.Configuration.GetSection(AdminBootstrapOptions.SectionName).Get<AdminBootstrapOptions>() ?? new AdminBootstrapOptions());
builder.Services.AddScoped<AdminBootstrapService>();
builder.Services.Configure<DemoSeedOptions>(builder.Configuration.GetSection(DemoSeedOptions.SectionName));
builder.Services.AddScoped<AdminDemoSeeder>();
builder.Services.AddScoped<TeacherDemoSeeder>();
builder.Services.AddScoped<StudentDemoSeeder>();
builder.Services.AddScoped<ClassDemoSeeder>();
builder.Services.AddScoped<BatchDemoSeeder>();
builder.Services.AddScoped<PaymentDemoSeeder>();
builder.Services.AddScoped<EnrollmentDemoSeeder>();
builder.Services.AddScoped<RefundDemoSeeder>();
builder.Services.AddScoped<EarningsDemoSeeder>();
builder.Services.AddScoped<PayoutDemoSeeder>();
builder.Services.AddScoped<LiveSessionDemoSeeder>();
builder.Services.AddScoped<AttendanceDemoSeeder>();
builder.Services.AddScoped<ResourceDemoSeeder>();
builder.Services.AddScoped<XactDemoSeeder>();
builder.Services.AddScoped<AssignmentDemoSeeder>();
builder.Services.AddScoped<NotificationDemoSeeder>();
builder.Services.AddScoped<AuditDemoSeeder>();
builder.Services.AddScoped<DemoDataSeeder>();
builder.Services.AddScoped<CommunityService>();
builder.Services.AddScoped<CommunityLiveUpdates>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<URGuru.Api.Support.SupportService>();
builder.Services.AddScoped<XactSourceService>();
builder.Services.AddScoped<XactTeacherService>();
builder.Services.Configure<XactPolicyOptions>(builder.Configuration.GetSection(XactPolicyOptions.SectionName));
builder.Services.AddScoped<XactExamsService>();
builder.Services.Configure<PayHereOptions>(builder.Configuration.GetSection(PayHereOptions.SectionName));
builder.Services.Configure<CommercePolicyOptions>(builder.Configuration.GetSection(CommercePolicyOptions.SectionName));
builder.Services.Configure<PaymentSimulationOptions>(builder.Configuration.GetSection(PaymentSimulationOptions.SectionName));
builder.Services.AddSingleton<IPaymentGateway, PayHerePaymentGateway>();
builder.Services.AddScoped<PaymentService>();
builder.Services.Configure<ExamMunnodiOptions>(builder.Configuration.GetSection(ExamMunnodiOptions.SectionName));
builder.Services.AddHttpClient<IExamMunnodiClient, ExamMunnodiClient>();
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 4096;
    options.MaximumParallelInvocationsPerClient = 1;
    options.EnableDetailedErrors = false;
});
builder.Services.AddScoped<LiveSessionService>();
builder.Services.AddOptions<LiveKitOptions>()
    .BindConfiguration(LiveKitOptions.SectionName)
    .Validate(o =>
        o.TokenTtlMinutes is >= 1 and <= 120 &&
        o.WebhookClockSkewSeconds is >= 0 and <= 300 &&
        o.MaxWebhookBodyBytes is >= 1024 and <= 2097152 &&
        o.JoinBeforeStartMinutes is >= 0 and <= 120 &&
        o.JoinAfterEndMinutes is >= 0 and <= 120 &&
        o.RequestTimeoutSeconds is >= 1 and <= 60,
        "Invalid LiveKit timing or payload limit configuration.")
    .Validate(o => builder.Environment.IsDevelopment() ||
        (!string.IsNullOrWhiteSpace(o.Url) &&
         Uri.TryCreate(o.Url, UriKind.Absolute, out _) &&
         !string.IsNullOrWhiteSpace(o.ApiKey) &&
         !string.IsNullOrWhiteSpace(o.ApiSecret) &&
         o.ApiSecret.Length >= 16),
        "LiveKit:Url, LiveKit:ApiKey, and LiveKit:ApiSecret must be configured outside Development.")
    .ValidateOnStart();
builder.Services.AddHttpClient<ILiveVideoProvider, LiveKitProvider>();
builder.Services.AddOptions<DemoOptions>().BindConfiguration(DemoOptions.SectionName)
    .Validate(o => o.MaxFileSizeBytes is >= 1024 and <= 1073741824 &&
        o.UploadExpiryMinutes is >= 1 and <= 120 && o.PlaybackExpirySeconds is >= 1 and <= 300 &&
        o.AllowedContentTypes.Length > 0, "Invalid demo video settings.").ValidateOnStart();

var storageSection = builder.Configuration.GetSection(PrivateStorageOptions.SectionName);
builder.Services.Configure<PrivateStorageOptions>(storageSection);
var storageOptions = storageSection.Get<PrivateStorageOptions>() ?? new PrivateStorageOptions();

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
        return new DevelopmentEmailSender(builder.Environment);
    }
    logger.LogInformation("Identity email transport resolved: SmtpIdentityEmailSender. Enabled: {Enabled}",
        settings.Value.Enabled);
    return new SmtpIdentityEmailSender(settings);
});
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection("Gemini"));
builder.Services.AddHttpClient<GeminiChatService>(client => client.Timeout = TimeSpan.FromSeconds(45));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("ai-chat", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 6, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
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
    options.AddPolicy(CommunityEndpoints.PostCreateRateLimitPolicy, context =>
    {
        var partitionKey = context.User.FindFirstValue("sub")
            ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 2, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        });
    });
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
            OnMessageReceived = context =>
            {
                // Browser WebSocket/SSE transports cannot set the Authorization header.
                // Accept query tokens only for the forum hub, never for REST endpoints.
                if (context.Request.Path.StartsWithSegments(CommunityHub.Route) &&
                    context.Request.Query.TryGetValue("access_token", out var token))
                    context.Token = token;
                return Task.CompletedTask;
            },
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

    options.AddPolicy(AuthorizationPolicies.AdminOrHr, policy =>
        policy.RequireRole(UserRoles.Admin, UserRoles.Hr));

    options.AddPolicy(AuthorizationPolicies.ApprovedTeacher, policy =>
        policy.RequireRole(UserRoles.Teacher).RequireClaim(AuthTokenIssuer.TeacherVerifiedClaim, "true"));

    options.AddPolicy(AuthorizationPolicies.ActiveUser, policy =>
        policy.RequireAuthenticatedUser().RequireClaim(AuthTokenIssuer.ActiveClaim, "true"));

    options.AddPolicy(CommunityEndpoints.StudentOrTeacherPolicy, policy =>
        policy.RequireRole(UserRoles.Student, UserRoles.Teacher));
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
app.MapAiChatEndpoints();
app.MapUserEndpoints();
app.MapStudentProfileEndpoints();
app.MapCurriculumEndpoints();
app.MapTeacherProfileEndpoints();
app.MapClassEndpoints();
app.MapDiscoveryEndpoints();
app.MapDemoEndpoints();
app.MapResourceEndpoints();
app.MapCatalogResourceEndpoints();
app.MapCommunityEndpoints();
app.MapNotificationEndpoints();
URGuru.Api.Support.SupportEndpoints.MapSupportEndpoints(app);
app.MapXactSourceEndpoints();
app.MapXactTeacherEndpoints();
app.MapXactExamsEndpoints();
app.MapHub<CommunityHub>(CommunityHub.Route, options =>
    options.CloseOnAuthenticationExpiration = true);
app.MapLiveSessionEndpoints();
app.MapPaymentEndpoints();
app.MapAdminEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "UR GURU v1"));
    app.MapGet("/_dev/modules", (IEnumerable<ModuleInfo> modules) =>
        Results.Ok(modules.OrderBy(m => m.Name)))
        .ExcludeFromDescription();
}

if (AdminCliRunner.IsAdminCommand(args))
{
    Environment.ExitCode = await AdminCliRunner.RunAsync(app.Services, args);
    return;
}

if (DemoSeedCli.IsDemoSeedCommand(args))
{
    Environment.ExitCode = await DemoSeedCli.RunAsync(app.Services, args);
    return;
}

using (var bootstrapScope = app.Services.CreateScope())
{
    var bootstrap = bootstrapScope.ServiceProvider.GetRequiredService<AdminBootstrapService>();
    await bootstrap.EnsureInitialAdminOnStartupAsync();
}

app.Run();
// Allows WebApplicationFactory-based integration tests.
public partial class Program { }
