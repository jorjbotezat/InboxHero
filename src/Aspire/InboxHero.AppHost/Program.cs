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

var contactDb = cosmos.AddCosmosDatabase("inboxHero-ContactManagementdb");

builder.AddProject<Projects.InboxHero_ContactManagementApi>("inboxhero-contactmanagement")
    .WithReference(cosmos)
    .WaitFor(cosmos);

builder.Build().Run();
