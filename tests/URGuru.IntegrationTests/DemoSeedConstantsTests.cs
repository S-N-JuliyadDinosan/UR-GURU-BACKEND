using URGuru.Api.DemoSeeders;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class DemoSeedConstantsTests
{
    [Fact]
    public void GuidFor_returns_deterministic_non_empty_rfc4122_guids()
    {
        var first = DemoSeedConstants.GuidFor("teacher:test@example.com");
        var second = DemoSeedConstants.GuidFor("teacher:test@example.com");
        var different = DemoSeedConstants.GuidFor("student:test@example.com");

        Assert.NotEqual(Guid.Empty, first);
        Assert.Equal(first, second);
        Assert.NotEqual(first, different);
    }

    [Fact]
    public void CreateMinimalValidPdfBytes_starts_with_pdf_signature()
    {
        var bytes = DemoSeedConstants.CreateMinimalValidPdfBytes("Biology Notes", "Unit 1 summary");
        Assert.True(bytes.Length > 20);
        Assert.Equal((byte)'%', bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal((byte)'D', bytes[2]);
        Assert.Equal((byte)'F', bytes[3]);
        Assert.Equal((byte)'-', bytes[4]);
    }

    [Fact]
    public void CreateMinimalValidMp4Bytes_contains_ftyp_box_header()
    {
        var bytes = DemoSeedConstants.CreateMinimalValidMp4Bytes("Cell Biology Demo");
        Assert.True(bytes.Length >= 24);
        Assert.Equal((byte)'f', bytes[4]);
        Assert.Equal((byte)'t', bytes[5]);
        Assert.Equal((byte)'y', bytes[6]);
        Assert.Equal((byte)'p', bytes[7]);
    }

    [Fact]
    public void DemoSeedOptions_defaults_to_safe_development_settings()
    {
        var options = new DemoSeedOptions();
        Assert.True(options.Enabled);
        Assert.False(options.AllowExternalServices);
        Assert.Equal("URGuru_Demo", options.DemoDatabaseName);
        Assert.Contains("URGuru_Demo", options.AllowedResetDatabaseNames);
        Assert.Equal(10, options.TeacherCount);
        Assert.Equal(50, options.StudentCount);
    }
}
