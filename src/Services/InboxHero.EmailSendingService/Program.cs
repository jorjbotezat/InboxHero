using Akka.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.AddRedisClient(ResourceNames.Redis);

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.GroupId = "email-sending-consumer";
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka);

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
    resolver.RegisterFromAssembly(typeof(IEmailSendingServiceMarker).Assembly);
    return resolver;
});

builder.Services.AddSingleton<IRedisContactRepository, RedisContactRepository>();

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(sp, TopicNames.CampaignEvents));

// Akka.NET actor system — TenantCoordinatorActor wired in subsequent build steps
builder.Services.AddAkka("EmailSendingSystem", akkaBuilder => { });

var app = builder.Build();

app.MapDefaultEndpoints();

app.Run();
