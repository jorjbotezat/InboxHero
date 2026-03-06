using InboxHero.SegmentationService;
using InboxHero.SegmentationService.Grpc.Services;
using InboxHero.SegmentationService.Infrastructure;
using InboxHero.SegmentationService.Serialization;
using InboxHero.Shared.Aspire;
using InboxHero.Shared.Contracts.Serialization;
using InboxHero.Shared.Ef;
using InboxHero.Shared.Kafka;
using InboxHero.Shared.Outbox;

using Microsoft.Azure.Cosmos;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Add(SegmentationServiceJsonContext.Default);
    options.SerializerOptions.TypeInfoResolverChain.Add(SharedContractsJsonContext.Default);
});

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

builder.Services.AddDbContextPool<SegmentationServiceDbContext>((sp, options) =>
{
    options.UseCosmos(builder.Configuration.GetConnectionString(ResourceNames.SegmentationDb)!, ResourceNames.CosmosDatabase.Segmentation, op =>
    {
        op.ConnectionMode(ConnectionMode.Gateway);
        op.LimitToEndpoint(true);
    });
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

builder.Services.AddEndpoints(typeof(ISegmentationServiceApiMarker));
builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(ISegmentationServiceApiMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

// Domain service for Elasticsearch search coordination
builder.Services.AddScoped<ISegmentSearchService, SegmentSearchService>();

// Register Elasticsearch query strategies
var strategyType = typeof(ICriteriaQueryStrategy);

strategyType.Assembly.GetTypes()
    .Where(t => strategyType.IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract)
    .ToList()
    .ForEach(t => builder.Services.AddSingleton(strategyType, t));

builder.Services.AddSingleton<CriteriaQueryStrategyResolver>();
builder.Services.AddSingleton<ElasticQueryFactory>();

builder.AddElasticsearchClient("elasticsearch");

builder.AddKafkaConsumer<string, string>(ResourceNames.Kafka, b =>
{
    b.Config.GroupId = "segmentation-contact-events-consumer";
});

// Second consumer for segment domain events (keyed to avoid conflicting with the contact-events consumer).
builder.AddKeyedKafkaConsumer<string, string>("segment-events-consumer", settings =>
{
    settings.ConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka);
    settings.Config.GroupId = "segment-events-consumer";
});

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka);

builder.Services.AddSingleton(_ =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.RegisterFromAssembly(typeof(ISegmentationServiceApiMarker).Assembly);
    return resolver;
});

// Consumer: contact-events (default IConsumer)
builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp, TopicNames.ContactEvents));

// Consumer: segment-events (keyed IConsumer)
builder.Services.AddHostedService(sp =>
{
    var segmentConsumer = sp.GetRequiredKeyedService<Confluent.Kafka.IConsumer<string, string>>("segment-events-consumer");
    return ActivatorUtilities.CreateInstance<KafkaEventsHandler>(
        sp,
        segmentConsumer,
        TopicNames.SegmentEvents);
});

builder.Services.AddOpenApi();

builder.Services.AddGrpc();

var app = builder.Build();

app.MapDefaultEndpoints();
app.MapEndpoints();
app.MapGrpcService<SegmentContactsGrpcService>();
app.MapGrpcService<GetSegmentGrpcService>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<SegmentationServiceDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    logger.LogInformation("Ensuring Cosmos DB database and 'Segments' container are created...");
    try
    {
        await dbContext.Database.EnsureCreatedAsync();
        logger.LogInformation("Cosmos DB database and 'Segments' container ensured successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error ensuring Cosmos DB database / 'Segments' container.");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.Run();
