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
