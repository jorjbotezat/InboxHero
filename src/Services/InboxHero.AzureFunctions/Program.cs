using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.ConfigureFunctionsWebApplication();

builder.AddKafkaProducer<string, string>("kafka");
builder.AddAzureCosmosClient("inboxHero-ContactManagementdb");

builder.Build().Run();
