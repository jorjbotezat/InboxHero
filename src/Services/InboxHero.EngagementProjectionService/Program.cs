var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.AddElasticsearchClient(ResourceNames.Elasticsearch);
builder.Services.AddElasticsearchIndexes(typeof(IEngagementProjectionServiceMarker));

builder.Services.AddGrpcClient<EngagementExport.EngagementExportClient>(o =>
{
    o.Address = new($"https://{ResourceNames.Services.AnalyticsService}");
});

builder.Services.AddMediatR(config =>
{
    config.RegisterServicesFromAssembly(typeof(IEngagementProjectionServiceMarker).Assembly);
    config.Lifetime = ServiceLifetime.Scoped;
});

builder.Services.AddSingleton(sp =>
{
    var resolver = new OutboxEventTypeResolver();
    resolver.Register<AnalyticsEventIngested>();
    return resolver;
});

builder.Services.AddOpenApi();

builder.Services.AddKafkaEventsHandler(
    builder.Configuration.GetConnectionString(ResourceNames.Kafka)!,
    groupId: "engagement-projection-analytics-events",
    topicName: TopicNames.AnalyticsEvents);

var app = builder.Build();

app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    await app.EnsureElasticsearchIndexesAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.Run();
