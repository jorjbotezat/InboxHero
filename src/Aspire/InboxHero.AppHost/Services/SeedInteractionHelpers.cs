using Aspire.Hosting;
using InboxHero.TenantManagementService.Grpc;

namespace InboxHero.AppHost.Services;

public static class SeedInteractionHelpers
{
    public static async Task<string?> PromptTenantNameAsync(
        IInteractionService? interactionService,
        CancellationToken ct)
    {
        var defaultName = $"Demo Tenant {DateTime.Now:MMM dd}";
        if (interactionService is null || !interactionService.IsAvailable)
        {
            return defaultName;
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

        var prompt = await interactionService.PromptInputAsync(
            title: "Seed Demo Tenant - Organization Name",
            message: "Enter the name for the new tenant to create in Keycloak and SQL Server:",
            input: nameInput,
            cancellationToken: ct);

        if (prompt.Canceled)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(prompt.Data?.Value)
            ? defaultName
            : prompt.Data.Value.Trim();
    }

    public static async Task<string?> PromptTargetTenantAsync(
        IInteractionService? interactionService,
        List<KeyValuePair<string, string>> choices,
        string defaultValue,
        CancellationToken ct)
    {
        if (interactionService is null || !interactionService.IsAvailable)
        {
            return defaultValue;
        }

        var tenantInput = new InteractionInput
        {
            Name = "tenantId",
            Label = "Target Tenant",
            Description = "Select which tenant should be populated with demo data:",
            InputType = InputType.Choice,
            Required = true,
            Options = choices,
            Value = defaultValue
        };

        var prompt = await interactionService.PromptInputAsync(
            title: "Target Tenant Selection",
            message: "Select the tenant workspace to populate with demo data:",
            input: tenantInput,
            cancellationToken: ct);

        if (prompt.Canceled)
        {
            return null;
        }

        return !string.IsNullOrWhiteSpace(prompt.Data?.Value)
            ? prompt.Data.Value
            : defaultValue;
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
}
