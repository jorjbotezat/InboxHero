using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using InboxHero.ContactManagement.Domain.ContactAggregate;
using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
using InboxHero.ContactManagementApi.Events;
using InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;
using InboxHero.ContactManagementApi.Serialization;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Contracts.Serialization;
using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Infrastructure;

public sealed class ContactEventIndexTests
{
    [Fact]
    public void GetTenantContactsIndex_ShouldFormatTenantSpecificIndexName()
    {
        var tenantId = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af");
        var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(tenantId);

        indexName.Should().Be("contacts-08fa3a83ceec411c90f8fff7b98f27af");
    }

    [Fact]
    public void GetTenantContactsIndex_ShouldThrow_WhenTenantIdIsEmpty()
    {
        var act = () => ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(Guid.Empty);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ContactSearchDocument_ShouldRoundTripWithSourceGeneratedJsonContexts()
    {
        var doc = new ContactSearchDocument
        {
            TenantId = Guid.NewGuid(),
            Id = Guid.NewGuid(),
            Email = "alice@example.com",
            FirstName = "Alice",
            LastName = "Smith",
            PhoneNumber = "+1-555-0100",
            Company = "Acme",
            JobTitle = "CTO",
            CustomFields = new ContactCustomFieldsDocument
            {
                Strings = { ["industry"] = "SaaS" },
                Numbers = { ["lead_score"] = 95.5 },
                Dates = { ["renewal_date"] = DateTimeOffset.Parse("2026-12-31T00:00:00Z", CultureInfo.InvariantCulture) },
                Booleans = { ["is_vip"] = true }
            },
            CreatedAt = DateTime.UtcNow
        };

        var json = JsonSerializer.Serialize(doc, SharedContractsJsonContext.Default.ContactSearchDocument);
        json.Should().Contain("\"string\":{\"industry\":\"SaaS\"}");
        json.Should().Contain("\"number\":{\"lead_score\":95.5}");
        json.Should().Contain("\"boolean\":{\"is_vip\":true}");

        var roundTripped = JsonSerializer.Deserialize(json, ContactManagementJsonContext.Default.ContactSearchDocument);
        roundTripped.Should().NotBeNull();
        roundTripped.PhoneNumber.Should().Be("+1-555-0100");
        roundTripped.Company.Should().Be("Acme");
        roundTripped.JobTitle.Should().Be("CTO");
        roundTripped.CustomFields.Strings["industry"].Should().Be("SaaS");
        roundTripped.CustomFields.Numbers["lead_score"].Should().Be(95.5);
        roundTripped.CustomFields.Booleans["is_vip"].Should().BeTrue();
    }

    [Fact]
    public void ContactCreatedDomainEvent_ShouldSerializeWithContactManagementJsonContext()
    {
        var tenantId = Guid.NewGuid();
        var schema = new ContactSchema(
            tenantId,
            [new CustomFieldDefinition("tier", "Tier", ContactFieldType.String)]);

        var contact = new Contact(
            tenantId,
            new EmailAddress("bob@example.com"),
            "Bob",
            "Jones",
            "+1-555-0199",
            "Globex",
            "Engineer",
            new Dictionary<string, string?> { ["tier"] = "gold" },
            schema);

        var evt = new ContactCreatedDomainEvent(contact, new ContactCustomFieldsDocument { Strings = { ["tier"] = "gold" } });
        var json = JsonSerializer.Serialize(evt, ContactManagementJsonContext.Default.ContactCreatedDomainEvent);
        var deserialized = JsonSerializer.Deserialize(json, ContactManagementJsonContext.Default.ContactCreatedDomainEvent);

        deserialized.Should().NotBeNull();
        deserialized.Company.Should().Be("Globex");
        deserialized.CustomFields!.Strings["tier"].Should().Be("gold");
    }

    [Fact]
    public void ContactEventIndex_BuildTypeMapping_ShouldIncludeDynamicTemplatesForAllCustomFieldTypes()
    {
        var mapping = ContactEventIndex.BuildTypeMapping();
        mapping.DynamicTemplates.Should().NotBeNull();
        mapping.DynamicTemplates.Should().HaveCount(4);
    }
}
