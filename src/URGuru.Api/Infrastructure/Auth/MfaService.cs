using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Identity.Infrastructure.Persistence;

namespace URGuru.Api.Infrastructure.Auth;

public sealed class MfaService(IDataProtectionProvider protection)
{
    private readonly IDataProtector _protector = protection.CreateProtector("URGuru.Identity.MfaSecret.v1");

    public string NewSecret() => Base32Encode(RandomNumberGenerator.GetBytes(20));
    public string Protect(string secret) => _protector.Protect(secret);

    public async Task<bool> VerifyAsync(Guid userId, string? code, IdentityDbContext identity,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var credential = await identity.MfaCredential.SingleOrDefaultAsync(m =>
            m.UserId == userId && m.EnabledAt != null, cancellationToken);
        if (credential is null) return false;
        if (TryVerify(credential.ProtectedSecret, code, out _)) return true;
        var hash = AuthSecurity.Sha256(code.Trim().ToUpperInvariant());
        var recovery = await identity.MfaRecoveryCode.SingleOrDefaultAsync(r =>
            r.UserId == userId && r.CodeHash == hash && r.UsedAt == null, cancellationToken);
        if (recovery is null) return false;
        recovery.UsedAt = DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        return true;
    }

    public bool TryVerify(string protectedSecret, string? code, out long timeStep)
    {
        timeStep = 0;
        if (code is null || code.Length != 6 || !code.All(char.IsAsciiDigit)) return false;
        byte[] secret;
        try { secret = Base32Decode(_protector.Unprotect(protectedSecret)); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return false; }
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        for (var offset = -1; offset <= 1; offset++)
        {
            var candidate = now + offset;
            var expected = GenerateCode(secret, candidate);
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(code), Encoding.ASCII.GetBytes(expected)))
            {
                timeStep = candidate;
                return true;
            }
        }
        return false;
    }

    public static string[] NewRecoveryCodes() =>
        Enumerable.Range(0, 10).Select(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(8))).ToArray();

    private static string GenerateCode(byte[] secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var hash = HMACSHA1.HashData(secret, counter);
        var offset = hash[^1] & 0x0f;
        var value = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) |
            (hash[offset + 2] << 8) | hash[offset + 3];
        return (value % 1_000_000).ToString("D6");
    }

    private static string Base32Encode(byte[] bytes)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var output = new StringBuilder();
        var buffer = 0;
        var bits = 0;
        foreach (var value in bytes)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                output.Append(alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) output.Append(alphabet[(buffer << (5 - bits)) & 31]);
        return output.ToString();
    }

    private static byte[] Base32Decode(string value)
    {
        var bytes = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var character in value.TrimEnd('=').ToUpperInvariant())
        {
            var digit = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(character);
            if (digit < 0) throw new FormatException("Invalid Base32 secret.");
            buffer = (buffer << 5) | digit;
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }
        return bytes.ToArray();
    }
}
