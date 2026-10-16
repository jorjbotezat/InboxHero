using FluentAssertions;
using InboxHero.TenantManagementService.Infrastructure;
using Xunit;

namespace InboxHero.TenantManagementService.Tests.Infrastructure;

public sealed class InvitationTokenHasherTests
{
    [Fact]
    public void GenerateToken_ReturnsNonEmptyUrlSafeString()
    {
        var token = InvitationTokenHasher.GenerateToken();

        token.Should().NotBeNullOrWhiteSpace();
        token.Length.Should().BeGreaterThan(20);
        token.Should().NotContain("+");
        token.Should().NotContain("/");
        token.Should().NotContain("=");
    }

    [Fact]
    public void GenerateToken_GeneratesUniqueTokens()
    {
        var token1 = InvitationTokenHasher.GenerateToken();
        var token2 = InvitationTokenHasher.GenerateToken();

        token1.Should().NotBe(token2);
    }

    [Fact]
    public void HashToken_ProducesConsistent64CharacterHexSha256()
    {
        var rawToken = "my-test-token-123";
        var hash1 = InvitationTokenHasher.HashToken(rawToken);
        var hash2 = InvitationTokenHasher.HashToken(rawToken);

        hash1.Should().Be(hash2);
        hash1.Should().HaveLength(64);
        hash1.Should().MatchRegex("^[0-9a-f]{64}$");
    }

    [Fact]
    public void HashToken_DifferentTokensProduceDifferentHashes()
    {
        var hash1 = InvitationTokenHasher.HashToken("token-a");
        var hash2 = InvitationTokenHasher.HashToken("token-b");

        hash1.Should().NotBe(hash2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void HashToken_InvalidInput_ThrowsArgumentException(string? invalidToken)
    {
        var act = () => InvitationTokenHasher.HashToken(invalidToken!);

        act.Should().Throw<ArgumentException>();
    }
}
