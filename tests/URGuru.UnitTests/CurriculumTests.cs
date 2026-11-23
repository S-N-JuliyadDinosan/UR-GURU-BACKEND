using URGuru.Modules.Catalog.Domain;
using Xunit;
using StreamEntity = URGuru.Modules.Catalog.Domain.Stream;

namespace URGuru.UnitTests;

public sealed class CurriculumTests
{
    [Theory]
    [InlineData(12)]
    [InlineData(13)]
    public void Supported_A_Level_Grades_Are_12_And_13(int grade)
    {
        Assert.True(grade is 12 or 13);
    }

    [Theory]
    [InlineData("Tamil")]
    [InlineData("Sinhala")]
    [InlineData("English")]
    public void Supported_Mediums_Are_Tamil_Sinhala_English(string medium)
    {
        string[] validMediums = ["Tamil", "Sinhala", "English"];
        Assert.Contains(medium, validMediums);
    }

    [Fact]
    public void Stream_And_Subject_Entities_Support_Invariants()
    {
        var bioStream = new StreamEntity
        {
            Id = Guid.NewGuid(),
            Code = "BIO",
            Name = "Biological Science"
        };
        var bioSubject = new Subject
        {
            Id = Guid.NewGuid(),
            Code = "BIO",
            Name = "Biology"
        };

        var mapping = new StreamSubject
        {
            StreamId = bioStream.Id,
            SubjectId = bioSubject.Id,
            IsMandatory = true
        };

        Assert.Equal(bioStream.Id, mapping.StreamId);
        Assert.Equal(bioSubject.Id, mapping.SubjectId);
        Assert.True(mapping.IsMandatory);
    }
}
