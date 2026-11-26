using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Azure.Functions.Worker.OpenTelemetry;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;

var builder = FunctionsApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.ConfigureFunctionsWebApplication();

builder.Services.AddOpenTelemetry()
    .UseFunctionsWorkerDefaults();

builder.AddKafkaProducer<string, string>("kafka", settings =>
{
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

builder.AddAzureCosmosClient("cosmos");
builder.AddElasticsearchClient("elasticsearch");

builder.Services.AddGrpcClient<InboxHero.AnalyticsService.Grpc.EngagementExport.EngagementExportClient>(o =>
{
    o.Address = new($"https://{InboxHero.Shared.Aspire.ResourceNames.Services.AnalyticsService}");
});

builder.Services.AddGrpcClient<InboxHero.ContactManagementApi.Grpc.ContactExport.ContactExportClient>(o =>
{
    o.Address = new($"https://{InboxHero.Shared.Aspire.ResourceNames.Services.ContactManagementService}");
});

await builder.Build().RunAsync();
