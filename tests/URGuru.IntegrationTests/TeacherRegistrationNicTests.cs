using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class TeacherRegistrationNicTests
{
    [Theory]
    [InlineData("900010001V", 1990, 1, 1, "Matched")]
    [InlineData("199000100001", 1990, 1, 1, "Matched")]
    [InlineData("000010001V", 2000, 1, 1, "Matched")]
    [InlineData("003660001V", 2000, 12, 31, "Matched")]
    [InlineData("855420159V", 1985, 2, 11, "Matched")]
    [InlineData("198554200159", 1985, 2, 11, "Matched")]
    [InlineData("200036600010", 2000, 12, 31, "Matched")]
    [InlineData("200136600010", 2001, 12, 31, "InvalidBirthDate")]
    [InlineData("900010001V", 1991, 1, 1, "BirthDateMismatch")]
    [InlineData("bad-nic", 1990, 1, 1, "InvalidFormat")]
    public void Nic_consistency_is_not_official_verification(string nic, int y, int m, int d, string expected) =>
        Assert.Equal(expected, NicCheck.Evaluate(nic, new DateOnly(y, m, d)));

    [Theory]
    [InlineData("855420159V", "198554200159", true)]
    [InlineData("000010001V", "200000100001", true)]
    [InlineData("900010001V", "199000100001", true)]
    [InlineData("855420159V", "198554201159", false)]
    public void Old_new_equivalence_flags_only_matching_number_parts(string oldNic, string newNic, bool expected)
    {
        Assert.Equal(expected, NicCheck.PossibleEquivalent(oldNic, newNic));
        Assert.Equal(expected, NicCheck.PossibleEquivalent(newNic, oldNic));
    }

    [Fact]
    public async Task Invalid_nic_registers_and_verifies_and_possible_duplicate_is_private()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        RegisterTeacherRequest Request(string email, string nic) => new(email, "Valid!Pass123", "Teacher", nic,
            null, new DateOnly(1990, 1, 1), "0712345678", "Colombo");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new { email = "missing@example.test", password = "Valid!Pass123", fullName = "Teacher",
                nicNumber = "900010001V" })).StatusCode);
        var first = await client.PostAsJsonAsync("/api/v1/auth/register/teacher", Request("first-nic@example.test", "900010001V"));
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Null((await first.Content.ReadFromJsonAsync<TeacherRegistrationResponse>())!.Warning);
        var second = await client.PostAsJsonAsync("/api/v1/auth/register/teacher", Request("second-nic@example.test", "199000100001"));
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        var response = (await second.Content.ReadFromJsonAsync<TeacherRegistrationResponse>())!;
        Assert.Equal("Matched", response.NicCheckStatus);
        Assert.Null(response.Warning);
        var invalid = await client.PostAsJsonAsync("/api/v1/auth/register/teacher", Request("invalid-nic@example.test", "bad-nic"));
        Assert.Equal(HttpStatusCode.Accepted, invalid.StatusCode);
        Assert.Equal("Invalid NIC number", (await invalid.Content.ReadFromJsonAsync<TeacherRegistrationResponse>())!.Warning);
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
                Request("invalid-nic@example.test", "bad-nic"))).StatusCode);
        Assert.NotNull(host.Email.VerificationToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest("invalid-nic@example.test", host.Email.VerificationToken!))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("invalid-nic@example.test", "Valid!Pass123"))).StatusCode);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var duplicate = await db.TeacherProfiles.SingleAsync(p => p.NicNumber == "199000100001");
        Assert.True(duplicate.PossibleNicDuplicate);
        Assert.Equal("Matched", duplicate.NicCheckStatus);
        var flagged = await db.TeacherProfiles.SingleAsync(p => p.NicNumber == "bad-nic");
        Assert.Equal("InvalidFormat", flagged.NicCheckStatus);
        Assert.Equal(new DateOnly(1990, 1, 1), flagged.DateOfBirth);
        Assert.Equal("0712345678", flagged.ContactNumber);
        Assert.Equal("Colombo", flagged.DistrictCity);
    }
}
