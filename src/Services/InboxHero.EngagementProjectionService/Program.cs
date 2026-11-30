var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.AddElasticsearchClient(ResourceNames.Elasticsearch);
builder.Services.AddElasticsearchIndexes(typeof(IEngagementProjectionServiceMarker));

builder.Services.AddSingleton<IEngagementElasticsearchWriter, EngagementElasticsearchWriter>();

builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IEngagementProjectionServiceMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<AnalyticsEventIngested>();
    resolver.Register<EmailSentEvent>();
    resolver.Register<EmailFailedEvent>();
    return resolver;
});

builder.Services.AddOpenApi();

var kafkaConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka)!;

// Register high-throughput micro-batched Kafka consumer for AnalyticsEvents projection to Elasticsearch
builder.Services.AddSingleton<IHostedService>(sp =>
    new BatchEngagementProjectionConsumer(
        kafkaConnectionString,
        groupId: "engagement-projection-analytics-events",
        topicName: TopicNames.AnalyticsEvents,
        sp.GetRequiredService<ElasticsearchClient>(),
        sp.GetRequiredService<ILogger<BatchEngagementProjectionConsumer>>(),
        sp.GetService<Confluent.Kafka.IProducer<string, string>>()));

// Register high-throughput micro-batched Kafka consumer for EmailEvents projection to Elasticsearch
builder.Services.AddSingleton<IHostedService>(sp =>
    new BatchEngagementProjectionConsumer(
        kafkaConnectionString,
        groupId: "engagement-projection-email-events",
        topicName: TopicNames.EmailEvents,
        sp.GetRequiredService<ElasticsearchClient>(),
        sp.GetRequiredService<ILogger<BatchEngagementProjectionConsumer>>(),
        sp.GetService<Confluent.Kafka.IProducer<string, string>>()));

var app = builder.Build();

app.MapDefaultEndpoints();

await app.EnsureElasticsearchIndexesAsync();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

await app.RunAsync();
