using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.Core.Bulk;
using Elastic.Clients.Elasticsearch.IndexManagement;
using FluentAssertions;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using InboxHero.ContactManagementApi.Grpc;
using InboxHero.ContactManagementApi.Grpc.Services;
using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
using InboxHero.Shared.Contracts.Contacts;
using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Grpc;

public sealed class ContactSeedGrpcServiceTests
{
    private static ContactManagementDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ContactManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ContactManagementDbContext(options);
    }

    private static ElasticsearchClient CreateElasticsearchClient()
    {
        var esClient = Substitute.For<ElasticsearchClient>();
        var bulkResponse = Substitute.For<BulkResponse>();
        bulkResponse.IsValidResponse.Returns(true);
        esClient.BulkAsync(
                Arg.Any<Action<BulkRequestDescriptor>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(bulkResponse));

        return esClient;
    }

    [Fact]
    public async Task SeedCustomFields_ValidTenant_CreatesFiveCustomFields()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var esClient = CreateElasticsearchClient();
        var service = new ContactSeedGrpcService(dbContext, esClient, NullLogger<ContactSeedGrpcService>.Instance);
        var tenantId = Guid.NewGuid();

        var request = new SeedCustomFieldsRequest
        {
            TenantId = tenantId.ToString()
        };

        // Act
        var response = await service.SeedCustomFields(request, CreateTestCallContext());

        // Assert
        response.Success.Should().BeTrue();
        response.FieldsCreated.Should().Be(5);

        var schema = await dbContext.ContactSchemas.FirstOrDefaultAsync(s => s.TenantId == tenantId);
        schema.Should().NotBeNull();
        schema!.Fields.Should().HaveCount(5);
        schema.Fields.Select(f => f.Name).Should().Contain([
            "subscription_tier",
            "country",
            "lifetime_value",
            "is_vip",
            "signup_date"
        ]);
    }

    [Fact]
    public async Task SeedCustomFields_InvalidTenantId_ThrowsRpcException()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var esClient = CreateElasticsearchClient();
        var service = new ContactSeedGrpcService(dbContext, esClient, NullLogger<ContactSeedGrpcService>.Instance);

        var request = new SeedCustomFieldsRequest
        {
            TenantId = "not-a-guid"
        };

        // Act
        var act = () => service.SeedCustomFields(request, CreateTestCallContext());

        // Assert
        await act.Should().ThrowAsync<RpcException>()
            .Where(ex => ex.StatusCode == StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task SeedContacts_ValidContacts_InsertsIntoCosmosDbContext()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var esClient = CreateElasticsearchClient();
        var service = new ContactSeedGrpcService(dbContext, esClient, NullLogger<ContactSeedGrpcService>.Instance);
        var tenantId = Guid.NewGuid();

        // First seed custom fields schema
        await service.SeedCustomFields(new SeedCustomFieldsRequest { TenantId = tenantId.ToString() }, CreateTestCallContext());

        var seedContactsRequest = new SeedContactsRequest
        {
            TenantId = tenantId.ToString()
        };

        var contactItem = new SeedContactItem
        {
            Email = "john.doe@test.com",
            FirstName = "John",
            LastName = "Doe",
            PhoneNumber = "+1234567890",
            Company = "Acme Inc",
            JobTitle = "Engineer"
        };
        contactItem.CustomFields["subscription_tier"] = "Enterprise";
        contactItem.CustomFields["is_vip"] = "true";
        seedContactsRequest.Contacts.Add(contactItem);

        // Act
        var response = await service.SeedContacts(seedContactsRequest, CreateTestCallContext());

        // Assert
        response.Success.Should().BeTrue(response.Message);
        response.ContactsCreated.Should().Be(1);

        var savedContact = await dbContext.Contacts.FirstOrDefaultAsync(c => c.TenantId == tenantId);
        savedContact.Should().NotBeNull();
        savedContact!.Email.Value.Should().Be("john.doe@test.com");
        savedContact.CustomFields["subscription_tier"].Should().Be("Enterprise");
    }

    [Fact]
    public async Task SeedContacts_DuplicateEmailForSameTenant_SkipsExistingContact()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var esClient = CreateElasticsearchClient();
        var service = new ContactSeedGrpcService(dbContext, esClient, NullLogger<ContactSeedGrpcService>.Instance);
        var tenantId = Guid.NewGuid();

        var seedContactsRequest = new SeedContactsRequest
        {
            TenantId = tenantId.ToString()
        };
        seedContactsRequest.Contacts.Add(new SeedContactItem
        {
            Email = "duplicate@test.com",
            FirstName = "Jane",
            LastName = "Doe"
        });

        // Act: seed first time, then second time with same email
        var firstResponse = await service.SeedContacts(seedContactsRequest, CreateTestCallContext());
        var secondResponse = await service.SeedContacts(seedContactsRequest, CreateTestCallContext());

        // Assert
        firstResponse.Success.Should().BeTrue(firstResponse.Message);
        firstResponse.ContactsCreated.Should().Be(1);

        secondResponse.Success.Should().BeTrue(secondResponse.Message);
        secondResponse.ContactsCreated.Should().Be(0);

        var totalContacts = await dbContext.Contacts.CountAsync(c => c.TenantId == tenantId);
        totalContacts.Should().Be(1);
    }

    private static ServerCallContext CreateTestCallContext() => new TestServerCallContext();

    private sealed class TestServerCallContext : ServerCallContext
    {
        protected override string MethodCore => "TestMethod";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => [];
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => [];
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }
}
