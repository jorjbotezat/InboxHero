using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using InboxHero.ContactManagementApi.Grpc;
using InboxHero.TenantManagementService.Grpc;

namespace InboxHero.AppHost.Services;

public static class ContactSeedExtensions
{
    public static IResourceBuilder<ProjectResource> AddContactSeedCommands(
        this IResourceBuilder<ProjectResource> contactResource)
    {
        contactResource.WithCommand(
            name: "seed-tenant-contacts",
            displayName: "Seed Contacts (300 with Bogus)",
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

                    var selectedTenantId = await SeedInteractionHelpers.PromptTargetTenantAsync(
                        interactionService, choices, choices[0].Key, context.CancellationToken);

                    if (selectedTenantId is null)
                    {
                        return CommandResults.Success();
                    }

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

                    logger.LogInformation("Generating and seeding {Count} contacts for tenant {TenantId}...",
                        SeedDataGenerator.DefaultSeedContactCount, selectedTenantId);

                    var fakeContacts = SeedDataGenerator.GenerateFakeContacts(SeedDataGenerator.DefaultSeedContactCount);
                    var seedContactsRequest = new SeedContactsRequest { TenantId = selectedTenantId };
                    seedContactsRequest.Contacts.AddRange(fakeContacts);

                    var resp = await contactClient.SeedContactsAsync(seedContactsRequest, cancellationToken: context.CancellationToken);
                    return resp.Success
                        ? CommandResults.Success()
                        : CommandResults.Failure(resp.Message);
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
                Description = "Seeds 5 custom fields and 300 contacts generated with Bogus into a selected tenant."
            });

        return contactResource;
    }
}
