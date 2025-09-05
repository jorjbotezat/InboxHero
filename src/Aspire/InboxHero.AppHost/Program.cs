using Aspire.Hosting.Lifecycle;

using InboxHero.AppHost.Kafka;

using Microsoft.Extensions.DependencyInjection;

var builder = DistributedApplication.CreateBuilder(args);

#pragma warning disable ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
var cosmos = builder.AddAzureCosmosDB("cosmos")
    .RunAsPreviewEmulator(options =>
    {
        options.WithDataExplorer();
        options.WithDataVolume("inboxHero-cosmosDb");
        options.WithGatewayPort(8081);
    });
#pragma warning restore ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.

var contactDb = cosmos.AddCosmosDatabase("inboxHero-ContactManagementdb", "InboxHero.ContactsApi");

builder.Services.AddSingleton<IDistributedApplicationLifecycleHook, KafkaTopicLifecycleHook>();

var kafka = builder.AddKafka("kafka")
                   .WithKafkaUI()
                   .WithDataVolume("inboxHero-kafka");

var contactServices = builder.AddProject<Projects.InboxHero_ContactManagementApi>("inboxhero-contactmanagement")
    .WithReference(contactDb)
    .WaitFor(contactDb)
    .WithReference(kafka)
    .WaitFor(kafka)
    .EnsureTopicExists(kafka, "contact-events");

var storage = builder.AddAzureStorage("inboxHero-storage")
                     .RunAsEmulator();

builder.AddAzureFunctionsProject<Projects.InboxHero_AzureFunctions>("inboxhero-azurefunctions")
    .WithHostStorage(storage)
    .WaitFor(storage)
    .WithReference(cosmos)
    .WaitFor(cosmos)
    .WithReference(kafka)
    .WaitFor(kafka);

builder.Build().Run();
