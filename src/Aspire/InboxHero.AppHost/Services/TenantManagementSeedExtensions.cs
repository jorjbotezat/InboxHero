using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using InboxHero.ContactManagementApi.Grpc;
using InboxHero.SegmentationService.Grpc;
using InboxHero.TenantManagementService.Grpc;

namespace InboxHero.AppHost.Services;

public static class TenantManagementSeedExtensions
{
    public static IResourceBuilder<TResource> AddTenantManagementSeedCommands<TResource>(
        this IResourceBuilder<TResource> tenantResource)
        where TResource : IResource
    {
        tenantResource.WithCommand(
            name: "seed-demo-tenant-flow",
            displayName: "Seed Demo Tenant (Interactive)",
            executeCommand: async context =>
            {
                var logger = context.Services.GetRequiredService<ILoggerFactory>().CreateLogger("TenantManagementSeeder");
                var interactionService = context.Services.GetService<IInteractionService>();

                // Resolve typed gRPC clients via HttpClientFactory (configured in AddSeedGrpcClients)
                var tenantClient = context.Services.GetRequiredService<TenantSeedGrpc.TenantSeedGrpcClient>();
                var contactClient = context.Services.GetRequiredService<ContactSeedGrpc.ContactSeedGrpcClient>();
                var segmentClient = context.Services.GetRequiredService<SegmentSeedGrpc.SegmentSeedGrpcClient>();

                try
                {
                    logger.LogInformation("Starting Multi-Step Demo Tenant Seed Flow...");

                    // Step 1: Prompt user for Tenant Name and Contact Count in one dialog
                    var promptResult = await SeedInteractionHelpers.PromptTenantNameAndContactCountAsync(
                        interactionService, SeedDataGenerator.DefaultSeedContactCount, context.CancellationToken);

                    if (promptResult is null)
                    {
                        logger.LogInformation("Seed flow was canceled by user during tenant prompt.");
                        return CommandResults.Success();
                    }

                    var (tenantName, contactCount) = promptResult.Value;

                    // Step 2: Create Demo Tenant via gRPC
                    logger.LogInformation("Creating Demo Tenant '{TenantName}' via gRPC...", tenantName);
                    var createTenantResponse = await tenantClient.CreateDemoTenantAsync(
                        new CreateDemoTenantRequest
                        {
                            TenantName = tenantName,
                            OwnerEmail = "owner@inboxhero.local"
                        },
                        cancellationToken: context.CancellationToken);

                    if (!createTenantResponse.Success)
                    {
                        var errMsg = $"Failed to create demo tenant: {createTenantResponse.Message}";
                        logger.LogError(errMsg);
                        return CommandResults.Failure(errMsg);
                    }

                    var tenantId = createTenantResponse.TenantId;
                    logger.LogInformation("Demo Tenant created with TenantId: {TenantId}", tenantId);

                    // Step 3: Seed Custom Fields in ContactManagementApi
                    logger.LogInformation("Seeding Custom Fields for Tenant {TenantId} via gRPC...", tenantId);
                    var fieldsResponse = await contactClient.SeedCustomFieldsAsync(
                        new SeedCustomFieldsRequest { TenantId = tenantId },
                        cancellationToken: context.CancellationToken);

                    if (!fieldsResponse.Success)
                    {
                        var errMsg = $"Failed to seed custom fields: {fieldsResponse.Message}";
                        logger.LogError(errMsg);
                        return CommandResults.Failure(errMsg);
                    }

                    // Step 4: Generate and Seed Contacts in chunks via Bogus
                    logger.LogInformation("Generating and seeding {Count} contacts in chunks with Bogus...", contactCount);
                    var (seedSuccess, contactsCreated, seedMessage) = await SeedInteractionHelpers.SeedContactsInChunksAsync(
                        contactClient, tenantId, contactCount, logger, context.CancellationToken);

                    if (!seedSuccess)
                    {
                        var errMsg = $"Failed to seed contacts: {seedMessage}";
                        logger.LogError(errMsg);
                        return CommandResults.Failure(errMsg);
                    }

                    // Step 5: Seed Segments in SegmentationService
                    logger.LogInformation("Seeding Segments for Tenant {TenantId} via gRPC...", tenantId);
                    var segmentsResponse = await segmentClient.SeedSegmentsAsync(
                        new SeedSegmentsRequest { TenantId = tenantId },
                        cancellationToken: context.CancellationToken);

                    if (!segmentsResponse.Success)
                    {
                        var errMsg = $"Failed to seed segments: {segmentsResponse.Message}";
                        logger.LogError(errMsg);
                        return CommandResults.Failure(errMsg);
                    }

                    var summaryMessage = $"Successfully seeded tenant {tenantId} with {fieldsResponse.FieldsCreated} custom fields, {contactsCreated} contacts, and {segmentsResponse.SegmentsCreated} segments!";
                    logger.LogInformation(summaryMessage);

                    await SeedInteractionHelpers.NotifyCompletionAsync(
                        interactionService, "Demo Tenant Seeding Complete", summaryMessage, context.CancellationToken);

                    return CommandResults.Success();
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Unexpected error during demo tenant seeding flow.");
                    return CommandResults.Failure($"Unexpected error: {ex.Message}");
                }
            },
            commandOptions: new CommandOptions
            {
                IconName = "DatabaseArrowUp",
                IconVariant = IconVariant.Filled,
                IsHighlighted = true,
                Description = "Interactively creates a new demo tenant and seeds 5 custom fields, Bogus contacts (customizable count up to 250,000), and 3 segments via gRPC."
            });

        return tenantResource;
    }
}
