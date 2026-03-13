namespace InboxHero.CampaignService.EventHandlers;

// These domain events are published by CampaignService to the campaigns-events Kafka topic
// for other services (AnalyticsService, EmailSendingService) to consume.
// CampaignService also subscribes to the same topic via KafkaEventsHandler, so it receives
// its own events back. OutboxEventTypeResolver.RegisterFromAssembly registers every DomainEvent
// in this assembly, which means KafkaEventsHandler will try to dispatch all of them via MediatR.
// These no-op handlers satisfy MediatR without performing any work.

public sealed class CampaignCreatedPassthroughHandler
    : IRequestHandler<CampaignCreatedDomainEvent>
{
    public Task Handle(CampaignCreatedDomainEvent request, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed class CampaignScheduledPassthroughHandler
    : IRequestHandler<CampaignScheduledDomainEvent>
{
    public Task Handle(CampaignScheduledDomainEvent request, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed class CampaignPausedPassthroughHandler
    : IRequestHandler<CampaignPausedDomainEvent>
{
    public Task Handle(CampaignPausedDomainEvent request, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed class CampaignResumedPassthroughHandler
    : IRequestHandler<CampaignResumedDomainEvent>
{
    public Task Handle(CampaignResumedDomainEvent request, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed class CampaignCompletedPassthroughHandler
    : IRequestHandler<CampaignCompletedDomainEvent>
{
    public Task Handle(CampaignCompletedDomainEvent request, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed class CampaignCancelledPassthroughHandler
    : IRequestHandler<CampaignCancelledDomainEvent>
{
    public Task Handle(CampaignCancelledDomainEvent request, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed class CampaignFailedPassthroughHandler
    : IRequestHandler<CampaignFailedDomainEvent>
{
    public Task Handle(CampaignFailedDomainEvent request, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed class CampaignStartedPassthroughHandler
    : IRequestHandler<CampaignStartedDomainEvent>
{
    public Task Handle(CampaignStartedDomainEvent request, CancellationToken cancellationToken)
        => Task.CompletedTask;
}
