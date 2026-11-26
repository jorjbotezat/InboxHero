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
            executeCommand: ExecuteSeedContactsAsync,
            commandOptions: new CommandOptions
            {
                IconName = "BookContacts",
                IconVariant = IconVariant.Filled,
                IsHighlighted = true,
                Description = "Seeds 5 custom fields and contacts (customizable count up to 250,000) generated with Bogus into a selected tenant."
            });

        return contactResource;
    }

    private static async Task<ExecuteCommandResult> ExecuteSeedContactsAsync(ExecuteCommandContext context)
    {
        var logger = context.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ContactSeeder");
        var interactionService = context.Services.GetService<IInteractionService>();
        var tenantClient = context.Services.GetRequiredService<TenantSeedGrpc.TenantSeedGrpcClient>();
        var contactClient = context.Services.GetRequiredService<ContactSeedGrpc.ContactSeedGrpcClient>();

        try
        {
            return await SeedTenantContactsAsync(
                interactionService, tenantClient, contactClient, logger, context.CancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during contact seeding.");
            return CommandResults.Failure(ex.Message);
        }
    }

    private static async Task<ExecuteCommandResult> SeedTenantContactsAsync(
        IInteractionService? interactionService,
        TenantSeedGrpc.TenantSeedGrpcClient tenantClient,
        ContactSeedGrpc.ContactSeedGrpcClient contactClient,
        ILogger logger,
        CancellationToken ct)
    {
        var choices = await SeedInteractionHelpers.FetchTenantChoicesAsync(tenantClient, ct);
        if (choices.Count == 0)
        {
            return CommandResults.Failure("No tenants found. Run 'Seed Demo Tenant' on TenantManagementService first.");
        }

        var promptResult = await SeedInteractionHelpers.PromptTargetTenantAndContactCountAsync(
            interactionService, choices, choices[0].Key, SeedDataGenerator.DefaultSeedContactCount, ct);
        if (promptResult is null)
        {
            return CommandResults.Success();
        }

        var (selectedTenantId, contactCount) = promptResult.Value;

        var (fieldsSuccess, _, fieldsError) = await SeedInteractionHelpers.SeedCustomFieldsAsync(
            contactClient, selectedTenantId, logger, ct);
        if (!fieldsSuccess)
        {
            return CommandResults.Failure(fieldsError!);
        }

        logger.LogInformation("Generating and seeding {Count} contacts in chunks for tenant {TenantId}...",
            contactCount, selectedTenantId);

        var (seedSuccess, contactsCreated, seedMessage) = await SeedInteractionHelpers.SeedContactsInChunksAsync(
            contactClient, selectedTenantId, contactCount, logger, ct);
        if (!seedSuccess)
        {
            return CommandResults.Failure(seedMessage);
        }

        var summaryMessage = $"Successfully seeded {contactsCreated} contacts for tenant {selectedTenantId}!";
        logger.LogInformation(summaryMessage);

        await SeedInteractionHelpers.NotifyCompletionAsync(
            interactionService, "Contact Seeding Complete", summaryMessage, ct);

        return CommandResults.Success();
    }
}
