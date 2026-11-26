using System.Globalization;
using Aspire.Hosting;
using InboxHero.ContactManagementApi.Grpc;
using InboxHero.TenantManagementService.Grpc;
using Microsoft.Extensions.Logging;

namespace InboxHero.AppHost.Services;

public static class SeedInteractionHelpers
{
    public static async Task<string?> PromptTenantNameAsync(
        IInteractionService? interactionService,
        CancellationToken ct)
    {
        var result = await PromptTenantNameAndContactCountAsync(
            interactionService,
            SeedDataGenerator.DefaultSeedContactCount,
            ct);

        return result?.TenantName;
    }

    public static async Task<(string TenantName, int ContactCount)?> PromptTenantNameAndContactCountAsync(
        IInteractionService? interactionService,
        int defaultContactCount,
        CancellationToken ct)
    {
        var defaultName = $"Demo Tenant {DateTime.Now:MMM dd}";
        if (interactionService is null || !interactionService.IsAvailable)
        {
            return (defaultName, defaultContactCount);
        }

        var nameInput = new InteractionInput
        {
            Name = "tenantName",
            Label = "Tenant Name",
            Description = "Enter a name for the new demo tenant organization:",
            InputType = InputType.Text,
            Required = true,
            Value = defaultName
        };

        var countInput = new InteractionInput
        {
            Name = "contactCount",
            Label = "Number of Contacts",
            Description = "How many contacts to generate with Bogus (e.g. 300 or 100000):",
            InputType = InputType.Number,
            Required = true,
            Value = defaultContactCount.ToString(CultureInfo.InvariantCulture)
        };

        var prompt = await interactionService.PromptInputsAsync(
            title: "Seed Demo Tenant - Organization & Contacts",
            message: "Enter the name for the new tenant and the number of Bogus contacts to generate:",
            inputs: [nameInput, countInput],
            cancellationToken: ct);

        if (prompt.Canceled)
        {
            return null;
        }

        var nameVal = prompt.Data?.FirstOrDefault(i => i.Name == "tenantName")?.Value;
        var tenantName = string.IsNullOrWhiteSpace(nameVal)
            ? defaultName
            : nameVal.Trim();

        var countVal = prompt.Data?.FirstOrDefault(i => i.Name == "contactCount")?.Value;
        var contactCount = defaultContactCount;
        if (!string.IsNullOrWhiteSpace(countVal) &&
            int.TryParse(countVal, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedCount))
        {
            contactCount = Math.Clamp(parsedCount, 1, 250_000);
        }

        return (tenantName, contactCount);
    }

    public static async Task<string?> PromptTargetTenantAsync(
        IInteractionService? interactionService,
        List<KeyValuePair<string, string>> choices,
        string defaultValue,
        CancellationToken ct)
    {
        var result = await PromptTargetTenantAndContactCountAsync(
            interactionService,
            choices,
            defaultValue,
            SeedDataGenerator.DefaultSeedContactCount,
            ct);

        return result?.TenantId;
    }

