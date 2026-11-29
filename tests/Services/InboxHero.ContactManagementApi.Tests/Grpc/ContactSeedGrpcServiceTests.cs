using System.Text.Json;
using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.Core.Bulk;
using FluentAssertions;
using Grpc.Core;
using Microsoft.Azure.Cosmos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using InboxHero.ContactManagementApi.Grpc;
using InboxHero.ContactManagementApi.Grpc.Services;
using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
using InboxHero.Shared.Aspire;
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

        var schema = await dbContext.ContactSchemas.FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        schema.Should().NotBeNull();
        schema.Fields.Should().HaveCount(5);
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

        var savedContact = await dbContext.Contacts.FirstOrDefaultAsync(c => c.TenantId == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        savedContact.Should().NotBeNull();
        savedContact.Email.Value.Should().Be("john.doe@test.com");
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

        var totalContacts = await dbContext.Contacts.CountAsync(c => c.TenantId == tenantId, cancellationToken: TestContext.Current.CancellationToken);
        totalContacts.Should().Be(1);
    }

    [Fact]
    public async Task SeedContacts_InvalidTenantId_ThrowsRpcException()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var esClient = CreateElasticsearchClient();
        var service = new ContactSeedGrpcService(dbContext, esClient, NullLogger<ContactSeedGrpcService>.Instance);

        var request = new SeedContactsRequest
        {
            TenantId = "not-a-guid"
        };

        // Act
        var act = () => service.SeedContacts(request, CreateTestCallContext());

        // Assert
        await act.Should().ThrowAsync<RpcException>()
            .Where(ex => ex.StatusCode == StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task SeedContacts_NonDevelopmentEnvironment_ThrowsRpcException()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var esClient = CreateElasticsearchClient();
        var prodEnv = Substitute.For<IHostEnvironment>();
        prodEnv.EnvironmentName.Returns(Environments.Production);

        var service = new ContactSeedGrpcService(dbContext, esClient, NullLogger<ContactSeedGrpcService>.Instance, environment: prodEnv);

        var request = new SeedContactsRequest
        {
            TenantId = Guid.NewGuid().ToString()
        };

        // Act
        var act = () => service.SeedContacts(request, CreateTestCallContext());

        // Assert
        await act.Should().ThrowAsync<RpcException>()
            .Where(ex => ex.StatusCode == StatusCode.PermissionDenied);
    }

    [Fact]
    public async Task SeedContacts_BulkCosmosClient_UpsertsDocumentsMatchingEfCoreSchema()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var esClient = CreateElasticsearchClient();
        var tenantId = Guid.NewGuid();

        var bulkCosmosClient = Substitute.For<CosmosClient>();
        var container = Substitute.For<Container>();
        bulkCosmosClient.GetContainer(ResourceNames.CosmosDatabase.Contacts, ResourceNames.CosmosContainer.Contacts)
            .Returns(container);

        var upsertedDocs = new List<Dictionary<string, object?>>();
        var itemResponse = Substitute.For<ItemResponse<Dictionary<string, object?>>>();

        container.UpsertItemAsync(
                Arg.Do<Dictionary<string, object?>>(d => upsertedDocs.Add(d)),
                Arg.Any<PartitionKey>(),
                cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(itemResponse));

        var service = new ContactSeedGrpcService(
            dbContext,
            esClient,
            NullLogger<ContactSeedGrpcService>.Instance,
            environment: null,
            bulkCosmosClient: bulkCosmosClient,
            forceBulkCosmos: true);

        // First seed custom fields schema
        await service.SeedCustomFields(new SeedCustomFieldsRequest { TenantId = tenantId.ToString() }, CreateTestCallContext());

        var request = new SeedContactsRequest
        {
            TenantId = tenantId.ToString()
        };
        request.Contacts.Add(new SeedContactItem
        {
            Email = "alice@example.com",
            FirstName = "Alice",
            LastName = "Smith",
            PhoneNumber = "+123456789",
            Company = "Contoso",
            JobTitle = "Architect"
        });
        request.Contacts[0].CustomFields["subscription_tier"] = "Pro";

        request.Contacts.Add(new SeedContactItem
        {
            Email = "bob@example.com",
            FirstName = "Bob",
            LastName = "Jones"
        });

        // Act
        var response = await service.SeedContacts(request, CreateTestCallContext());

        // Assert
        response.Success.Should().BeTrue(response.Message);
        response.ContactsCreated.Should().Be(2);

        upsertedDocs.Should().HaveCount(2);

        var aliceDoc = upsertedDocs.First(d => (string)d["email"]! == "alice@example.com");
        aliceDoc["$type"].Should().Be("Contact");
        aliceDoc["id"].Should().NotBeNull();
        aliceDoc["tenantId"].Should().Be(tenantId.ToString());
        aliceDoc["firstName"].Should().Be("Alice");
        aliceDoc["lastName"].Should().Be("Smith");
        aliceDoc["phoneNumber"].Should().Be("+123456789");
        aliceDoc["company"].Should().Be("Contoso");
        aliceDoc["jobTitle"].Should().Be("Architect");
        aliceDoc["createdAt"].Should().NotBeNull();

        var customFieldsJson = (string)aliceDoc["customFields"]!;
        var deserializedFields = JsonSerializer.Deserialize<Dictionary<string, string>>(customFieldsJson);
        deserializedFields.Should().ContainKey("subscription_tier");
        deserializedFields["subscription_tier"].Should().Be("Pro");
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
