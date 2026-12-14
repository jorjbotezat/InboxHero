namespace InboxHero.TenantManagementService.Tests.Features;

public sealed class GetAllTenantsHandlerTests
{
    private static TenantManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TenantManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TenantManagementDbContext(options);
    }

    [Fact]
    public async Task Handle_ReturnsTenantsOrderedByMemberCountDescendingWithoutTracking()
    {
        // Arrange
        using var db = CreateDbContext();

        var smallTenant = Tenant.Create(Guid.NewGuid(), "Small Org");
        smallTenant.AddMembership("u-1", "one@small.com", ["TenantOwner"]);

        var largeTenant = Tenant.Create(Guid.NewGuid(), "Large Org");
        largeTenant.AddMembership("u-2", "one@large.com", ["TenantOwner"]);
        largeTenant.AddMembership("u-3", "two@large.com", ["Analyst"]);

        db.Tenants.AddRange(smallTenant, largeTenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        db.ChangeTracker.Clear();

        var handler = new GetAllTenantsHandler(db, NullLogger<GetAllTenantsHandler>.Instance);

        // Act
        var result = await handler.Handle(new GetAllTenantsQuery(), TestContext.Current.CancellationToken);

        // Assert
        result.Should().HaveCount(2);
        result[0].TenantId.Should().Be(largeTenant.Id);
        result[0].Name.Should().Be("Large Org");
        result[0].MemberCount.Should().Be(2);
        result[1].TenantId.Should().Be(smallTenant.Id);
        result[1].Name.Should().Be("Small Org");
        result[1].MemberCount.Should().Be(1);
        db.ChangeTracker.Entries().Should().BeEmpty();
    }
}
