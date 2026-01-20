using InboxHero.CampaignService.AzureFunctions.Grpc.Protos.Campaign;

using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.ConfigureFunctionsWebApplication();

builder.Services
    .AddApplicationInsightsTelemetryWorkerService()
    .ConfigureFunctionsApplicationInsights();

builder.Services.AddGrpcClient<ListCampaignsService.ListCampaignsServiceClient>(client =>
    client.Address = new Uri("https://inboxhero-campaignservice"));

builder.AddKafkaProducer<string, string>("kafka");

builder.Build().Run();
