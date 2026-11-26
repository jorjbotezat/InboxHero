using System.Text.Json;
using Elastic.Clients.Elasticsearch;
using FluentAssertions;
using InboxHero.EngagementProjectionService.EventHandlers;
using InboxHero.EngagementProjectionService.Infrastructure.Elasticsearch;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Analytics;
using NSubstitute;
using Xunit;

namespace InboxHero.EngagementProjectionService.Tests;

public class AnalyticsEventIngestedHandlerTests
{
    private readonly IEngagementElasticsearchWriter _esWriter;
    private readonly AnalyticsEventIngestedHandler _handler;

    public AnalyticsEventIngestedHandlerTests()
    {
        _esWriter = Substitute.For<IEngagementElasticsearchWriter>();
        _handler = new AnalyticsEventIngestedHandler(_esWriter);
    }

    [Fact]
    public async Task Handle_EmailOpened_ShouldCallUpdateAsyncForBothIndexes_WithHyphenatedContactIdAndAllArrays()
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
            IpHash: "hashed-ip");

        Action<UpdateRequestDescriptor<object, object>>? capturedConfigure = null;
        await _esWriter.UpdateAsync(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            Arg.Is<Id>(id => id!.ToString() == @event.CampaignId.ToString("N")),
            Arg.Do<Action<UpdateRequestDescriptor<object, object>>>(c => capturedConfigure = c),
            Arg.Any<CancellationToken>());

        // Act
        await _handler.Handle(@event, CancellationToken.None);

        // Assert
        await _esWriter.Received().UpdateAsync(
            ResourceNames.ElasticsearchIndex.ContactCampaignInteractions,
            Arg.Any<Id>(),
            Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
            Arg.Any<CancellationToken>());

        await _esWriter.Received(1).UpdateAsync(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            Arg.Is<Id>(id => id!.ToString() == @event.CampaignId.ToString("N")),
            Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
            Arg.Any<CancellationToken>());

        capturedConfigure.Should().NotBeNull();
        using var json = SerializeDescriptor(@event.CampaignId.ToString("N"), capturedConfigure!);
        var upsert = json.RootElement.GetProperty("upsert");
        upsert.GetProperty("sentIds").EnumerateArray().Should().BeEmpty();
        upsert.GetProperty("failedIds").EnumerateArray().Should().BeEmpty();
        upsert.GetProperty("openerIds").EnumerateArray().Select(e => e.GetString()).Should().Equal(@event.ContactId.ToString("D"));
        upsert.GetProperty("clickerIds").EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_LinkClicked_WithLinkId_ShouldUpdateCampaignAndPerLinkEngagementDocs()
    {
        // Arrange
        var linkId = Guid.NewGuid();
        var @event = new AnalyticsEventIngested(
            Id: "test-id",
            EventType: AnalyticsEventType.LinkClicked,
            CampaignId: Guid.NewGuid(),
            ContactId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            Timestamp: DateTimeOffset.UtcNow,
            LinkId: linkId,
            Url: "https://example.com",
            UserAgent: "Mozilla/5.0",
            IpHash: "hashed-ip");

        var expectedCampaignDocId = @event.CampaignId.ToString("N");
        var expectedLinkDocId = $"{@event.CampaignId:N}:{linkId:N}";
        var capturedDocs = new Dictionary<string, JsonDocument>();

        _esWriter.When(x => x.UpdateAsync(
                ResourceNames.ElasticsearchIndex.CampaignEngagements,
                Arg.Any<Id>(),
                Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
                Arg.Any<CancellationToken>()))
            .Do(call =>
            {
                var id = call.ArgAt<Id>(1).ToString()!;
                var configure = call.ArgAt<Action<UpdateRequestDescriptor<object, object>>>(2);
                capturedDocs[id] = SerializeDescriptor(id, configure);
            });

        // Act
        await _handler.Handle(@event, CancellationToken.None);

        // Assert
        await _esWriter.Received(1).IndexAsync(
            Arg.Any<object>(),
            Arg.Any<Action<IndexRequestDescriptor<object>>>(),
            Arg.Any<CancellationToken>());

        capturedDocs.Keys.Should().BeEquivalentTo([expectedCampaignDocId, expectedLinkDocId]);
        foreach (var doc in capturedDocs.Values)
        {
            using (doc)
            {
                var upsert = doc.RootElement.GetProperty("upsert");
                upsert.GetProperty("sentIds").EnumerateArray().Should().BeEmpty();
                upsert.GetProperty("failedIds").EnumerateArray().Should().BeEmpty();
                upsert.GetProperty("openerIds").EnumerateArray().Should().BeEmpty();
                upsert.GetProperty("clickerIds").EnumerateArray().Select(e => e.GetString()).Should().Equal(@event.ContactId.ToString("D"));
            }
        }
    }

    [Fact]
    public async Task Handle_LinkClicked_WithoutLinkId_ShouldUpdateOnlyCampaignEngagementDoc()
    {
        // Arrange
        var @event = new AnalyticsEventIngested(
            Id: "test-id",
            EventType: AnalyticsEventType.LinkClicked,
            CampaignId: Guid.NewGuid(),
            ContactId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            Timestamp: DateTimeOffset.UtcNow,
            LinkId: null,
            Url: "https://example.com",
            UserAgent: "Mozilla/5.0",
            IpHash: "hashed-ip");

        // Act
        await _handler.Handle(@event, CancellationToken.None);

        // Assert
        await _esWriter.Received(1).UpdateAsync(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            Arg.Is<Id>(id => id!.ToString() == @event.CampaignId.ToString("N")),
            Arg.Any<Action<UpdateRequestDescriptor<object, object>>>(),
            Arg.Any<CancellationToken>());
    }

    private static JsonDocument SerializeDescriptor(string docId, Action<UpdateRequestDescriptor<object, object>> configure)
    {
        var descriptor = new UpdateRequestDescriptor<object, object>(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            docId);
        configure(descriptor);
        UpdateRequest<object, object> request = descriptor;

        var client = new ElasticsearchClient(new Uri("http://localhost:9200"));
        using var stream = new MemoryStream();
        client.RequestResponseSerializer.Serialize(request, stream);
        stream.Position = 0;
        return JsonDocument.Parse(stream);
    }
}
