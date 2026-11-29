using System.Globalization;
using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.Core.Search;
using FluentAssertions;
using InboxHero.ContactManagement.Domain.ContactAggregate;
using InboxHero.ContactManagementApi.Features.Contacts.List;
using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
using InboxHero.Shared.Contracts.Contacts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Features;

public sealed class ListContactsQueryHandlerTests : IDisposable
{
    private readonly ContactManagementDbContext _dbContext;

    public ListContactsQueryHandlerTests()
    {
        var options = new DbContextOptionsBuilder<ContactManagementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _dbContext = new ContactManagementDbContext(options);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
    }

    [Fact]
    public void FromSearchDocument_MapsAllFieldsAndCustomTypesCorrectly()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var doc = new ContactSearchDocument
        {
            Id = contactId,
            TenantId = tenantId,
            Email = "jane.doe@example.com",
            FirstName = "Jane",
            LastName = "Doe",
            PhoneNumber = "+1234567890",
            Company = "Acme Corp",
            JobTitle = "CTO",
            CreatedAt = now,
            LastModifiedAt = now.AddHours(1),
            CustomFields = new ContactCustomFieldsDocument
            {
                Strings = new() { ["tier"] = "Premium" },
                Numbers = new() { ["score"] = 99.5 },
                Dates = new() { ["renewed"] = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture) },
                Booleans = new() { ["active"] = true }
            }
        };

        // Act
        var contact = Contact.FromSearchDocument(doc);

        // Assert
        contact.Id.Should().Be(contactId);
        contact.TenantId.Should().Be(tenantId);
        contact.Email.Value.Should().Be("jane.doe@example.com");
        contact.FirstName.Should().Be("Jane");
        contact.LastName.Should().Be("Doe");
        contact.PhoneNumber.Should().Be("+1234567890");
        contact.Company.Should().Be("Acme Corp");
        contact.JobTitle.Should().Be("CTO");
        contact.CreatedAt.Should().Be(now);
        contact.LastModifiedAt.Should().Be(now.AddHours(1));

        contact.CustomFields["tier"].Should().Be("Premium");
        contact.CustomFields["score"].Should().Be("99.5");
        contact.CustomFields["renewed"].Should().Contain("2026-01-01");
        contact.CustomFields["active"].Should().Be("true");
    }

    [Fact]
    public async Task Handle_WhenElasticsearchFails_FallsBackToCosmosDb()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var contact = new Contact(tenantId, new EmailAddress("user@example.com"), "John", "Doe");
        _dbContext.Contacts.Add(contact);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var esClient = Substitute.For<ElasticsearchClient>();
        // Mock Elasticsearch to throw an exception to exercise fallback
        esClient.SearchAsync<ContactSearchDocument>(
                Arg.Any<Action<SearchRequestDescriptor<ContactSearchDocument>>>(),
                Arg.Any<CancellationToken>())
            .Returns<Task<SearchResponse<ContactSearchDocument>>>(_ => throw new HttpRequestException("Elasticsearch unavailable"));

        var handler = new ListContactsQueryHandler(esClient, _dbContext, NullLogger<ListContactsQueryHandler>.Instance);
        var query = new ListContactsQuery(tenantId, 1, 10);

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.TotalCount.Should().Be(1);
        result.Items.Should().HaveCount(1);
        result.Items.First().Email.Value.Should().Be("user@example.com");
    }
}
