namespace InboxHero.ContactManagementApi.Tests.Grpc;

public sealed class ContactSchemaGrpcServiceTests
{
    [Fact]
    public async Task GetContactSchema_ExistingSchema_ReturnsTenantFieldsWithoutCrossTenantLeak()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        var tenantSchema = new ContactSchema(tenantId,
        [
            new CustomFieldDefinition("plan_tier", "Plan Tier", ContactFieldType.String, isRequired: true),
            new CustomFieldDefinition("ltv", "Lifetime Value", ContactFieldType.Number, isRequired: false)
        ]);
        var otherSchema = new ContactSchema(otherTenantId,
        [
            new CustomFieldDefinition("secret_field", "Secret Field", ContactFieldType.Boolean, isRequired: false)
        ]);

        dbContext.ContactSchemas.AddRange(tenantSchema, otherSchema);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = new ContactSchemaGrpcService(dbContext);
        var request = new GetContactSchemaGrpcRequest { TenantId = tenantId.ToString() };

        // Act
        var response = await service.GetContactSchema(
            request,
            CreateTestCallContext(TestContext.Current.CancellationToken));

        // Assert
        response.Fields.Should().HaveCount(2);
        response.Fields[0].Should().BeEquivalentTo(new CustomFieldSchemaItem
        {
            Name = "plan_tier",
            DisplayName = "Plan Tier",
            FieldType = nameof(ContactFieldType.String),
            IsRequired = true
        });
        response.Fields[1].Should().BeEquivalentTo(new CustomFieldSchemaItem
        {
            Name = "ltv",
            DisplayName = "Lifetime Value",
            FieldType = nameof(ContactFieldType.Number),
            IsRequired = false
        });
    }

    [Fact]
    public async Task GetContactSchema_NoSavedSchema_ReturnsEmptyFields()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var service = new ContactSchemaGrpcService(dbContext);
        var request = new GetContactSchemaGrpcRequest { TenantId = Guid.NewGuid().ToString() };

        // Act
        var response = await service.GetContactSchema(
            request,
            CreateTestCallContext(TestContext.Current.CancellationToken));

        // Assert
        response.Fields.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task GetContactSchema_InvalidOrEmptyTenantId_ThrowsInvalidArgumentRpcException(string tenantId)
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var service = new ContactSchemaGrpcService(dbContext);
        var request = new GetContactSchemaGrpcRequest { TenantId = tenantId };

        // Act
        var act = () => service.GetContactSchema(
            request,
            CreateTestCallContext(TestContext.Current.CancellationToken));

        // Assert
        await act.Should().ThrowAsync<RpcException>()
            .Where(ex => ex.StatusCode == StatusCode.InvalidArgument);
    }

    private static ContactManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ContactManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ContactManagementDbContext(options);
    }

    private static TestServerCallContext CreateTestCallContext(CancellationToken cancellationToken) =>
        new(cancellationToken);

    private sealed class TestServerCallContext(CancellationToken cancellationToken) : ServerCallContext
    {
        protected override string MethodCore => nameof(ContactSchemaGrpcService.GetContactSchema);
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override GrpcMetadata RequestHeadersCore => [];
        protected override CancellationToken CancellationTokenCore => cancellationToken;
        protected override GrpcMetadata ResponseTrailersCore => [];
        protected override GrpcStatus StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, []);
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) =>
            throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(GrpcMetadata responseHeaders) => Task.CompletedTask;
    }
}
