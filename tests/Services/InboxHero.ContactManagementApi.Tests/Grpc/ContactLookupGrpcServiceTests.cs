namespace InboxHero.ContactManagementApi.Tests.Grpc;

public sealed class ContactLookupGrpcServiceTests
{
    [Fact]
    public async Task GetContactsByIds_ReturnsMatchingTenantContactsWithProjectedCustomFields()
    {
        var options = new DbContextOptionsBuilder<ContactManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ContactManagementDbContext(options);

        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var schema = new ContactSchema(
            tenantId,
            [
                new CustomFieldDefinition("tier", "Tier", ContactFieldType.String),
                new CustomFieldDefinition("score", "Score", ContactFieldType.Number)
            ]);

        var contact1 = new Contact(
            tenantId,
            new EmailAddress("alice@acme.com"),
            "Alice",
            "Smith",
            company: "Acme",
            customFields: new Dictionary<string, string?> { ["tier"] = "gold", ["score"] = "99" },
            schema: schema);
        var otherContact = new Contact(otherTenantId, new EmailAddress("other@globex.com"), "Other", "Tenant");

        db.ContactSchemas.Add(schema);
        db.Contacts.AddRange(contact1, otherContact);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = new ContactLookupGrpcService(db);
        var context = Substitute.For<ServerCallContext>();

        var response = await service.GetContactsByIds(
            new GetContactsByIdsRequest
            {
                TenantId = tenantId.ToString(),
                ContactIds = { contact1.Id.ToString(), otherContact.Id.ToString() }
            },
            context);

        response.Contacts.Should().ContainSingle();
        var doc = JsonSerializer.Deserialize(
            response.Contacts[0].ContactJson,
            SharedContractsJsonContext.Default.ContactSearchDocument);
        doc.Should().NotBeNull();
        doc.Email.Should().Be("alice@acme.com");
        doc.CustomFields.Strings["tier"].Should().Be("gold");
        doc.CustomFields.Numbers["score"].Should().Be(99);

        var deletedEvent = contact1.CreateDeletedEvent();
        var deletedJson = JsonSerializer.Serialize(deletedEvent, SharedContractsJsonContext.Default.ContactDeletedDomainEvent);
        var roundTripped = JsonSerializer.Deserialize(deletedJson, SharedContractsJsonContext.Default.ContactDeletedDomainEvent);
        roundTripped.Should().NotBeNull();
        roundTripped.Id.Should().Be(contact1.Id);
        roundTripped.Email.Should().Be("alice@acme.com");
    }
}
