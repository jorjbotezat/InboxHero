using FluentAssertions;

using InboxHero.ContactManagement.Domain.ContactAggregate;
using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
using InboxHero.ContactManagementApi.Events;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Exceptions;

using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Domain;

public sealed class ContactTests
{
    [Fact]
    public void Constructor_NormalizesFieldsAndRaisesCreatedEvent()
    {
        var tenantId = Guid.NewGuid();
        var contact = new Contact(
            tenantId,
            new EmailAddress("Alice@Example.com"),
            "  Alice  ",
            "  Smith ",
            " +1-555-0100 ",
            " Acme Corp ",
            " CTO ");

        contact.TenantId.Should().Be(tenantId);
        contact.Email.Value.Should().Be("alice@example.com");
        contact.FirstName.Should().Be("Alice");
        contact.LastName.Should().Be("Smith");
        contact.PhoneNumber.Should().Be("+1-555-0100");
        contact.Company.Should().Be("Acme Corp");
        contact.JobTitle.Should().Be("CTO");
        contact.CustomFields.Should().BeEmpty();
        contact.DomainEvents.Should().ContainSingle(e => e is ContactCreatedDomainEvent);
    }

    [Fact]
    public void Constructor_ThrowsOnEmptyTenant_NullEmail_TooLongText_OrSchemaMissing()
    {
        var tenantId = Guid.NewGuid();
        var email = new EmailAddress("a@b.com");

        var emptyTenant = () => new Contact(Guid.Empty, email, "A", "B");
        emptyTenant.Should().Throw<ArgumentException>();

        var nullEmail = () => new Contact(tenantId, null!, "A", "B");
        nullEmail.Should().Throw<ArgumentNullException>();

        var tooLongFirstName = () => new Contact(tenantId, email, new string('a', Contact.MaxNameLength + 1), "B");
        tooLongFirstName.Should().Throw<BadRequestException>();

        var customWithoutSchema = () => new Contact(
            tenantId,
            email,
            "A",
            "B",
            customFields: new Dictionary<string, string?> { ["tier"] = "gold" });
        customWithoutSchema.Should().Throw<BadRequestException>().WithMessage("*schema*");
    }

    [Fact]
    public void Update_ValidatesCustomFieldsWithSchema_AndRaisesUpdatedEvent()
    {
        var tenantId = Guid.NewGuid();
        var schema = new ContactSchema(
            tenantId,
            [new CustomFieldDefinition("tier", "Tier", ContactFieldType.String, false)]);
        var contact = new Contact(tenantId, new EmailAddress("user@example.com"), "Old", "Name");
        contact.ClearDomainEvents();

        contact.Update(
            " New ",
            "   ",
            "+123",
            "NewCo",
            "VP",
            new Dictionary<string, string?> { ["tier"] = "Enterprise" },
            schema);

        contact.FirstName.Should().Be("New");
        contact.LastName.Should().BeNull();
        contact.Company.Should().Be("NewCo");
        contact.CustomFields["tier"].Should().Be("Enterprise");
        contact.LastModifiedAt.Should().NotBeNull();
        contact.DomainEvents.Should().ContainSingle(e => e is ContactUpdatedDomainEvent);
    }

    [Fact]
    public void FromSearchDocument_MapsAllStandardAndTypedCustomFields()
    {
        var tenantId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var createdAt = DateTime.UtcNow.AddDays(-2);
        var modifiedAt = DateTime.UtcNow.AddHours(-1);
        var dob = new DateTimeOffset(1990, 5, 10, 0, 0, 0, TimeSpan.Zero);

        var doc = new ContactSearchDocument
        {
            Id = contactId,
            TenantId = tenantId,
            Email = "doc@example.com",
            FirstName = "Doc",
            LastName = "User",
            PhoneNumber = "555",
            Company = "Co",
            JobTitle = "Dev",
            CreatedAt = createdAt,
            LastModifiedAt = modifiedAt,
            CustomFields = new ContactCustomFieldsDocument
            {
                Strings = new Dictionary<string, string> { ["city"] = "Berlin" },
                Numbers = new Dictionary<string, double> { ["score"] = 42.5 },
                Dates = new Dictionary<string, DateTimeOffset> { ["dob"] = dob },
                Booleans = new Dictionary<string, bool> { ["vip"] = true, ["optout"] = false }
            }
        };

        var contact = Contact.FromSearchDocument(doc);

        contact.Id.Should().Be(contactId);
        contact.TenantId.Should().Be(tenantId);
        contact.Email.Value.Should().Be("doc@example.com");
        contact.CustomFields["city"].Should().Be("Berlin");
        contact.CustomFields["score"].Should().Be("42.5");
        contact.CustomFields["dob"].Should().Be(dob.ToString("O"));
        contact.CustomFields["vip"].Should().Be("true");
        contact.CustomFields["optout"].Should().Be("false");
    }
}
