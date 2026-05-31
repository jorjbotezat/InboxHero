namespace InboxHero.ContactManagementApi.Tests.Domain;

public class ContactSchemaTests
{
    private static readonly Guid ValidTenantId = Guid.NewGuid();

    private static FieldDefinition MakeField(string name, bool required = false) =>
        new(name, FieldType.Text, required);

    // ── Constructor ───────────────────────────────────────────────────────

    [Fact]
    public void Constructor_ValidArguments_CreatesSuccessfully()
    {
        var fields = new[] { MakeField("Email"), MakeField("Phone") };

        var schema = new ContactSchema(ValidTenantId, fields);

        schema.TenantId.Should().Be(ValidTenantId);
        schema.FieldDefinitions.Should().HaveCount(2);
    }

    [Fact]
    public void Constructor_EmptyFieldDefinitions_CreatesSuccessfully()
    {
        var schema = new ContactSchema(ValidTenantId, []);

        schema.FieldDefinitions.Should().BeEmpty();
    }

    [Fact]
    public void Constructor_EmptyTenantId_ThrowsArgumentException()
    {
        var act = () => new ContactSchema(Guid.Empty, []);

        act.Should().Throw<ArgumentException>().WithParameterName("tenantId");
    }

    [Fact]
    public void Constructor_DuplicateFieldNames_ThrowsArgumentException()
    {
        var fields = new[] { MakeField("Email"), MakeField("Email") };

        var act = () => new ContactSchema(ValidTenantId, fields);

        act.Should().Throw<ArgumentException>().WithParameterName("fieldDefinitions");
    }

    [Fact]
    public void Constructor_DuplicateFieldNamesCaseInsensitive_ThrowsArgumentException()
    {
        var fields = new[] { MakeField("email"), MakeField("Email") };

        var act = () => new ContactSchema(ValidTenantId, fields);

        act.Should().Throw<ArgumentException>().WithParameterName("fieldDefinitions");
    }

    [Fact]
    public void Constructor_RaisesContactSchemaCreatedDomainEvent()
    {
        var schema = new ContactSchema(ValidTenantId, [MakeField("Name")]);

        schema.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<ContactSchemaCreatedDomainEvent>();
    }

    [Fact]
    public void Constructor_ContactSchemaCreatedDomainEvent_HasCorrectData()
    {
        var fields = new[] { MakeField("Name") };
        var schema = new ContactSchema(ValidTenantId, fields);

        var evt = schema.DomainEvents.OfType<ContactSchemaCreatedDomainEvent>().Single();

        evt.TenantId.Should().Be(ValidTenantId);
        evt.Id.Should().Be(schema.Id);
        evt.FieldDefinitions.Should().HaveCount(1);
    }

    // ── UpdateFieldDefinitions() ──────────────────────────────────────────

    [Fact]
    public void UpdateFieldDefinitions_ValidFields_ReplacesExisting()
    {
        var schema = new ContactSchema(ValidTenantId, [MakeField("OldField")]);
        schema.ClearDomainEvents();

        schema.UpdateFieldDefinitions([MakeField("NewField1"), MakeField("NewField2")]);

        schema.FieldDefinitions.Should().HaveCount(2);
        schema.FieldDefinitions.Select(f => f.Name).Should().Contain(["NewField1", "NewField2"]);
        schema.FieldDefinitions.Select(f => f.Name).Should().NotContain("OldField");
    }

    [Fact]
    public void UpdateFieldDefinitions_DuplicateNames_ThrowsArgumentException()
    {
        var schema = new ContactSchema(ValidTenantId, [MakeField("Field1")]);

        var act = () => schema.UpdateFieldDefinitions([MakeField("Dup"), MakeField("Dup")]);

        act.Should().Throw<ArgumentException>().WithParameterName("fieldDefinitions");
    }

    [Fact]
    public void UpdateFieldDefinitions_DuplicateNamesCaseInsensitive_ThrowsArgumentException()
    {
        var schema = new ContactSchema(ValidTenantId, [MakeField("Field1")]);

        var act = () => schema.UpdateFieldDefinitions([MakeField("city"), MakeField("City")]);

        act.Should().Throw<ArgumentException>().WithParameterName("fieldDefinitions");
    }

    [Fact]
    public void UpdateFieldDefinitions_RaisesContactSchemaUpdatedDomainEvent()
    {
        var schema = new ContactSchema(ValidTenantId, [MakeField("Field1")]);
        schema.ClearDomainEvents();

        schema.UpdateFieldDefinitions([MakeField("NewField")]);

        schema.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<ContactSchemaUpdatedDomainEvent>();
    }

    [Fact]
    public void UpdateFieldDefinitions_ContactSchemaUpdatedDomainEvent_HasCorrectData()
    {
        var schema = new ContactSchema(ValidTenantId, [MakeField("OldField")]);
        schema.ClearDomainEvents();

        schema.UpdateFieldDefinitions([MakeField("UpdatedField")]);

        var evt = schema.DomainEvents.OfType<ContactSchemaUpdatedDomainEvent>().Single();
        evt.TenantId.Should().Be(ValidTenantId);
        evt.Id.Should().Be(schema.Id);
        evt.FieldDefinitions.Should().ContainSingle(f => f.Name == "UpdatedField");
    }

    [Fact]
    public void UpdateFieldDefinitions_SetsLastModifiedAt()
    {
        var before = DateTime.UtcNow;
        var schema = new ContactSchema(ValidTenantId, []);

        schema.UpdateFieldDefinitions([MakeField("X")]);

        schema.LastModifiedAt.Should().NotBeNull();
        schema.LastModifiedAt.Should().BeOnOrAfter(before);
    }

    [Fact]
    public void UpdateFieldDefinitions_EmptyList_ClearsFieldDefinitions()
    {
        var schema = new ContactSchema(ValidTenantId, [MakeField("OldField")]);
        schema.ClearDomainEvents();

        schema.UpdateFieldDefinitions([]);

        schema.FieldDefinitions.Should().BeEmpty();
    }
}
