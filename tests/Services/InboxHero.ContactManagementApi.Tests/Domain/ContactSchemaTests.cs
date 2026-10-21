using FluentAssertions;
using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Exceptions;
using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Domain;

public sealed class ContactSchemaTests
{
    private static readonly Guid TestTenantId = Guid.NewGuid();

    [Theory]
    [InlineData("email")]
    [InlineData("firstName")]
    [InlineData("lastName")]
    [InlineData("phoneNumber")]
    [InlineData("company")]
    [InlineData("jobTitle")]
    [InlineData("id")]
    [InlineData("tenantId")]
    [InlineData("customFields")]
    public void CustomFieldDefinition_ShouldThrowBadRequest_WhenNameIsReserved(string reservedName)
    {
        var act = () => new CustomFieldDefinition(reservedName, "Reserved Field", ContactFieldType.String);
        act.Should().Throw<BadRequestException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("123_invalid")]
    [InlineData("has-hyphen")]
    [InlineData("has space")]
    public void CustomFieldDefinition_ShouldThrowBadRequest_WhenNameIsNotSnakeCase(string invalidKey)
    {
        var act = () => new CustomFieldDefinition(invalidKey, "Invalid Key", ContactFieldType.String);
        act.Should().Throw<BadRequestException>();
    }

    [Fact]
    public void CustomFieldDefinition_ShouldThrowBadRequest_WhenRegexProvidedForNonStringField()
    {
        var act = () => new CustomFieldDefinition("lead_score", "Lead Score", ContactFieldType.Number, false, "^[0-9]+$");
        act.Should().Throw<BadRequestException>();
    }

    [Fact]
    public void CustomFieldDefinition_ShouldThrowBadRequest_WhenRegexIsInvalid()
    {
        var act = () => new CustomFieldDefinition("code", "Code", ContactFieldType.String, false, "[unclosed");
        act.Should().Throw<BadRequestException>();
    }

    [Fact]
    public void ContactSchema_ReplaceFields_ShouldRejectDuplicateNames()
    {
        var schema = new ContactSchema(TestTenantId);
        var fields = new[]
        {
            new CustomFieldDefinition("lead_score", "Lead Score", ContactFieldType.Number),
            new CustomFieldDefinition("LEAD_SCORE", "Duplicate Lead Score", ContactFieldType.String)
        };

        var act = () => schema.ReplaceFields(fields);
        act.Should().Throw<BadRequestException>();
    }

    [Fact]
    public void ValidateAndNormalize_ShouldEnforceRequiredFieldsAndProjectAllTypes()
    {
        var schema = new ContactSchema(TestTenantId,
        [
            new CustomFieldDefinition("industry", "Industry", ContactFieldType.String, isRequired: true, validationRegex: "^[A-Za-z]+$"),
            new CustomFieldDefinition("lead_score", "Lead Score", ContactFieldType.Number, isRequired: true),
            new CustomFieldDefinition("signup_date", "Signup Date", ContactFieldType.Date, isRequired: false),
            new CustomFieldDefinition("is_vip", "Is VIP", ContactFieldType.Boolean, isRequired: false)
        ]);

        var input = new Dictionary<string, string?>
        {
            ["industry"] = "FinTech",
            ["lead_score"] = "87.5",
            ["signup_date"] = "2026-05-15T10:30:00Z",
            ["is_vip"] = "true"
        };

        var (normalized, searchFields) = schema.ValidateAndNormalize(input);

        normalized["industry"].Should().Be("FinTech");
        normalized["lead_score"].Should().Be("87.5");
        normalized["is_vip"].Should().Be("true");
        normalized["signup_date"].Should().StartWith("2026-05-15T10:30:00");

        searchFields.Strings["industry"].Should().Be("FinTech");
        searchFields.Numbers["lead_score"].Should().Be(87.5);
        searchFields.Booleans["is_vip"].Should().BeTrue();
        searchFields.Dates["signup_date"].Year.Should().Be(2026);
    }

    [Fact]
    public void ValidateAndNormalize_ShouldThrow_WhenRequiredFieldMissingOrUnknownFieldProvided()
    {
        var schema = new ContactSchema(TestTenantId,
        [
            new CustomFieldDefinition("industry", "Industry", ContactFieldType.String, isRequired: true)
        ]);

        var missingRequired = () => schema.ValidateAndNormalize(new Dictionary<string, string?>());
        missingRequired.Should().Throw<BadRequestException>();

        var unknownField = () => schema.ValidateAndNormalize(new Dictionary<string, string?>
        {
            ["industry"] = "SaaS",
            ["unknown_field"] = "value"
        });
        unknownField.Should().Throw<BadRequestException>();

        var unknownEmptyField = () => schema.ValidateAndNormalize(new Dictionary<string, string?>
        {
            ["industry"] = "SaaS",
            ["unknown_field"] = ""
        });
        unknownEmptyField.Should().Throw<BadRequestException>();
    }

    [Fact]
    public void CustomFieldDefinition_ShouldSupportValueObjectStructuralEquality()
    {
        var def1 = new CustomFieldDefinition("lead_score", "Lead Score", ContactFieldType.Number, isRequired: true);
        var def2 = new CustomFieldDefinition("LEAD_SCORE", "Lead Score", ContactFieldType.Number, isRequired: true);

        def1.Should().Be(def2);
        (def1 == def2).Should().BeTrue();
    }
}
