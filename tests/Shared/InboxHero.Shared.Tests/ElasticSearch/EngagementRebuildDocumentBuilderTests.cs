namespace InboxHero.Shared.Tests.ElasticSearch;

public sealed class EngagementRebuildDocumentBuilderTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid CampaignId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid ContactA = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid ContactB = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Link1 = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Link2 = Guid.Parse("20000000-0000-0000-0000-000000000002");

    [Fact]
    public void FormatInteractionId_UsesNoHyphensGuidFormat()
    {
        var id = EngagementRebuildDocumentBuilder.FormatInteractionId(TenantId, ContactA, CampaignId);

        id.Should().Be($"{TenantId:N}:{ContactA:N}:{CampaignId:N}");
    }

    [Fact]
    public void FormatLinkLookupId_UsesNoHyphensGuidFormat()
    {
        var id = EngagementRebuildDocumentBuilder.FormatLinkLookupId(CampaignId, Link1);

        id.Should().Be($"{CampaignId:N}:{Link1:N}");
    }

    [Fact]
    public void BuildInteractions_AggregatesEmailOpenedEventsByTenantContactCampaign()
    {
        var earlier = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var later = new DateTimeOffset(2026, 6, 1, 12, 30, 0, TimeSpan.Zero);
        var events = new EngagementRebuildEvent[]
        {
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.EmailOpenedEventType, null, null, earlier),
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.EmailOpenedEventType, null, null, later),
            new(TenantId, ContactB, CampaignId, EngagementRebuildDocumentBuilder.EmailSentEventType, null, null, later),
            new(TenantId, ContactB, CampaignId, EngagementRebuildDocumentBuilder.LinkClickedEventType, Link1, "https://example.com", later)
        };

        var result = EngagementRebuildDocumentBuilder.BuildInteractions(events);

        result.Should().ContainSingle();
        var (id, doc) = result[0];
        id.Should().Be($"{TenantId:N}:{ContactA:N}:{CampaignId:N}");
        doc.TenantId.Should().Be(TenantId);
        doc.ContactId.Should().Be(ContactA);
        doc.CampaignId.Should().Be(CampaignId);
        doc.OpenCount.Should().Be(2);
        doc.LastOpenedAt.Should().Be(later);
    }

    [Fact]
    public void BuildInteractions_ReturnsEmpty_WhenNoEmailOpenedEventsExist()
    {
        var timestamp = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var events = new EngagementRebuildEvent[]
        {
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.EmailSentEventType, null, null, timestamp)
        };

        var result = EngagementRebuildDocumentBuilder.BuildInteractions(events);

        result.Should().BeEmpty();
    }

    [Fact]
    public void BuildCampaignLookupDocuments_BuildsCampaignAndPerLinkDocsWithDFormattedContactIds()
    {
        var timestamp = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var events = new EngagementRebuildEvent[]
        {
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.EmailSentEventType, null, null, timestamp),
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.EmailSentEventType, null, null, timestamp.AddMinutes(1)),
            new(TenantId, ContactB, CampaignId, EngagementRebuildDocumentBuilder.EmailFailedEventType, null, null, timestamp),
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.EmailOpenedEventType, null, null, timestamp),
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.LinkClickedEventType, Link1, "https://example.com/1", timestamp),
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.LinkClickedEventType, Link1, "https://example.com/1", timestamp.AddMinutes(2)),
            new(TenantId, ContactB, CampaignId, EngagementRebuildDocumentBuilder.LinkClickedEventType, Link2, "https://example.com/2", timestamp),
            new(TenantId, ContactB, CampaignId, EngagementRebuildDocumentBuilder.LinkClickedEventType, null, "https://example.com/no-link-id", timestamp)
        };

        var result = EngagementRebuildDocumentBuilder.BuildCampaignLookupDocuments(CampaignId, events);

        result.Should().HaveCount(3);

        var (campaignDocId, campaignDoc) = result[0];
        campaignDocId.Should().Be(CampaignId.ToString("N"));
        campaignDoc.SentIds.Should().Equal(ContactA.ToString("D"));
        campaignDoc.FailedIds.Should().Equal(ContactB.ToString("D"));
        campaignDoc.OpenerIds.Should().Equal(ContactA.ToString("D"));
        campaignDoc.ClickerIds.Should().BeEquivalentTo(ContactA.ToString("D"), ContactB.ToString("D"));

        var link1Entry = result.Single(item => item.Id == $"{CampaignId:N}:{Link1:N}");
        link1Entry.Document.SentIds.Should().BeEmpty();
        link1Entry.Document.FailedIds.Should().BeEmpty();
        link1Entry.Document.OpenerIds.Should().BeEmpty();
        link1Entry.Document.ClickerIds.Should().Equal(ContactA.ToString("D"));

        var link2Entry = result.Single(item => item.Id == $"{CampaignId:N}:{Link2:N}");
        link2Entry.Document.ClickerIds.Should().Equal(ContactB.ToString("D"));
    }

    [Fact]
    public void BuildCampaignLookupDocuments_ReturnsOnlyEmptyCampaignDoc_WhenEventsEmpty()
    {
        var result = EngagementRebuildDocumentBuilder.BuildCampaignLookupDocuments(CampaignId, []);

        result.Should().ContainSingle();
        var (id, doc) = result[0];
        id.Should().Be(CampaignId.ToString("N"));
        doc.SentIds.Should().BeEmpty();
        doc.FailedIds.Should().BeEmpty();
        doc.OpenerIds.Should().BeEmpty();
        doc.ClickerIds.Should().BeEmpty();
    }

    [Fact]
    public void BuildLinkClicks_ProjectsOnlyLinkClickedEventsIncludingNullableLinkId()
    {
        var t1 = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 6, 1, 10, 5, 0, TimeSpan.Zero);
        var events = new EngagementRebuildEvent[]
        {
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.EmailOpenedEventType, null, null, t1),
            new(TenantId, ContactA, CampaignId, EngagementRebuildDocumentBuilder.LinkClickedEventType, Link1, "https://example.com/1", t1),
            new(TenantId, ContactB, CampaignId, EngagementRebuildDocumentBuilder.LinkClickedEventType, null, "https://example.com/2", t2)
        };

        var result = EngagementRebuildDocumentBuilder.BuildLinkClicks(events);

        result.Should().HaveCount(2);
        result[0].Should().Be(new EngagementRebuildLinkClickDocument(TenantId, ContactA, CampaignId, Link1, "https://example.com/1", t1));
        result[1].Should().Be(new EngagementRebuildLinkClickDocument(TenantId, ContactB, CampaignId, null, "https://example.com/2", t2));
    }

    [Fact]
    public void Documents_SerializeWithExpectedCamelCaseJsonPropertyNames()
    {
        var timestamp = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

        var lookupJson = JsonSerializer.Serialize(new CampaignEngagementLookupDocument(
            [ContactA.ToString("D")], [], [], []));
        lookupJson.Should().Contain("\"sentIds\"").And.Contain("\"failedIds\"").And.Contain("\"openerIds\"").And.Contain("\"clickerIds\"");

        var interactionJson = JsonSerializer.Serialize(new EngagementRebuildInteractionDocument(
            TenantId, ContactA, CampaignId, 3, timestamp));
        interactionJson.Should().Contain("\"tenantId\"").And.Contain("\"contactId\"").And.Contain("\"campaignId\"")
            .And.Contain("\"openCount\"").And.Contain("\"lastOpenedAt\"");

        var clickJson = JsonSerializer.Serialize(new EngagementRebuildLinkClickDocument(
            TenantId, ContactA, CampaignId, Link1, "https://example.com", timestamp));
        clickJson.Should().Contain("\"tenantId\"").And.Contain("\"contactId\"").And.Contain("\"campaignId\"")
            .And.Contain("\"linkId\"").And.Contain("\"url\"").And.Contain("\"timestamp\"");
    }
}
