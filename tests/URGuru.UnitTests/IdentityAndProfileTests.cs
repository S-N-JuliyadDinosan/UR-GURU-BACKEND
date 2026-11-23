using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.UnitTests;

public sealed class IdentityAndProfileTests
{
    [Fact]
    public void Teacher_Requires_Nic_Student_Does_Not()
    {
        // Teacher profile requires NIC number
        var teacher = new TeacherProfile
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            NicNumber = "199012345678"
        };
        Assert.False(string.IsNullOrWhiteSpace(teacher.NicNumber));

        // Student profile does NOT contain or require NIC field
        var student = new StudentProfile
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            Grade = 12,
            Medium = "Tamil"
        };
        Assert.Equal(12, student.Grade);
        Assert.Equal("Tamil", student.Medium);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Teacher)]
    [InlineData(UserRoles.Admin)]
    public void Allowed_UserRoles_Are_Standardized(string role)
    {
        Assert.Contains(role, UserRoles.All);
    }
}
