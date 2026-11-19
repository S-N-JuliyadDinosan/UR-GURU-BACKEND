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

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<IClock, SystemClock>();

// External OIDC/JWT authority and audience are selected by the team; never ship a demo signing key.
var authority = builder.Configuration["Authentication:Authority"];
var audience = builder.Configuration["Authentication:Audience"];
if (!builder.Environment.IsDevelopment() &&
    (string.IsNullOrWhiteSpace(authority) || string.IsNullOrWhiteSpace(audience)))
{
    throw new InvalidOperationException("Configure a trusted Authentication:Authority and Audience before non-development startup.");
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        if (!string.IsNullOrWhiteSpace(authority)) options.Authority = authority;
        if (!string.IsNullOrWhiteSpace(audience)) options.Audience = audience;
        options.RequireHttpsMetadata = true;
    });
builder.Services.AddAuthorization();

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

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapGet("/_dev/modules", (IEnumerable<ModuleInfo> modules) =>
        Results.Ok(modules.OrderBy(m => m.Name)))
        .ExcludeFromDescription();
}

app.Run();

// Allows future WebApplicationFactory-based integration tests.
public partial class Program { }
