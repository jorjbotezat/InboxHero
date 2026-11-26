using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using InboxHero.SegmentationService.Domain;
using Xunit;

namespace InboxHero.SegmentationService.Tests.Domain;

public sealed class ValidCriteriaAttributeTests
{
    private readonly ValidCriteriaAttribute _validator = new();

    private ValidationResult? Validate(Criteria criteria) =>
        _validator.GetValidationResult(criteria, new ValidationContext(criteria));

    [Theory]
    [InlineData("email", CriteriaOperation.Equals, "alice@example.com")]
    [InlineData("phoneNumber", CriteriaOperation.Contains, "555")]
    [InlineData("company", CriteriaOperation.NotEquals, "Acme")]
    [InlineData("jobTitle", CriteriaOperation.Equals, "CTO")]
    [InlineData("createdAt", CriteriaOperation.GreaterThan, "2026-01-01")]
    [InlineData("customFields.string.industry", CriteriaOperation.Contains, "Tech")]
    [InlineData("customFields.number.lead_score", CriteriaOperation.GreaterThan, "75.5")]
    [InlineData("customFields.date.renewal_date", CriteriaOperation.LessThan, "2026-12-31T00:00:00Z")]
    [InlineData("customFields.boolean.is_vip", CriteriaOperation.Equals, "true")]
    public void IsValid_ShouldSucceed_ForValidStandardAndCustomFieldCriteria(
        string field,
        CriteriaOperation operation,
        string value)
    {
        var criteria = new Criteria(field: field, value: value, operation: operation);
        Validate(criteria).Should().Be(ValidationResult.Success);
    }

    [Fact]
    public void IsValid_ShouldSucceed_ForValidEngagementCriteria()
    {
        var campaignId = Guid.NewGuid().ToString("D");
        var campaignIdCompact = Guid.NewGuid().ToString("N");
        var campaignAndLink = $"{Guid.NewGuid():D}:{Guid.NewGuid():D}";

        Validate(new Criteria("campaignEngagement", campaignId, CriteriaOperation.HasOpenedCampaign)).Should().Be(ValidationResult.Success);
        Validate(new Criteria("campaignEngagement", campaignIdCompact, CriteriaOperation.HasNotOpenedCampaign)).Should().Be(ValidationResult.Success);
        Validate(new Criteria("campaignEngagement", campaignId, CriteriaOperation.HasFailedCampaignDelivery)).Should().Be(ValidationResult.Success);
        Validate(new Criteria("campaignEngagement", campaignId, CriteriaOperation.HasClickedLink)).Should().Be(ValidationResult.Success);
        Validate(new Criteria("campaignEngagement", campaignId, CriteriaOperation.HasNotClickedLink)).Should().Be(ValidationResult.Success);
        Validate(new Criteria("campaignEngagement", campaignAndLink, CriteriaOperation.HasClickedSpecificLink)).Should().Be(ValidationResult.Success);
        Validate(new Criteria("campaignEngagement", campaignAndLink, CriteriaOperation.HasNotClickedSpecificLink)).Should().Be(ValidationResult.Success);
    }

    [Theory]
    [InlineData(CriteriaOperation.HasOpenedCampaign, "not-a-guid")]
    [InlineData(CriteriaOperation.HasOpenedCampaign, "00000000-0000-0000-0000-000000000000")]
    [InlineData(CriteriaOperation.HasNotOpenedCampaign, "11111111-1111-1111-1111-111111111111:22222222-2222-2222-2222-222222222222")]
    [InlineData(CriteriaOperation.HasFailedCampaignDelivery, "invalid")]
    [InlineData(CriteriaOperation.HasFailedCampaignDelivery, "11111111-1111-1111-1111-111111111111:22222222-2222-2222-2222-222222222222")]
    [InlineData(CriteriaOperation.HasClickedLink, "not-a-guid")]
    [InlineData(CriteriaOperation.HasClickedLink, "11111111-1111-1111-1111-111111111111:22222222-2222-2222-2222-222222222222")]
    [InlineData(CriteriaOperation.HasNotClickedLink, "11111111-1111-1111-1111-111111111111:22222222-2222-2222-2222-222222222222")]
    [InlineData(CriteriaOperation.HasClickedSpecificLink, "11111111-1111-1111-1111-111111111111")]
    [InlineData(CriteriaOperation.HasClickedSpecificLink, "11111111-1111-1111-1111-111111111111:bad")]
    [InlineData(CriteriaOperation.HasNotClickedSpecificLink, "11111111-1111-1111-1111-111111111111")]
    [InlineData(CriteriaOperation.HasNotClickedSpecificLink, "11111111-1111-1111-1111-111111111111:22222222-2222-2222-2222-222222222222:33333333-3333-3333-3333-333333333333")]
    public void IsValid_ShouldFail_ForInvalidEngagementCriteriaValue(
        CriteriaOperation operation,
        string value)
    {
        var criteria = new Criteria(field: "campaignEngagement", value: value, operation: operation);
        Validate(criteria).Should().NotBe(ValidationResult.Success);
    }

    [Theory]
    [InlineData("email", CriteriaOperation.GreaterThan, "10")]
    [InlineData("customFields.string.industry", CriteriaOperation.LessThan, "10")]
    [InlineData("customFields.number.lead_score", CriteriaOperation.Contains, "50")]
    [InlineData("customFields.boolean.is_vip", CriteriaOperation.GreaterThan, "true")]
    [InlineData("customFields.number.lead_score", CriteriaOperation.GreaterThan, "not-a-number")]
    [InlineData("customFields.date.renewal_date", CriteriaOperation.GreaterThan, "not-a-date")]
    [InlineData("customFields.boolean.is_vip", CriteriaOperation.Equals, "not-a-bool")]
    [InlineData("unknownField", CriteriaOperation.Equals, "abc")]
    [InlineData("customFields.string.Invalid-Key", CriteriaOperation.Equals, "abc")]
    public void IsValid_ShouldFail_ForInvalidFieldOrOperatorOrValue(
        string field,
        CriteriaOperation operation,
        string value)
    {
        var criteria = new Criteria(field: field, value: value, operation: operation);
        Validate(criteria).Should().NotBe(ValidationResult.Success);
    }
}
