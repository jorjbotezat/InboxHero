using System.Text.Json.Nodes;

namespace InboxHero.TenantManagementService.Infrastructure.Keycloak;

public sealed record KeycloakUser(
    string Id,
    bool Enabled,
    Dictionary<string, string[]> Attributes,
    string[] RequiredActions,
    JsonObject Representation)
{
    public static KeycloakUser From(JsonElement user)
    {
        var attributes = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (user.TryGetProperty("attributes", out var attributesElement) &&
            attributesElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var attribute in attributesElement.EnumerateObject())
            {
                attributes[attribute.Name] = attribute.Value.ValueKind switch
                {
                    JsonValueKind.Array => attribute.Value
                        .EnumerateArray()
                        .Where(item => item.ValueKind == JsonValueKind.String)
                        .Select(item => item.GetString()!)
                        .ToArray(),
                    JsonValueKind.String => [attribute.Value.GetString()!],
                    _ => []
                };
            }
        }

        var requiredActions = user.TryGetProperty("requiredActions", out var requiredActionsElement) &&
                              requiredActionsElement.ValueKind == JsonValueKind.Array
            ? requiredActionsElement
                .EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()!)
                .ToArray()
            : [];

        var representation = JsonNode.Parse(user.GetRawText()) as JsonObject
            ?? throw new InvalidOperationException("Failed to parse Keycloak user representation.");

        return new KeycloakUser(
            user.GetProperty("id").GetString()!,
            user.TryGetProperty("enabled", out var enabledElement) && enabledElement.ValueKind == JsonValueKind.True,
            attributes,
            requiredActions,
            representation);
    }
}
