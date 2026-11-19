using URGuru.BuildingBlocks.Core;
using Xunit;

namespace URGuru.UnitTests;

public sealed class ModuleInfoTests
{
    [Fact]
    public void ModuleInfo_Stores_Release_And_Owner_Schema()
    {
        var module = new ModuleInfo("Assessment", "R2", "assessment");
        Assert.Equal("Assessment", module.Name);
        Assert.Equal("R2", module.Release);
        Assert.Equal("assessment", module.DatabaseSchema);
    }
}
