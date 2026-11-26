using InboxHero.CampaignService.AzureFunctions.Grpc.Protos.Campaign;
using InboxHero.Shared.Aspire;

using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Azure.Functions.Worker.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.ConfigureFunctionsWebApplication();

builder.Services.AddOpenTelemetry()
    .UseFunctionsWorkerDefaults();

builder.Services.AddGrpcClient<ListCampaignsService.ListCampaignsServiceClient>(client =>
    client.Address = new Uri($"https://{ResourceNames.Services.CampaignService}"));

builder.AddKafkaProducer<string, string>(ResourceNames.Kafka, settings =>
{
    settings.Config.BrokerAddressFamily = Confluent.Kafka.BrokerAddressFamily.V4;
});

await builder.Build().RunAsync();
