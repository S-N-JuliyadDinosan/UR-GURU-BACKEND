using System.Security.Cryptography;
using System.Text;

namespace URGuru.Api.Infrastructure.Auth;

public sealed class ChallengeHasher
{
    private readonly byte[] _key;

    public ChallengeHasher(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration["Authentication:ChallengeKey"];
        if (string.IsNullOrEmpty(configured))
        {
            if (!environment.IsDevelopment())
                throw new InvalidOperationException("Authentication:ChallengeKey must be configured outside development.");
            _key = RandomNumberGenerator.GetBytes(32);
        }
        else
        {
            _key = Encoding.UTF8.GetBytes(configured);
            if (_key.Length < 32) throw new InvalidOperationException("Authentication:ChallengeKey must be at least 32 bytes.");
        }
    }

    public string Hash(Guid challengeId, string code) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(challengeId.ToString("N") + ":" + code)));

    public bool Verify(Guid challengeId, string code, string expectedHex)
    {
        if (expectedHex.Length != 64) return false;
        return CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(Hash(challengeId, code)), Convert.FromHexString(expectedHex));
    }
}
