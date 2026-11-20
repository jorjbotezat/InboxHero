using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using InboxHero.ContactManagementApi.Grpc;
using InboxHero.TenantManagementService.Grpc;

namespace InboxHero.AppHost.Services;

public static class ContactSeedExtensions
{
    public static IResourceBuilder<TResource> AddContactSeedCommands<TResource>(
        this IResourceBuilder<TResource> contactResource)
        where TResource : IResource
    {
        contactResource.WithCommand(
            name: "seed-tenant-contacts",
            displayName: "Seed Contacts (Interactive)",
            executeCommand: async context =>
            {
                var logger = context.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ContactSeeder");
                var interactionService = context.Services.GetService<IInteractionService>();

                // Resolve typed gRPC clients via HttpClientFactory (configured in AddSeedGrpcClients)
                var tenantClient = context.Services.GetRequiredService<TenantSeedGrpc.TenantSeedGrpcClient>();
                var contactClient = context.Services.GetRequiredService<ContactSeedGrpc.ContactSeedGrpcClient>();

                try
                {
                    var choices = await SeedInteractionHelpers.FetchTenantChoicesAsync(tenantClient, context.CancellationToken);
                    if (choices.Count == 0)
                    {
                        return CommandResults.Failure("No tenants found. Run 'Seed Demo Tenant' on TenantManagementService first.");
                    }

                    var promptResult = await SeedInteractionHelpers.PromptTargetTenantAndContactCountAsync(
                        interactionService, choices, choices[0].Key, SeedDataGenerator.DefaultSeedContactCount, context.CancellationToken);

                    if (promptResult is null)
                    {
                        return CommandResults.Success();
                    }

                    var (selectedTenantId, contactCount) = promptResult.Value;

                    logger.LogInformation("Seeding custom fields for tenant {TenantId}...", selectedTenantId);
                    var fieldsResponse = await contactClient.SeedCustomFieldsAsync(
                        new SeedCustomFieldsRequest { TenantId = selectedTenantId },
                        cancellationToken: context.CancellationToken);

                    if (!fieldsResponse.Success)
                    {
                        var errMsg = $"Failed to seed custom fields: {fieldsResponse.Message}";
                        logger.LogError(errMsg);
                        return CommandResults.Failure(errMsg);
                    }

                    logger.LogInformation("Generating and seeding {Count} contacts in chunks for tenant {TenantId}...",
                        contactCount, selectedTenantId);

                    var (seedSuccess, contactsCreated, seedMessage) = await SeedInteractionHelpers.SeedContactsInChunksAsync(
                        contactClient, selectedTenantId, contactCount, logger, context.CancellationToken);

                    if (!seedSuccess)
                    {
                        return CommandResults.Failure(seedMessage);
                    }

                    var summaryMessage = $"Successfully seeded {contactsCreated} contacts for tenant {selectedTenantId}!";
                    logger.LogInformation(summaryMessage);

                    await SeedInteractionHelpers.NotifyCompletionAsync(
                        interactionService, "Contact Seeding Complete", summaryMessage, context.CancellationToken);

                    return CommandResults.Success();
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Unexpected error during contact seeding.");
                    return CommandResults.Failure(ex.Message);
                }
            },
            commandOptions: new CommandOptions
            {
                IconName = "BookContacts",
                IconVariant = IconVariant.Filled,
                IsHighlighted = true,
                Description = "Seeds 5 custom fields and contacts (customizable count up to 250,000) generated with Bogus into a selected tenant."
            });

        return contactResource;
    }
}
