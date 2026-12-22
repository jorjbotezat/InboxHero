namespace InboxHero.AnalyticsService.Tests.Grpc;

public sealed class JourneyEngagementGrpcServiceTests
{
    [Fact]
    public async Task CheckContactsEngagement_FiltersByCheckTypeAndOptionalLinkId()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AnalyticsDbContext(options);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactOpened = Guid.NewGuid();
        var contactClicked = Guid.NewGuid();
        var linkId = Guid.NewGuid();

        db.AnalyticsEvents.AddRange(
            new AnalyticsEvent
            {
                Id = "1",
                TenantId = tenantId,
                CampaignId = campaignId,
                ContactId = contactOpened,
                EventType = AnalyticsEventType.EmailOpened,
                Timestamp = DateTimeOffset.UtcNow
            },
            new AnalyticsEvent
            {
                Id = "2",
                TenantId = tenantId,
                CampaignId = campaignId,
                ContactId = contactClicked,
                EventType = AnalyticsEventType.LinkClicked,
                LinkId = linkId,
                Timestamp = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = new JourneyEngagementGrpcService(db, NullLogger<JourneyEngagementGrpcService>.Instance);
        var context = Substitute.For<ServerCallContext>();

        var openResult = await service.CheckContactsEngagement(
            new CheckContactsEngagementRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = campaignId.ToString(),
                ContactIds = { contactOpened.ToString(), contactClicked.ToString() },
                CheckType = EngagementCheckType.EmailOpened
            },
            context);
        openResult.MatchedContactIds.Should().ContainSingle().Which.Should().Be(contactOpened.ToString());

        var specificLinkResult = await service.CheckContactsEngagement(
            new CheckContactsEngagementRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = campaignId.ToString(),
                ContactIds = { contactOpened.ToString(), contactClicked.ToString() },
                CheckType = EngagementCheckType.SpecificLinkClicked,
                LinkId = linkId.ToString()
            },
            context);
        specificLinkResult.MatchedContactIds.Should().ContainSingle().Which.Should().Be(contactClicked.ToString());
    }

    [Fact]
    public async Task StreamDeliveredCampaignContacts_StreamsDistinctEmailSentContacts()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AnalyticsDbContext(options);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var delivered1 = Guid.NewGuid();
        var delivered2 = Guid.NewGuid();
        var failed = Guid.NewGuid();

        db.AnalyticsEvents.AddRange(
            new AnalyticsEvent { Id = "s1", TenantId = tenantId, CampaignId = campaignId, ContactId = delivered1, EventType = AnalyticsEventType.EmailSent, Timestamp = DateTimeOffset.UtcNow },
            new AnalyticsEvent { Id = "s1b", TenantId = tenantId, CampaignId = campaignId, ContactId = delivered1, EventType = AnalyticsEventType.EmailSent, Timestamp = DateTimeOffset.UtcNow },
            new AnalyticsEvent { Id = "s2", TenantId = tenantId, CampaignId = campaignId, ContactId = delivered2, EventType = AnalyticsEventType.EmailSent, Timestamp = DateTimeOffset.UtcNow },
            new AnalyticsEvent { Id = "f1", TenantId = tenantId, CampaignId = campaignId, ContactId = failed, EventType = AnalyticsEventType.EmailFailed, Timestamp = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var service = new JourneyEngagementGrpcService(db, NullLogger<JourneyEngagementGrpcService>.Instance);
        var stream = new CollectingStreamWriter<DeliveredCampaignContactItem>();
        var context = Substitute.For<ServerCallContext>();

        await service.StreamDeliveredCampaignContacts(
            new StreamDeliveredCampaignContactsRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = campaignId.ToString()
            },
            stream,
            context);

        stream.Items.Select(i => i.ContactId).Should().BeEquivalentTo(delivered1.ToString(), delivered2.ToString());
    }

    [Fact]
    public async Task EmailSentEventHandler_WithJourneyEnrollmentId_AllowsReEnrollmentAndUpsertsRecipient()
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AnalyticsDbContext(options);

        var handler = new EmailSentEventHandler(db, NullLogger<EmailSentEventHandler>.Instance);
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var enrollment1 = Guid.NewGuid();
        var enrollment2 = Guid.NewGuid();

        await handler.Handle(
            new EmailSentEvent(campaignId, tenantId, contactId, DateTime.UtcNow, enrollment1),
            TestContext.Current.CancellationToken);
        await handler.Handle(
            new EmailSentEvent(campaignId, tenantId, contactId, DateTime.UtcNow, enrollment2),
            TestContext.Current.CancellationToken);

        var events = await db.AnalyticsEvents.ToListAsync(TestContext.Current.CancellationToken);
        events.Should().HaveCount(2);

        var recipients = await db.CampaignRecipients.ToListAsync(TestContext.Current.CancellationToken);
        recipients.Should().ContainSingle(r => r.CampaignId == campaignId && r.ContactId == contactId);
    }

    private sealed class CollectingStreamWriter<T> : IServerStreamWriter<T>
    {
        public List<T> Items { get; } = [];
        public WriteOptions? WriteOptions { get; set; }

        public Task WriteAsync(T message)
        {
            Items.Add(message);
            return Task.CompletedTask;
        }
    }
}
