using FluentAssertions;
using Xunit;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Analytics;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Elastic.Clients.Elasticsearch;
using InboxHero.EngagementProjectionService.EventHandlers;

namespace InboxHero.EngagementProjectionService.Tests;

public class AnalyticsEventIngestedHandlerTests
{
    private readonly ElasticsearchClient _esClient;
    private readonly ILogger<AnalyticsEventIngestedHandler> _logger;
    private readonly AnalyticsEventIngestedHandler _handler;

    public AnalyticsEventIngestedHandlerTests()
    {
        _esClient = Substitute.For<ElasticsearchClient>();
        _logger = Substitute.For<ILogger<AnalyticsEventIngestedHandler>>();
        _handler = new AnalyticsEventIngestedHandler(_esClient, _logger);
    }

    [Fact]
    public async Task Handle_EmailOpened_ShouldCallUpdateAsyncForBothIndexes()
    {
        // Arrange
        var @event = new AnalyticsEventIngested(
            Id: "test-id",
            EventType: AnalyticsEventType.EmailOpened,
            CampaignId: Guid.NewGuid(),
            ContactId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            Timestamp: DateTimeOffset.UtcNow,
            LinkId: null,
            Url: null,
            UserAgent: "Mozilla/5.0",
            IpHash: "hashed-ip"
        );

        _esClient.UpdateAsync<object, object>(Arg.Any<IndexName>(), Arg.Any<Id>(), Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(), Arg.Any<CancellationToken>())
            .Returns(new UpdateResponse<object>());

        // Act
        await _handler.Handle(@event, CancellationToken.None);

        // Assert
        // 1. Granular index update
        await _esClient.Received().UpdateAsync<object, object>(
            ResourceNames.ElasticsearchIndex.ContactCampaignInteractions,
            Arg.Any<Id>(),
            Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
            Arg.Any<CancellationToken>());

        // 2. Campaign list update
        await _esClient.Received().UpdateAsync<object, object>(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            Arg.Is<Id>(id => id.ToString() == @event.CampaignId.ToString()),
            Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_LinkClicked_ShouldCallIndexAndUpdateAsync()
    {
        // Arrange
        var @event = new AnalyticsEventIngested(
            Id: "test-id",
            EventType: AnalyticsEventType.LinkClicked,
            CampaignId: Guid.NewGuid(),
            ContactId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            Timestamp: DateTimeOffset.UtcNow,
            LinkId: Guid.NewGuid(),
            Url: "https://example.com",
            UserAgent: "Mozilla/5.0",
            IpHash: "hashed-ip"
        );

        _esClient.IndexAsync(Arg.Any<object>(), Arg.Any<Action<IndexRequestDescriptor<object>>>(), Arg.Any<CancellationToken>())
            .Returns(new IndexResponse());

        _esClient.UpdateAsync<object, object>(Arg.Any<IndexName>(), Arg.Any<Id>(), Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(), Arg.Any<CancellationToken>())
            .Returns(new UpdateResponse<object>());

        // Act
        await _handler.Handle(@event, CancellationToken.None);

        // Assert
        // 1. Granular click index
        await _esClient.Received().IndexAsync(
            Arg.Any<object>(),
            Arg.Any<Action<IndexRequestDescriptor<object>>>(),
            Arg.Any<CancellationToken>());

        // 2. Campaign list update
        await _esClient.Received().UpdateAsync<object, object>(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            Arg.Is<Id>(id => id.ToString() == @event.CampaignId.ToString()),
            Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
            Arg.Any<CancellationToken>());
    }
}
