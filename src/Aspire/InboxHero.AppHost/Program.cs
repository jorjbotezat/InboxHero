var builder = DistributedApplication.CreateBuilder(args);

#pragma warning disable ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
var cosmos = builder.AddAzureCosmosDB("cosmos")
    .RunAsPreviewEmulator(options =>
    {
        //options.WithPartitionCount(250);
#pragma warning disable ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
        options.WithDataExplorer(8888);
#pragma warning restore ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
        options.WithDataVolume("inboxHero-cosmosDb");
    });
#pragma warning restore ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.

var contactDb = cosmos.AddCosmosDatabase("inboxHero-ContactManagementdb", "InboxHero.ContactsApi");

//var kafka = builder.AddContainer("kafka", "confluentinc/cp-kafka:latest")
//    .WithEnvironment("KAFKA_ADVERTISED_LISTENERS", "PLAINTEXT://kafka:9092")
//    .WithEndpoint(9092);

var contactServices = builder.AddProject<Projects.InboxHero_ContactManagementApi>("inboxhero-contactmanagement")
    .WithReference(contactDb)
    .WaitFor(contactDb);

builder.AddAzureFunctionsProject<Projects.InboxHero_AzureFunctions>("inboxhero-azurefunctions");

builder.Build().Run();
