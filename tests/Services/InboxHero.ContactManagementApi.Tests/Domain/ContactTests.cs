namespace InboxHero.ContactManagementApi.Tests.Domain;

public class ContactTests
{
    private static readonly Guid ValidTenantId = Guid.NewGuid();
    private static readonly EmailAddress ValidEmail = new("user@example.com");

    // ── Constructor ───────────────────────────────────────────────────────

    [Fact]
    public void Constructor_MinimalArguments_CreatesSuccessfully()
    {
        var contact = new Contact(ValidTenantId, ValidEmail, "Alice", "Smith");

        contact.TenantId.Should().Be(ValidTenantId);
        contact.Email.Should().Be(ValidEmail);
        contact.FirstName.Should().Be("Alice");
        contact.LastName.Should().Be("Smith");
    }

    [Fact]
    public void Constructor_AllNewFields_AreSetCorrectly()
    {
        var customFields = new Dictionary<string, string?> { ["tier"] = "gold" };

        var contact = new Contact(
            ValidTenantId, ValidEmail, "Bob", "Jones",
            phoneNumber: "+1-555-0100",
            company: "Acme Corp",
            jobTitle: "Engineer",
            customFields: customFields);

        contact.PhoneNumber.Should().Be("+1-555-0100");
        contact.Company.Should().Be("Acme Corp");
        contact.JobTitle.Should().Be("Engineer");
        contact.CustomFields.Should().ContainKey("tier").WhoseValue.Should().Be("gold");
    }

    [Fact]
    public void Constructor_NewFieldsAreNullByDefault()
    {
        var contact = new Contact(ValidTenantId, ValidEmail, null, null);

        contact.PhoneNumber.Should().BeNull();
        contact.Company.Should().BeNull();
        contact.JobTitle.Should().BeNull();
    }

    [Fact]
    public void Constructor_NullCustomFields_DefaultsToEmptyDictionary()
    {
        var contact = new Contact(ValidTenantId, ValidEmail, "Alice", "Smith",
            customFields: null);

        contact.CustomFields.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void Constructor_EmptyTenantId_ThrowsArgumentException()
    {
        var act = () => new Contact(Guid.Empty, ValidEmail, "Alice", "Smith");

        act.Should().Throw<ArgumentException>().WithParameterName("tenantId");
    }

    [Fact]
    public void Constructor_NullEmail_ThrowsArgumentNullException()
    {
        var act = () => new Contact(ValidTenantId, null!, "Alice", "Smith");

        act.Should().Throw<ArgumentNullException>().WithParameterName("email");
    }

    [Fact]
    public void Constructor_RaisesContactCreatedIntegrationEvent()
    {
        var contact = new Contact(ValidTenantId, ValidEmail, "Alice", "Smith");

        contact.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<ContactCreatedIntegrationEvent>();
    }

    [Fact]
    public void Constructor_ContactCreatedIntegrationEvent_ContainsAllNewFields()
    {
        var customFields = new Dictionary<string, string?> { ["region"] = "EU" };

        var contact = new Contact(
            ValidTenantId, ValidEmail, "Carol", "White",
            phoneNumber: "+44-20-0000",
            company: "GlobalCo",
            jobTitle: "Manager",
            customFields: customFields);

        var evt = contact.DomainEvents.OfType<ContactCreatedIntegrationEvent>().Single();

        evt.TenantId.Should().Be(ValidTenantId);
        evt.Email.Should().Be(ValidEmail.Value);
        evt.FirstName.Should().Be("Carol");
        evt.LastName.Should().Be("White");
        evt.PhoneNumber.Should().Be("+44-20-0000");
        evt.Company.Should().Be("GlobalCo");
        evt.JobTitle.Should().Be("Manager");
        evt.CustomFields.Should().ContainKey("region").WhoseValue.Should().Be("EU");
    }

    // ── Update() ──────────────────────────────────────────────────────────

    [Fact]
    public void Update_SetsAllFieldsCorrectly()
    {
        var contact = new Contact(ValidTenantId, ValidEmail, "Old", "Name");
        contact.ClearDomainEvents();

        contact.Update("New", "Name", "+1-800-0000", "NewCo", "Director",
            new Dictionary<string, string?> { ["plan"] = "premium" });

        contact.FirstName.Should().Be("New");
        contact.LastName.Should().Be("Name");
        contact.PhoneNumber.Should().Be("+1-800-0000");
        contact.Company.Should().Be("NewCo");
        contact.JobTitle.Should().Be("Director");
        contact.CustomFields.Should().ContainKey("plan").WhoseValue.Should().Be("premium");
    }

    [Fact]
    public void Update_NullCustomFields_DefaultsToEmptyDictionary()
    {
        var contact = new Contact(ValidTenantId, ValidEmail, "Alice", "Smith",
            customFields: new Dictionary<string, string?> { ["key"] = "value" });
        contact.ClearDomainEvents();

        contact.Update("Alice", "Smith", null, null, null, null);

        contact.CustomFields.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void Update_AllNullableFields_AcceptsNulls()
    {
        var contact = new Contact(ValidTenantId, ValidEmail, "Alice", "Smith",
            phoneNumber: "+1", company: "OldCo", jobTitle: "Dev");
        contact.ClearDomainEvents();

        contact.Update(null, null, null, null, null, null);

        contact.FirstName.Should().BeNull();
        contact.LastName.Should().BeNull();
        contact.PhoneNumber.Should().BeNull();
        contact.Company.Should().BeNull();
        contact.JobTitle.Should().BeNull();
    }

    [Fact]
    public void Update_SetsLastModifiedAt()
    {
        var before = DateTime.UtcNow;
        var contact = new Contact(ValidTenantId, ValidEmail, "Alice", "Smith");
        contact.ClearDomainEvents();

        contact.Update("Alice", "Smith", null, null, null, null);

        contact.LastModifiedAt.Should().NotBeNull();
        contact.LastModifiedAt.Should().BeOnOrAfter(before);
    }

    [Fact]
    public void Update_RaisesContactUpdatedIntegrationEvent()
    {
        var contact = new Contact(ValidTenantId, ValidEmail, "Alice", "Smith");
        contact.ClearDomainEvents();

        contact.Update("Alice", "Updated", null, null, null, null);

        contact.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<ContactUpdatedIntegrationEvent>();
    }
}
