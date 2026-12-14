namespace InboxHero.ContactManagementApi.Tests.Features.Schema;

public sealed class GetContactSchemaTests
{
    [Fact]
    public async Task Handle_ExistingSchema_ReturnsSchemaForRequestedTenantOnly()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        dbContext.ContactSchemas.Add(new ContactSchema(tenantId,
        [
            new CustomFieldDefinition("company_size", "Company Size", ContactFieldType.Number, isRequired: true)
        ]));
        dbContext.ContactSchemas.Add(new ContactSchema(otherTenantId,
        [
            new CustomFieldDefinition("other_field", "Other Field", ContactFieldType.String)
        ]));
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetContactSchemaQueryHandler(dbContext);

        // Act
        var result = await handler.Handle(
            new GetContactSchemaQuery(tenantId),
            TestContext.Current.CancellationToken);

        // Assert
        result.TenantId.Should().Be(tenantId);
        result.Fields.Should().ContainSingle();
        result.Fields[0].Name.Should().Be("company_size");
    }

    [Fact]
    public async Task Handle_NoSchemaSaved_ReturnsEmptySchemaForTenant()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var handler = new GetContactSchemaQueryHandler(dbContext);

        // Act
        var result = await handler.Handle(
            new GetContactSchemaQuery(tenantId),
            TestContext.Current.CancellationToken);

        // Assert
        result.TenantId.Should().Be(tenantId);
        result.Fields.Should().BeEmpty();
    }

    [Fact]
    public void MapEndpoint_RequiresContactSchemaReaderPolicy()
    {
        // Arrange
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddScoped(_ => Substitute.For<ISender>());
        builder.Services.AddScoped(_ => Substitute.For<ITenantContext>());
        using var app = builder.Build();
        var endpoint = new GetContactSchemaEndpoint();

        // Act
        endpoint.MapEndpoint(app);

        // Assert
        var routeEndpoint = ((Microsoft.AspNetCore.Routing.IEndpointRouteBuilder)app)
            .DataSources
            .SelectMany(static ds => ds.Endpoints)
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Should().ContainSingle(e => e.RoutePattern.RawText == "/contacts/schema")
            .Which;

        routeEndpoint.Metadata
            .GetOrderedMetadata<IAuthorizeData>()
            .Should().ContainSingle()
            .Which.Policy.Should().Be(InboxHeroPolicies.RequiresContactSchemaReader);
    }

    private static ContactManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ContactManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ContactManagementDbContext(options);
    }
}
