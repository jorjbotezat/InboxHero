using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using InboxHero.SegmentationService.Grpc;
using InboxHero.TenantManagementService.Grpc;

namespace InboxHero.AppHost.Services;

public static class SegmentationSeedExtensions
{
    public static IResourceBuilder<TResource> AddSegmentationSeedCommands<TResource>(
        this IResourceBuilder<TResource> segmentResource)
        where TResource : IResource
    {
        segmentResource.WithCommand(
            name: "seed-tenant-segments",
            displayName: "Seed Demo Segments",
            executeCommand: async context =>
            {
                var logger = context.Services.GetRequiredService<ILoggerFactory>().CreateLogger("SegmentSeeder");
                var interactionService = context.Services.GetService<IInteractionService>();

                // Resolve typed gRPC clients via HttpClientFactory (configured in AddSeedGrpcClients)
                var tenantClient = context.Services.GetRequiredService<TenantSeedGrpc.TenantSeedGrpcClient>();
                var segmentClient = context.Services.GetRequiredService<SegmentSeedGrpc.SegmentSeedGrpcClient>();

                try
                {
                    var choices = await SeedInteractionHelpers.FetchTenantChoicesAsync(tenantClient, context.CancellationToken);
                    if (choices.Count == 0)
                    {
                        return CommandResults.Failure("No tenants found. Run 'Seed Demo Tenant' on TenantManagementService first.");
                    }

                    var selectedTenantId = await SeedInteractionHelpers.PromptTargetTenantAsync(
                        interactionService, choices, choices[0].Key, context.CancellationToken);

                    if (selectedTenantId is null)
                    {
                        return CommandResults.Success();
                    }

                    logger.LogInformation("Seeding segments for tenant {TenantId}...", selectedTenantId);
                    var resp = await segmentClient.SeedSegmentsAsync(
                        new SeedSegmentsRequest { TenantId = selectedTenantId },
                        cancellationToken: context.CancellationToken);

                    return resp.Success
                        ? CommandResults.Success()
                        : CommandResults.Failure(resp.Message);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Unexpected error during segment seeding.");
                    return CommandResults.Failure(ex.Message);
                }
            },
            commandOptions: new CommandOptions
            {
                IconName = "Filter",
                IconVariant = IconVariant.Filled,
                IsHighlighted = true,
                Description = "Seeds 3 predefined segments and calculates contact counts for a selected tenant."
            });

        return segmentResource;
    }
}
