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
            executeCommand: ExecuteSeedDemoTenantAsync,
            commandOptions: new CommandOptions
            {
                IconName = "DatabaseArrowUp",
                IconVariant = IconVariant.Filled,
                IsHighlighted = true,
                Description = "Interactively creates a new demo tenant and seeds 5 custom fields, Bogus contacts (customizable count up to 250,000), and 3 segments via gRPC."
            });

        return tenantResource;
    }

    private static async Task<ExecuteCommandResult> ExecuteSeedDemoTenantAsync(ExecuteCommandContext context)
    {
        var logger = context.Services.GetRequiredService<ILoggerFactory>().CreateLogger("TenantManagementSeeder");
        var interactionService = context.Services.GetService<IInteractionService>();
        var tenantClient = context.Services.GetRequiredService<TenantSeedGrpc.TenantSeedGrpcClient>();
        var contactClient = context.Services.GetRequiredService<ContactSeedGrpc.ContactSeedGrpcClient>();
        var segmentClient = context.Services.GetRequiredService<SegmentSeedGrpc.SegmentSeedGrpcClient>();

        try
        {
            return await SeedDemoTenantFlowAsync(
                interactionService, tenantClient, contactClient, segmentClient, logger, context.CancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during demo tenant seeding flow.");
            return CommandResults.Failure($"Unexpected error: {ex.Message}");
        }
    }

    private static async Task<ExecuteCommandResult> SeedDemoTenantFlowAsync(
        IInteractionService? interactionService,
        TenantSeedGrpc.TenantSeedGrpcClient tenantClient,
        ContactSeedGrpc.ContactSeedGrpcClient contactClient,
        SegmentSeedGrpc.SegmentSeedGrpcClient segmentClient,
        ILogger logger,
        CancellationToken ct)
    {
        logger.LogInformation("Starting Multi-Step Demo Tenant Seed Flow...");

        var promptResult = await SeedInteractionHelpers.PromptTenantNameAndContactCountAsync(
            interactionService, SeedDataGenerator.DefaultSeedContactCount, ct);
        if (promptResult is null)
        {
            logger.LogInformation("Seed flow was canceled by user during tenant prompt.");
            return CommandResults.Success();
        }

        var (tenantName, contactCount) = promptResult.Value;

        var (tenantSuccess, tenantId, tenantError) = await CreateDemoTenantStepAsync(tenantClient, tenantName, logger, ct);
        if (!tenantSuccess)
        {
            return CommandResults.Failure(tenantError!);
        }

        var (fieldsSuccess, fieldsCreated, fieldsError) = await SeedInteractionHelpers.SeedCustomFieldsAsync(
            contactClient, tenantId!, logger, ct);
        if (!fieldsSuccess)
        {
            return CommandResults.Failure(fieldsError!);
        }

        logger.LogInformation("Generating and seeding {Count} contacts in chunks with Bogus...", contactCount);
        var (seedSuccess, contactsCreated, seedMessage) = await SeedInteractionHelpers.SeedContactsInChunksAsync(
            contactClient, tenantId!, contactCount, logger, ct);
        if (!seedSuccess)
        {
            var errMsg = $"Failed to seed contacts: {seedMessage}";
            logger.LogError("Failed to seed contacts: {ErrorMessage}", seedMessage);
            return CommandResults.Failure(errMsg);
        }

        var (segmentsSuccess, segmentsCreated, segmentsError) = await SeedSegmentsStepAsync(segmentClient, tenantId!, logger, ct);
        if (!segmentsSuccess)
        {
            return CommandResults.Failure(segmentsError!);
        }

        var summaryMessage = $"Successfully seeded tenant {tenantId} with {fieldsCreated} custom fields, {contactsCreated} contacts, and {segmentsCreated} segments!";
        logger.LogInformation("Successfully seeded tenant {TenantId} with {FieldsCreated} custom fields, {ContactsCreated} contacts, and {SegmentsCreated} segments!", tenantId, fieldsCreated, contactsCreated, segmentsCreated);

        await SeedInteractionHelpers.NotifyCompletionAsync(
            interactionService, "Demo Tenant Seeding Complete", summaryMessage, ct);

        return CommandResults.Success();
    }

    private static async Task<(bool Success, string? TenantId, string? ErrorMessage)> CreateDemoTenantStepAsync(
        TenantSeedGrpc.TenantSeedGrpcClient tenantClient,
        string tenantName,
        ILogger logger,
        CancellationToken ct)
    {
        logger.LogInformation("Creating Demo Tenant '{TenantName}' via gRPC...", tenantName);
        var response = await tenantClient.CreateDemoTenantAsync(
            new CreateDemoTenantRequest { TenantName = tenantName, OwnerEmail = "owner@inboxhero.local" },
            cancellationToken: ct);

        if (!response.Success)
        {
            var errMsg = $"Failed to create demo tenant: {response.Message}";
            logger.LogError("Failed to create demo tenant: {ErrorMessage}", response.Message);
            return (false, null, errMsg);
        }

        logger.LogInformation("Demo Tenant created with TenantId: {TenantId}", response.TenantId);
        return (true, response.TenantId, null);
    }

    private static async Task<(bool Success, int SegmentsCreated, string? ErrorMessage)> SeedSegmentsStepAsync(
        SegmentSeedGrpc.SegmentSeedGrpcClient segmentClient,
        string tenantId,
        ILogger logger,
        CancellationToken ct)
    {
        logger.LogInformation("Seeding Segments for Tenant {TenantId} via gRPC...", tenantId);
        var response = await segmentClient.SeedSegmentsAsync(
            new SeedSegmentsRequest { TenantId = tenantId },
            cancellationToken: ct);

        if (!response.Success)
        {
            var errMsg = $"Failed to seed segments: {response.Message}";
            logger.LogError("Failed to seed segments: {ErrorMessage}", response.Message);
            return (false, 0, errMsg);
        }

        return (true, response.SegmentsCreated, null);
    }
}
