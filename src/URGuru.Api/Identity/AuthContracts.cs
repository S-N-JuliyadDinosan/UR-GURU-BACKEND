namespace URGuru.Api.Identity;
public sealed record RegisterStudentRequest(string Email, string Password, string FullName,
    int Grade, string Medium, Guid StreamId, string? School, string? District);

public sealed record RegisterTeacherRequest
{
    public string Email { get; init; }
    public string Password { get; init; }
    public string FullName { get; init; }
    public string NicNumber { get; init; }
    public string? Headline { get; init; }
    public DateOnly DateOfBirth { get; init; }
    public string ContactNumber { get; init; }
    public string DistrictCity { get; init; }

    [System.Text.Json.Serialization.JsonConstructor]
    public RegisterTeacherRequest(string email, string password, string fullName, string nicNumber,
        string? headline, DateOnly dateOfBirth, string contactNumber, string districtCity)
    {
        Email = email; Password = password; FullName = fullName; NicNumber = nicNumber;
        Headline = headline; DateOfBirth = dateOfBirth; ContactNumber = contactNumber;
        DistrictCity = districtCity;
    }

    // Compatibility for existing in-process callers; HTTP JSON must supply all stage-one fields.
    public RegisterTeacherRequest(string email, string password, string fullName, string nicNumber, string? headline)
        : this(email, password, fullName, nicNumber, headline, new DateOnly(1990, 5, 3), "0712345678", "Colombo") { }
}

public sealed record TeacherRegistrationResponse(string NicCheckStatus, string? Warning, bool EmailConfirmed = false);

public sealed record LoginRequest(string Email, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record RefreshRequest(string? RefreshToken = null);
public sealed record ResetRequest(string Email, string Token, string NewPassword);
public sealed record EmailRequest(string Email);
public sealed record VerifyEmailRequest(string Email, string Code);
public sealed record ResendVerificationResponse(bool Success, int CooldownSeconds, int ExpiresIn);
public sealed record TokenResponse(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAtUtc);
