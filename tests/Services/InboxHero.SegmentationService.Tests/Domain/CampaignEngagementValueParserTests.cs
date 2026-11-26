using FluentAssertions;
using InboxHero.SegmentationService.Domain;
using Xunit;

namespace InboxHero.SegmentationService.Tests.Domain;

public sealed class CampaignEngagementValueParserTests
{
    [Fact]
    public void TryParseCampaignId_ShouldNormalizeHyphenatedAndCompactGuids()
    {
        var guid = Guid.NewGuid();
        var expected = guid.ToString("N");

        CampaignEngagementValueParser.TryParseCampaignId(guid.ToString("D"), out var fromHyphenated).Should().BeTrue();
        fromHyphenated.Should().Be(expected);

        CampaignEngagementValueParser.TryParseCampaignId($"  {guid:N}  ", out var fromCompact).Should().BeTrue();
        fromCompact.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("00000000000000000000000000000000")]
    public void TryParseCampaignId_ShouldReturnFalse_ForInvalidOrEmptyValues(string? value)
    {
        CampaignEngagementValueParser.TryParseCampaignId(value, out var docId).Should().BeFalse();
        docId.Should().BeEmpty();
    }

    [Fact]
    public void TryParseCampaignId_ShouldReturnFalse_WhenColonIsPresent()
    {
        var value = $"{Guid.NewGuid():D}:{Guid.NewGuid():D}";

        CampaignEngagementValueParser.TryParseCampaignId(value, out var docId).Should().BeFalse();
        docId.Should().BeEmpty();
    }

    [Fact]
    public void TryParseLinkInCampaign_ShouldReturnFalse_ForSingleCampaignGuidWithoutLinkId()
    {
        var campaignGuid = Guid.NewGuid();

        CampaignEngagementValueParser.TryParseLinkInCampaign(campaignGuid.ToString("D"), out var campaignDocId, out var linkLookupDocId)
            .Should().BeFalse();
        campaignDocId.Should().BeEmpty();
        linkLookupDocId.Should().BeEmpty();
    }

    [Fact]
    public void TryParseLinkInCampaign_ShouldParseCampaignAndLinkPair()
    {
        var campaignGuid = Guid.NewGuid();
        var linkGuid = Guid.NewGuid();

        CampaignEngagementValueParser.TryParseLinkInCampaign($" {campaignGuid:D} : {linkGuid:N} ", out var campaignDocId, out var linkLookupDocId)
            .Should().BeTrue();

        campaignDocId.Should().Be(campaignGuid.ToString("N"));
        linkLookupDocId.Should().Be($"{campaignGuid:N}:{linkGuid:N}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void TryParseLinkInCampaign_ShouldReturnFalse_ForInvalidValue(string? value)
    {
        CampaignEngagementValueParser.TryParseLinkInCampaign(value, out var campaignDocId, out var linkLookupDocId)
            .Should().BeFalse();
        campaignDocId.Should().BeEmpty();
        linkLookupDocId.Should().BeEmpty();
    }

    [Fact]
    public void TryParseLinkInCampaign_ShouldReturnFalse_ForEmptyGuidOrExtraColons()
    {
        var valid = Guid.NewGuid().ToString("D");

        CampaignEngagementValueParser.TryParseLinkInCampaign($"{valid}:{Guid.Empty:D}", out _, out _).Should().BeFalse();
        CampaignEngagementValueParser.TryParseLinkInCampaign($"{Guid.Empty:D}:{valid}", out _, out _).Should().BeFalse();
        CampaignEngagementValueParser.TryParseLinkInCampaign($"{valid}:", out _, out _).Should().BeFalse();
        CampaignEngagementValueParser.TryParseLinkInCampaign($"{valid}:{valid}:{valid}", out _, out _).Should().BeFalse();
    }
}
