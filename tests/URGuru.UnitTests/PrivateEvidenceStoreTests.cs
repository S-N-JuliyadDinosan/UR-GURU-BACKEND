using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using URGuru.Api.Infrastructure.Evidence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class PrivateEvidenceStoreTests
{
    [Fact]
    public async Task TicketLimitsOwnerPurposeAndFileIsEncryptedAtRest()
    {
        var root = Path.Combine(Path.GetTempPath(), "urguru-evidence-test-" + Guid.NewGuid().ToString("N"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["PrivateEvidence:Root"] = root }).Build();
        var store = new PrivateEvidenceStore(configuration, new EphemeralDataProtectionProvider());
        var owner = Guid.NewGuid();
        var ticket = store.Authorize(owner, "TeacherVerification");
        try
        {
            using var content = new MemoryStream(Encoding.UTF8.GetBytes("private test PDF content"));
            Assert.False(await store.StoreAsync(ticket.UploadId, Guid.NewGuid(), "TeacherVerification",
                ticket.UploadTicket, "application/pdf", content, CancellationToken.None));
            content.Position = 0;
            Assert.True(await store.StoreAsync(ticket.UploadId, owner, "TeacherVerification",
                ticket.UploadTicket, "application/pdf", content, CancellationToken.None));
            Assert.True(await store.OwnsAsync(ticket.UploadId, owner, "TeacherVerification", CancellationToken.None));
            Assert.False(await store.OwnsAsync(ticket.UploadId, owner, "IdentityCheck", CancellationToken.None));
            var file = Path.Combine(root, ticket.UploadId.ToString("N") + ".evidence");
            Assert.DoesNotContain("private test PDF content", Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file)));
            Assert.Equal("private test PDF content", Encoding.UTF8.GetString(Convert.FromBase64String(
                (await store.ReadAsync(ticket.UploadId, CancellationToken.None))!.DataBase64)));
        }
        finally
        {
            var file = Path.Combine(root, ticket.UploadId.ToString("N") + ".evidence");
            if (File.Exists(file)) File.Delete(file);
            if (Directory.Exists(root)) Directory.Delete(root);
        }
    }
}
