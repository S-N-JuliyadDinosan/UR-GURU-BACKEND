using System.Security.Cryptography;
using System.Text;

namespace URGuru.Api.Infrastructure.Auth;

public static class AuthSecurity
{
    public static string NewRefreshToken(Guid sessionId) =>
        sessionId.ToString("N") + "." + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Sha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static bool MatchesHash(string value, string expectedHex)
    {
        if (expectedHex.Length != 64 || !expectedHex.All(Uri.IsHexDigit))
            return false;
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        var expected = Convert.FromHexString(expectedHex);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
