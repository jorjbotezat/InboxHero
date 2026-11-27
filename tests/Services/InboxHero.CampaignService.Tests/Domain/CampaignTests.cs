using FluentAssertions;

using InboxHero.CampaignService.Domain;
using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.Shared.Exceptions;

using Xunit;

namespace InboxHero.CampaignService.Tests.Domain;

public sealed class CampaignTests
{
    [Fact]
    public void Constructor_InitializesDraftCampaign_CacheKeys_AndCreatedEvent()
    {
        var tenantId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();

        var campaign = new Campaign(
            tenantId,
            "Spring Launch",
            templateId,
            segmentId,
            "InboxHero",
            "hello@inboxhero.io",
            "Big News!");

        campaign.TenantId.Should().Be(tenantId);
        campaign.Name.Should().Be("Spring Launch");
        campaign.TemplateId.Should().Be(templateId);
        campaign.SegmentId.Should().Be(segmentId);
        campaign.FromName.Should().Be("InboxHero");
        campaign.FromEmail.Should().Be("hello@inboxhero.io");
        campaign.Subject.Should().Be("Big News!");
        campaign.Status.Should().Be(CampaignStatus.Draft);
        campaign.CacheContactsKey.Should().Be($"campaign:contacts:{tenantId}:{campaign.Id}");
        campaign.CachePendingContactsKey.Should().Be($"campaign:contacts:pending:{tenantId}:{campaign.Id}");
        campaign.CacheHtmlTemplateKey.Should().Be($"campaign:htmltemplate:{tenantId}:{campaign.Id}");
        campaign.CacheMetadataKey.Should().Be($"campaign:metadata:{tenantId}:{campaign.Id}");
        campaign.CacheLinksKey.Should().Be($"campaign:links:{tenantId}:{campaign.Id}");
        campaign.CacheSegmentationKey.Should().Be($"campaign:segmentation:{tenantId}:{segmentId}");
        campaign.DomainEvents.Should().ContainSingle(e => e is CampaignCreatedDomainEvent);
    }

    [Fact]
    public void Schedule_DraftWithFutureDate_TransitionsToScheduledAndAddsEvent()
    {
        var campaign = CreateDraft();
        var scheduledAt = DateTime.UtcNow.AddHours(2);

        campaign.Schedule(scheduledAt);

        campaign.Status.Should().Be(CampaignStatus.Scheduled);
        campaign.ScheduledAt.Should().Be(scheduledAt);
        campaign.LastModifiedAt.Should().NotBeNull();
        campaign.DomainEvents.OfType<CampaignScheduledDomainEvent>().Should().ContainSingle(e => e.ScheduledAt == scheduledAt);
    }

    [Fact]
    public void Schedule_PastDate_ThrowsBadRequestException()
    {
        var campaign = CreateDraft();

        var act = () => campaign.Schedule(DateTime.UtcNow.AddMinutes(-5));

        act.Should().Throw<BadRequestException>().WithMessage("*future*");
    }

    [Fact]
    public void Schedule_NonDraftCampaign_ThrowsBadRequestException()
    {
        var campaign = CreateDraft();
        campaign.Schedule(DateTime.UtcNow.AddHours(1));

        var act = () => campaign.Schedule(DateTime.UtcNow.AddHours(2));

        act.Should().Throw<BadRequestException>().WithMessage("*draft*");
    }

    [Fact]
    public void Lifecycle_Scheduled_Starting_Running_Paused_Resumed_Completed_RaisesExpectedEvents()
    {
        var campaign = CreateDraft();
        campaign.Schedule(DateTime.UtcNow.AddHours(1));

        campaign.Starting();
        campaign.Status.Should().Be(CampaignStatus.Starting);

        campaign.Start();
        campaign.Status.Should().Be(CampaignStatus.Running);
        campaign.DomainEvents.OfType<CampaignStartedDomainEvent>().Should().ContainSingle();

        campaign.Pause();
        campaign.Status.Should().Be(CampaignStatus.Paused);
        campaign.DomainEvents.OfType<CampaignPausedDomainEvent>().Should().ContainSingle();

        campaign.Resume();
        campaign.Status.Should().Be(CampaignStatus.Running);
        campaign.DomainEvents.OfType<CampaignResumedDomainEvent>().Should().ContainSingle();

        campaign.SetStats(100, 95, 5);
        campaign.TotalRecipients.Should().Be(100);
        campaign.EmailsSent.Should().Be(95);
        campaign.EmailsFailed.Should().Be(5);

        campaign.Complete();
        campaign.Status.Should().Be(CampaignStatus.Completed);
        campaign.CompletedAt.Should().NotBeNull();
        campaign.DomainEvents.OfType<CampaignCompletedDomainEvent>().Should().ContainSingle(e =>
            e.TotalRecipients == 100 && e.EmailsSent == 95 && e.EmailsFailed == 5);
    }

    [Fact]
    public void InvalidStateTransitions_ThrowBadRequestException()
    {
        var draft = CreateDraft();

        draft.Invoking(c => c.Starting()).Should().Throw<BadRequestException>();
        draft.Invoking(c => c.Start()).Should().Throw<BadRequestException>();
        draft.Invoking(c => c.Pause()).Should().Throw<BadRequestException>();
        draft.Invoking(c => c.Resume()).Should().Throw<BadRequestException>();
        draft.Invoking(c => c.Complete()).Should().Throw<BadRequestException>();
    }

    [Fact]
    public void Cancel_AllowedFromDraft_RejectedFromCancelledOrCompleted()
    {
        var draft = CreateDraft();
        draft.Cancel();
        draft.Status.Should().Be(CampaignStatus.Cancelled);
        draft.DomainEvents.OfType<CampaignCancelledDomainEvent>().Should().ContainSingle();
        draft.Invoking(c => c.Cancel()).Should().Throw<BadRequestException>();

        var completed = CreateDraft();
        completed.Schedule(DateTime.UtcNow.AddHours(1));
        completed.Starting();
        completed.Start();
        completed.Complete();
        completed.Invoking(c => c.Cancel()).Should().Throw<BadRequestException>();
    }

    [Fact]
    public void Failed_TransitionsToFailedAndAddsEvent()
    {
        var campaign = CreateDraft();

        campaign.Failed();

        campaign.Status.Should().Be(CampaignStatus.Failed);
        campaign.LastModifiedAt.Should().NotBeNull();
        campaign.DomainEvents.OfType<CampaignFailedDomainEvent>().Should().ContainSingle();
    }

    private static Campaign CreateDraft() =>
        new(
            Guid.NewGuid(),
            "Promo",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Team",
            "team@inboxhero.io",
            "Hello");
}
