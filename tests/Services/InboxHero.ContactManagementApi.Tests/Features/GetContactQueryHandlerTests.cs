namespace InboxHero.ContactManagementApi.Tests.Features;

public sealed class GetContactQueryHandlerTests : IDisposable
{
    private readonly ContactManagementDbContext _dbContext;

    public GetContactQueryHandlerTests()
    {
        var options = new DbContextOptionsBuilder<ContactManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _dbContext = new ContactManagementDbContext(options);
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task Handle_WhenContactExistsForTenant_ReturnsContactWithoutTracking()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var contact = new Contact(tenantId, new EmailAddress("alice@example.com"), "Alice", "Smith");
        _dbContext.Contacts.Add(contact);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        _dbContext.ChangeTracker.Clear();

        var handler = new GetContactQueryHandler(_dbContext);

        // Act
        var result = await handler.Handle(new GetContactQuery(tenantId, contact.Id), TestContext.Current.CancellationToken);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().Be(contact.Id);
        result.TenantId.Should().Be(tenantId);
        result.Email.Value.Should().Be("alice@example.com");
        _dbContext.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_WhenContactBelongsToDifferentTenant_ThrowsNotFoundException()
    {
        // Arrange
        var ownerTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var contact = new Contact(ownerTenantId, new EmailAddress("bob@example.com"), "Bob", "Jones");
        _dbContext.Contacts.Add(contact);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetContactQueryHandler(_dbContext);

        // Act
        var act = () => handler.Handle(new GetContactQuery(otherTenantId, contact.Id), TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>();
    }
}
