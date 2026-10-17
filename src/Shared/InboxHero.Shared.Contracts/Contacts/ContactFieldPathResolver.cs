using System.Text.RegularExpressions;

namespace InboxHero.Shared.Contracts.Contacts;

public static partial class ContactFieldPathResolver
{
    public const string CustomStringPrefix = "customFields.string.";
    public const string CustomNumberPrefix = "customFields.number.";
    public const string CustomDatePrefix = "customFields.date.";
    public const string CustomBooleanPrefix = "customFields.boolean.";

    private static readonly IReadOnlyDictionary<string, ContactFieldType> StandardFields =
        new Dictionary<string, ContactFieldType>(StringComparer.Ordinal)
        {
            ["email"] = ContactFieldType.String,
            ["firstName"] = ContactFieldType.String,
            ["lastName"] = ContactFieldType.String,
            ["phoneNumber"] = ContactFieldType.String,
            ["company"] = ContactFieldType.String,
            ["jobTitle"] = ContactFieldType.String,
            ["createdAt"] = ContactFieldType.Date,
            ["lastModifiedAt"] = ContactFieldType.Date
        };

    private static readonly HashSet<string> ReservedFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "id",
        "tenantId",
        "email",
        "firstName",
        "lastName",
        "phoneNumber",
        "company",
        "jobTitle",
        "createdAt",
        "lastModifiedAt",
        "customFields",
        "first_name",
        "last_name",
        "phone_number",
        "job_title",
        "created_at",
        "last_modified_at",
        "custom_fields",
        "tenant_id"
    };

    [GeneratedRegex("^[a-z][a-z0-9_]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex CustomFieldKeyRegex();

    public static bool IsValidCustomFieldKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && CustomFieldKeyRegex().IsMatch(key);

    public static bool IsReservedFieldName(string? key) =>
        !string.IsNullOrWhiteSpace(key) && ReservedFieldNames.Contains(key.Trim());

    public static string BuildCustomFieldPath(ContactFieldType type, string key) =>
        type switch
        {
            ContactFieldType.String => $"{CustomStringPrefix}{key}",
            ContactFieldType.Number => $"{CustomNumberPrefix}{key}",
            ContactFieldType.Date => $"{CustomDatePrefix}{key}",
            ContactFieldType.Boolean => $"{CustomBooleanPrefix}{key}",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported contact field type.")
        };

    public static bool TryResolveFieldType(string? fieldPath, out ContactFieldType fieldType)
    {
        fieldType = default;
        if (string.IsNullOrWhiteSpace(fieldPath))
        {
            return false;
        }

        if (StandardFields.TryGetValue(fieldPath, out fieldType))
        {
            return true;
        }

        if (fieldPath.StartsWith(CustomStringPrefix, StringComparison.Ordinal))
        {
            fieldType = ContactFieldType.String;
            return IsValidCustomFieldKey(fieldPath[CustomStringPrefix.Length..]);
        }

        if (fieldPath.StartsWith(CustomNumberPrefix, StringComparison.Ordinal))
        {
            fieldType = ContactFieldType.Number;
            return IsValidCustomFieldKey(fieldPath[CustomNumberPrefix.Length..]);
        }

        if (fieldPath.StartsWith(CustomDatePrefix, StringComparison.Ordinal))
        {
            fieldType = ContactFieldType.Date;
            return IsValidCustomFieldKey(fieldPath[CustomDatePrefix.Length..]);
        }

        if (fieldPath.StartsWith(CustomBooleanPrefix, StringComparison.Ordinal))
        {
            fieldType = ContactFieldType.Boolean;
            return IsValidCustomFieldKey(fieldPath[CustomBooleanPrefix.Length..]);
        }

        return false;
    }
}
