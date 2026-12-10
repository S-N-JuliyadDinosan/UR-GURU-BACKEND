using System.Security.Claims;

namespace URGuru.Api.Identity;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").RequireRateLimiting("auth");
        group.MapPost("/register/student", (RegisterStudentRequest request, AuthService service, CancellationToken ct) =>
            service.RegisterStudent(request, ct)).AllowAnonymous();
        group.MapPost("/register/teacher", (RegisterTeacherRequest request, AuthService service, CancellationToken ct) =>
            service.RegisterTeacher(request, ct)).AllowAnonymous();
        group.MapPost("/login", (LoginRequest request, AuthService service, HttpContext httpContext, CancellationToken ct) =>
            service.Login(request, ct, httpContext)).AllowAnonymous();
        group.MapPost("/refresh", (RefreshRequest? request, AuthService service, HttpContext httpContext, CancellationToken ct) =>
            service.Refresh(request, ct, httpContext)).AllowAnonymous();
        group.MapPost("/logout", (ClaimsPrincipal principal, AuthService service, HttpContext httpContext, CancellationToken ct) =>
            service.Logout(principal, ct, httpContext)).RequireAuthorization();
        group.MapPost("/verify-contact", (VerifyEmailRequest request, AuthService service, CancellationToken ct) =>
            service.VerifyEmail(request, ct)).AllowAnonymous();
        group.MapPost("/logout-all", (ClaimsPrincipal principal, AuthService service, HttpContext httpContext, CancellationToken ct) =>
            service.LogoutAll(principal, ct, httpContext)).RequireAuthorization();
        group.MapPost("/change-password", (ClaimsPrincipal principal, ChangePasswordRequest request, AuthService service, CancellationToken ct) =>
            service.ChangePassword(principal, request, ct)).RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });
        group.MapPost("/resend-verification", (EmailRequest request, AuthService service, CancellationToken ct) =>
            service.ResendVerification(request, ct)).AllowAnonymous();
        group.MapPost("/forgot-password", (EmailRequest request, AuthService service, CancellationToken ct) =>
            service.ForgotPassword(request, ct)).AllowAnonymous();
        group.MapPost("/reset-password", (ResetRequest request, AuthService service, CancellationToken ct) =>
            service.ResetPassword(request, ct)).AllowAnonymous();
        group.MapGet("/me", (ClaimsPrincipal principal) => Results.Ok(new
        {
            UserId = principal.FindFirstValue("sub"),
            Roles = principal.FindAll("role").Select(c => c.Value)
        })).RequireAuthorization();
        return app;
    }
}
