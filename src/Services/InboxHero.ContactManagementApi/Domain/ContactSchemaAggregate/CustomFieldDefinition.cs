namespace InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;

public sealed class CustomFieldDefinition : ValueObject
{
    public string Name { get; private set; } = null!;
    public string DisplayName { get; private set; } = null!;
    public ContactFieldType Type { get; private set; }
    public bool IsRequired { get; private set; }
    public string? ValidationRegex { get; private set; }
    public string? ErrorMessage { get; private set; }

    private CustomFieldDefinition()
    {
    }

    [JsonConstructor]
    public CustomFieldDefinition(
        string name,
        string displayName,
        ContactFieldType type,
        bool isRequired = false,
        string? validationRegex = null,
        string? errorMessage = null)
    {
        var normalizedName = name?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!ContactFieldPathResolver.IsValidCustomFieldKey(normalizedName))
        {
            throw new BadRequestException($"Custom field name '{name}' is invalid. Must match '^[a-z][a-z0-9_]{{0,63}}$'.");
        }

        if (ContactFieldPathResolver.IsReservedFieldName(normalizedName))
        {
            throw new BadRequestException($"Custom field name '{normalizedName}' is reserved and cannot be used.");
        }

        var trimmedDisplayName = displayName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedDisplayName) || trimmedDisplayName.Length > 100)
        {
            throw new BadRequestException($"DisplayName for custom field '{normalizedName}' is required and cannot exceed 100 characters.");
        }

        var trimmedRegex = string.IsNullOrWhiteSpace(validationRegex) ? null : validationRegex.Trim();
        if (trimmedRegex is not null)
        {
            if (type != ContactFieldType.String)
            {
                throw new BadRequestException($"ValidationRegex is only supported on String custom fields ('{normalizedName}').");
            }

            try
            {
                _ = new System.Text.RegularExpressions.Regex(
                    trimmedRegex,
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                    TimeSpan.FromMilliseconds(100));
            }
            catch (ArgumentException ex)
            {
                throw new BadRequestException($"ValidationRegex for custom field '{normalizedName}' is invalid: {ex.Message}");
            }
        }

        var trimmedErrorMessage = string.IsNullOrWhiteSpace(errorMessage) ? null : errorMessage.Trim();
        if (trimmedErrorMessage is { Length: > 250 })
        {
            throw new BadRequestException($"ErrorMessage for custom field '{normalizedName}' cannot exceed 250 characters.");
        }

        Name = normalizedName;
        DisplayName = trimmedDisplayName;
        Type = type;
        IsRequired = isRequired;
        ValidationRegex = trimmedRegex;
        ErrorMessage = trimmedErrorMessage;
    }

    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Name;
        yield return DisplayName;
        yield return Type;
        yield return IsRequired;
        yield return ValidationRegex ?? string.Empty;
        yield return ErrorMessage ?? string.Empty;
    }
}
