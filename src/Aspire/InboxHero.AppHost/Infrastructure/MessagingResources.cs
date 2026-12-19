namespace InboxHero.AppHost.Infrastructure;

public sealed record MessagingResources(
    IResourceBuilder<KafkaServerResource> Kafka);
