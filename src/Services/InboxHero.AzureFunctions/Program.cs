using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.ConfigureFunctionsWebApplication();

builder.AddKafkaProducer<string, string>("kafka");

builder.AddAzureCosmosClient("cosmos");
builder.AddElasticsearchClient("elasticsearch");

builder.Build().Run();
