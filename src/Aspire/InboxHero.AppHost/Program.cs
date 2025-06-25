var builder = DistributedApplication.CreateBuilder(args);

var cosmos = builder.AddAzureCosmosDB("cosmos")
    .RunAsEmulator(options =>
    {
        options.WithPartitionCount(256);
#pragma warning disable ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
        options.WithDataExplorer(8888);
#pragma warning restore ASPIRECOSMOSDB001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
        options.WithDataVolume("inboxHero-cosmosDb");
    });

var contactDb = cosmos.AddCosmosDatabase("inboxHero-ContactManagement");

builder.AddProject<Projects.InboxHero_ContactManagementApi>("inboxhero-contactmanagement")
    .WithReference(cosmos)
    .WaitFor(cosmos);

builder.Build().Run();
