namespace URGuru.Api.Identity;
public sealed record RegisterStudentRequest(string Email, string Password, string FullName,
    int Grade, string Medium, Guid StreamId, string? School, string? District);

public sealed record RegisterTeacherRequest(string Email, string Password, string FullName,
    string NicNumber, string? Headline);

public sealed record LoginRequest(string Email, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record RefreshRequest(string RefreshToken);
public sealed record ResetRequest(string Email, string Token, string NewPassword);
public sealed record EmailRequest(string Email);
public sealed record VerifyEmailRequest(string Email, string Token);
public sealed record TokenResponse(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAtUtc);
