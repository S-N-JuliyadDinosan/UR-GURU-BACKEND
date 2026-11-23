namespace URGuru.Api.Identity;

using URGuru.Integrations.Abstractions;

public sealed record RegisterStudentRequest(string Email, string Password, string FullName,
    int Grade, string Medium, Guid StreamId, string? School, string? District);

public sealed record RegisterTeacherRequest(string Email, string Password, string FullName,
    string NicNumber, string? Headline);

public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record ResetRequest(string Email, string Token, string NewPassword);
public sealed record EmailRequest(string Email);
public sealed record VerifyEmailRequest(string Email, string Token);
public sealed record TokenResponse(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAtUtc);

public sealed class UnavailableIdentityEmailSender : IEmailNotificationSender
{
    public bool IsAvailable => false;
    public Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Identity email delivery is not configured.");
    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Identity email delivery is not configured.");
}
