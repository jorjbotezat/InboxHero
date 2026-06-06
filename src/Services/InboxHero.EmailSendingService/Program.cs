using Akka.Hosting;
using Confluent.Kafka;
using InboxHero.EmailSendingService.Grpc.Protos.EmailTemplate;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.AddRedisClient(ResourceNames.Redis);

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.GroupId = "email-sending-consumer";
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    // Batch up to 5ms worth of produce calls before flushing.
    // At pool=50 / ~3,000 events per second this yields ~15 events per batch,
    // cutting produce requests by ~15× with negligible latency impact.
    settings.Config.LingerMs = 5;
    settings.Config.BatchNumMessages = 1000;
    settings.Config.CompressionType = CompressionType.Lz4;
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IEmailSendingServiceMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<CampaignStartedDomainEvent>();
    resolver.Register<CampaignPausedDomainEvent>();
    resolver.Register<CampaignResumedDomainEvent>();
    resolver.Register<CampaignCancelledDomainEvent>();
    resolver.Register<JourneyEmailTriggeredEvent>();
    return resolver;
});

builder.Services.Configure<EmailSendingSettings>(builder.Configuration.GetSection("EmailSending"));
builder.Services.AddSingleton<TrackingUrlSigner>();
builder.Services.AddSingleton<IRedisContactRepository, RedisContactRepository>();
builder.Services.AddSingleton<TemplateFieldReplacer>();
builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddSingleton<IValidateOptions<SmtpSettings>, SmtpSettingsValidator>();
builder.Services.AddSingleton<IEmailEventPublisher, KafkaEmailEventPublisher>();

builder.Services.AddKafkaEventsHandler(TopicNames.CampaignEvents);
builder.Services.AddKafkaEventsHandler(
    builder.Configuration.GetConnectionString(ResourceNames.Kafka)!,
    groupId: "email-journey-events-consumer",
    topicName: TopicNames.JourneyEvents);

builder.Services.AddAkka("EmailSendingSystem", akkaBuilder =>
{
    akkaBuilder.WithActors((system, registry, resolver) =>
    {
        var tenantCoordinator = system.ActorOf(
            resolver.Props<TenantCoordinatorActor>(),
            "tenant-coordinator");
        registry.Register<TenantCoordinatorActor>(tenantCoordinator);

        var journeyEmailSender = system.ActorOf(
            resolver.Props<EmailSenderActor>(),
            "journey-email-sender");
        registry.Register<EmailSenderActor>(journeyEmailSender);
    });
});

builder.Services.AddGrpcClient<GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.EmailTemplateService}"));

// Shared circuit breaker — tracks SMTP server health across all EmailSenderActor instances.
// maxFailures=10: allows ~20% of the pool (50 actors) to fail before declaring the server
// unhealthy. The original value of 5 was too aggressive for a pool this size — a single
// brief Mailpit restart would trip it and halt all sends for the 60s resetTimeout.
// Intentionally shared: this service targets a single SMTP server. If multiple SMTP
// endpoints are introduced, each should get its own CircuitBreaker instance.
// Registered after AddAkka so the ActorSystem is available in the factory.
builder.Services.AddSingleton(sp =>
{
    var system = sp.GetRequiredService<ActorSystem>();
    return new Akka.Pattern.CircuitBreaker(
        system.Scheduler,
        maxFailures: 10,
        callTimeout: TimeSpan.FromSeconds(30),
        resetTimeout: TimeSpan.FromSeconds(60));
});

var app = builder.Build();

app.MapDefaultEndpoints();

app.Run();
