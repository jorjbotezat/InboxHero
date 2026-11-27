using System.Text.Json;

using FluentAssertions;

using InboxHero.ContactManagement.Domain.ContactAggregate;

using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Domain;

public sealed class EmailAddressTests
{
    [Fact]
    public void Constructor_LowercasesValidEmail_AndSupportsValueEquality()
    {
        var a = new EmailAddress("User@Example.COM");
        var b = new EmailAddress("user@example.com");
        var c = new EmailAddress("other@example.com");

        a.Value.Should().Be("user@example.com");
        a.ToString().Should().Be("user@example.com");
        (a == b).Should().BeTrue();
        (a != c).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    [InlineData("missing-domain@")]
    public void Constructor_InvalidEmail_ThrowsArgumentException(string invalid)
    {
        var act = () => new EmailAddress(invalid);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void JsonSerialization_RoundTripsViaValueObjectConverter()
    {
        var email = new EmailAddress("Test@Example.com");

        var json = JsonSerializer.Serialize(email);
        var deserialized = JsonSerializer.Deserialize<EmailAddress>(json);

        json.Should().Be("\"test@example.com\"");
        deserialized.Should().Be(email);
    }
}
