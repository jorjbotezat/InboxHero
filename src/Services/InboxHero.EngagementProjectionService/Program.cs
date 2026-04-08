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
    return resolver;
});

// Authentication & Authorization
builder.Services.AddInboxHeroAuth(builder.Configuration);
builder.Services.AddTenantContext();

builder.Services.AddOpenApi();

builder.Services.AddKafkaEventsHandler(
    builder.Configuration.GetConnectionString(ResourceNames.Kafka)!,
    groupId: "engagement-projection-analytics-events",
    topicName: TopicNames.AnalyticsEvents);

var app = builder.Build();

app.MapDefaultEndpoints();

app.UseAuthentication();
app.UseTenantContext();
app.UseAuthorization();

await app.EnsureElasticsearchIndexesAsync();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.Run();
