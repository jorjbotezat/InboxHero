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

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.BrokerAddressFamily = BrokerAddressFamily.V4;
});

var kafkaConnectionString = builder.Configuration.GetConnectionString(ResourceNames.Kafka)!;
builder.Services.AddBatchProjectionConsumers(kafkaConnectionString);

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