    public static async Task<(string TenantId, int ContactCount)?> PromptTargetTenantAndContactCountAsync(
        IInteractionService? interactionService,
        List<KeyValuePair<string, string>> choices,
        string defaultTenantId,
        int defaultContactCount,
        CancellationToken ct)
    {
        if (interactionService is null || !interactionService.IsAvailable)
        {
            return (defaultTenantId, defaultContactCount);
        }

        var tenantInput = new InteractionInput
        {
            Name = "tenantId",
            Label = "Target Tenant",
            Description = "Select which tenant should be populated with demo data:",
            InputType = InputType.Choice,
            Required = true,
            Options = choices,
            Value = defaultTenantId
        };

        var countInput = new InteractionInput
        {
            Name = "contactCount",
            Label = "Number of Contacts",
            Description = "How many contacts to generate with Bogus (e.g. 300 or 100000):",
            InputType = InputType.Number,
            Required = true,
            Value = defaultContactCount.ToString(CultureInfo.InvariantCulture)
        };

        var prompt = await interactionService.PromptInputsAsync(
            title: "Seed Contacts - Tenant & Contact Count Selection",
            message: "Select the target tenant and the number of Bogus contacts to generate:",
            inputs: [tenantInput, countInput],
            cancellationToken: ct);

        if (prompt.Canceled)
        {
            return null;
        }

        var tenantVal = prompt.Data?.FirstOrDefault(i => i.Name == "tenantId")?.Value;
        var selectedTenantId = !string.IsNullOrWhiteSpace(tenantVal)
            ? tenantVal
            : defaultTenantId;

        var countVal = prompt.Data?.FirstOrDefault(i => i.Name == "contactCount")?.Value;
        var contactCount = defaultContactCount;
        if (!string.IsNullOrWhiteSpace(countVal) &&
            int.TryParse(countVal, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedCount))
        {
            contactCount = Math.Clamp(parsedCount, 1, 250_000);
        }

        return (selectedTenantId, contactCount);
    }

    public static async Task<(bool Success, int TotalCreated, string Message)> SeedContactsInChunksAsync(
        ContactSeedGrpc.ContactSeedGrpcClient contactClient,
        string tenantId,
        int totalCount,
        ILogger logger,
        CancellationToken ct)
    {
        const int chunkSize = 1000;
        var totalCreated = 0;

        for (var offset = 0; offset < totalCount; offset += chunkSize)
        {
            ct.ThrowIfCancellationRequested();
            var currentChunkCount = Math.Min(chunkSize, totalCount - offset);
            var fakeContacts = SeedDataGenerator.GenerateFakeContacts(currentChunkCount, startIndex: offset);

            var request = new SeedContactsRequest { TenantId = tenantId };
            request.Contacts.AddRange(fakeContacts);

            var resp = await contactClient.SeedContactsAsync(request, cancellationToken: ct);
            if (!resp.Success)
            {
                return (false, totalCreated, resp.Message);
            }

            totalCreated += resp.ContactsCreated;
            var completed = Math.Min(offset + currentChunkCount, totalCount);
            logger.LogInformation("Seeded {Completed}/{Total} contacts for tenant {TenantId}...", completed, totalCount, tenantId);
        }

        return (true, totalCreated, $"Successfully seeded {totalCreated} contacts.");
    }

    public static async Task NotifyCompletionAsync(
        IInteractionService? interactionService,
        string title,
        string message,
        CancellationToken ct)
    {
        if (interactionService is not null && interactionService.IsAvailable)
        {
            await interactionService.PromptNotificationAsync(title, message, cancellationToken: ct);
        }
    }

    public static async Task<List<KeyValuePair<string, string>>> FetchTenantChoicesAsync(
        TenantSeedGrpc.TenantSeedGrpcClient client,
        CancellationToken ct)
    {
        var response = await client.GetTenantsAsync(new GetTenantsRequest(), cancellationToken: ct);

        return response.Tenants
            .Select(t => new KeyValuePair<string, string>(t.TenantId, $"{t.Name} ({t.TenantId})"))
            .ToList();
    }

    public static async Task<(bool Success, int FieldsCreated, string? ErrorMessage)> SeedCustomFieldsAsync(
        ContactSeedGrpc.ContactSeedGrpcClient contactClient,
        string tenantId,
        ILogger logger,
        CancellationToken ct)
    {
        logger.LogInformation("Seeding custom fields for tenant {TenantId}...", tenantId);
        var fieldsResponse = await contactClient.SeedCustomFieldsAsync(
            new SeedCustomFieldsRequest { TenantId = tenantId },
            cancellationToken: ct);

        if (!fieldsResponse.Success)
        {
            var errMsg = $"Failed to seed custom fields: {fieldsResponse.Message}";
            logger.LogError(errMsg);
            return (false, 0, errMsg);
        }

        return (true, fieldsResponse.FieldsCreated, null);
    }
}
