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
        group.MapPost("/login", (LoginRequest request, AuthService service, CancellationToken ct) =>
            service.Login(request, ct)).AllowAnonymous();
        group.MapPost("/refresh", (RefreshRequest request, AuthService service, CancellationToken ct) =>
            service.Refresh(request, ct)).AllowAnonymous();
        group.MapPost("/logout", (ClaimsPrincipal principal, AuthService service, CancellationToken ct) =>
            service.Logout(principal, ct)).RequireAuthorization();
        group.MapPost("/verify-contact", (VerifyEmailRequest request, AuthService service) =>
            service.VerifyEmail(request)).AllowAnonymous();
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
