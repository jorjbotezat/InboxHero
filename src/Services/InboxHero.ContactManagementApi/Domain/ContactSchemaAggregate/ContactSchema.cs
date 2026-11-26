using System.Globalization;
using System.Text.RegularExpressions;

namespace InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;

public sealed class ContactSchema : AuditableEntity, IAggregateRoot
{
    public const int MaxCustomFieldsPerTenant = 50;

    private readonly List<CustomFieldDefinition> _fields = [];

    public IReadOnlyList<CustomFieldDefinition> Fields => _fields.AsReadOnly();

    private ContactSchema()
    {
    }

    public ContactSchema(Guid tenantId, IEnumerable<CustomFieldDefinition>? fields = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        Id = tenantId;
        TenantId = tenantId;

        if (fields is not null)
        {
            ReplaceFields(fields);
        }
    }

    public void ReplaceFields(IEnumerable<CustomFieldDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        var list = definitions.ToList();
        if (list.Count > MaxCustomFieldsPerTenant)
        {
            throw new BadRequestException($"A tenant cannot define more than {MaxCustomFieldsPerTenant} custom fields.");
        }

        HashSet<string> seenNames = [with(StringComparer.OrdinalIgnoreCase)];
        var duplicateField = list.FirstOrDefault(field => !seenNames.Add(field.Name));
        if (duplicateField is not null)
        {
            throw new BadRequestException($"Duplicate custom field name '{duplicateField.Name}' is not allowed.");
        }

        _fields.Clear();
        _fields.AddRange(list);
        LastModifiedAt = DateTime.UtcNow;
    }

    public (Dictionary<string, string> NormalizedFields, ContactCustomFieldsDocument SearchFields) ValidateAndNormalize(
        IReadOnlyDictionary<string, string?>? inputFields)
    {
        var normalized = new Dictionary<string, string>(StringComparer.Ordinal);
        var searchFields = new ContactCustomFieldsDocument();

        var fieldMap = Fields.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

        if (inputFields is not null)
        {
            foreach (var (rawKey, _) in inputFields)
            {
                var key = rawKey.Trim();
                if (!fieldMap.ContainsKey(key))
                {
                    throw new BadRequestException($"Unknown custom field '{rawKey}'.");
                }
            }
        }

        foreach (var definition in Fields)
        {
            string? rawValue = null;
            if (inputFields is not null)
            {
                foreach (var (k, v) in inputFields)
                {
                    if (string.Equals(k.Trim(), definition.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        rawValue = v;
                        break;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(rawValue))
            {
                if (definition.IsRequired)
                {
                    throw new BadRequestException($"Custom field '{definition.DisplayName}' ({definition.Name}) is required.");
                }

                continue;
            }

            var trimmed = rawValue.Trim();
            switch (definition.Type)
            {
                case ContactFieldType.String:
                    if (!string.IsNullOrWhiteSpace(definition.ValidationRegex))
                    {
                        bool isMatch;
                        try
                        {
                            isMatch = Regex.IsMatch(
                                trimmed,
                                definition.ValidationRegex,
                                RegexOptions.CultureInvariant,
                                TimeSpan.FromMilliseconds(100));
                        }
                        catch (RegexMatchTimeoutException)
                        {
                            throw new BadRequestException($"Validation timed out for custom field '{definition.Name}'.");
                        }

                        if (!isMatch)
                        {
                            throw new BadRequestException(
                                definition.ErrorMessage ?? $"Custom field '{definition.DisplayName}' ({definition.Name}) does not match required format.");
                        }
                    }

                    normalized[definition.Name] = trimmed;
                    searchFields.Strings[definition.Name] = trimmed;
                    break;

                case ContactFieldType.Number:
                    if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) ||
                        double.IsNaN(num) ||
                        double.IsInfinity(num))
                    {
                        throw new BadRequestException($"Custom field '{definition.DisplayName}' ({definition.Name}) must be a valid number.");
                    }

                    normalized[definition.Name] = num.ToString("G17", CultureInfo.InvariantCulture);
                    searchFields.Numbers[definition.Name] = num;
                    break;

                case ContactFieldType.Date:
                    if (!DateTimeOffset.TryParse(
                            trimmed,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                            out var dto))
                    {
                        throw new BadRequestException($"Custom field '{definition.DisplayName}' ({definition.Name}) must be a valid ISO-8601 date.");
                    }

                    normalized[definition.Name] = dto.ToString("O", CultureInfo.InvariantCulture);
                    searchFields.Dates[definition.Name] = dto;
                    break;

                case ContactFieldType.Boolean:
                    if (!bool.TryParse(trimmed, out var boolVal))
                    {
                        throw new BadRequestException($"Custom field '{definition.DisplayName}' ({definition.Name}) must be a valid boolean ('true' or 'false').");
                    }

                    normalized[definition.Name] = boolVal ? "true" : "false";
                    searchFields.Booleans[definition.Name] = boolVal;
                    break;

                default:
                    throw new BadRequestException($"Unsupported field type '{definition.Type}' for field '{definition.Name}'.");
            }
        }

        return (normalized, searchFields);
    }

    public ContactCustomFieldsDocument ProjectToSearchFields(IReadOnlyDictionary<string, string>? storedCustomFields)
    {
        var searchFields = new ContactCustomFieldsDocument();
        if (storedCustomFields is null || storedCustomFields.Count == 0 || Fields.Count == 0)
        {
            return searchFields;
        }

        var fieldMap = Fields.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var (key, value) in storedCustomFields)
        {
            if (string.IsNullOrWhiteSpace(value) || !fieldMap.TryGetValue(key, out var definition))
            {
                continue;
            }

            switch (definition.Type)
            {
                case ContactFieldType.String:
                    searchFields.Strings[definition.Name] = value;
                    break;
                case ContactFieldType.Number:
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var num) &&
                        !double.IsNaN(num) && !double.IsInfinity(num))
                    {
                        searchFields.Numbers[definition.Name] = num;
                    }
                    break;
                case ContactFieldType.Date:
                    if (DateTimeOffset.TryParse(
                            value,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                            out var dto))
                    {
                        searchFields.Dates[definition.Name] = dto;
                    }
                    break;
                case ContactFieldType.Boolean:
                    if (bool.TryParse(value, out var boolVal))
                    {
                        searchFields.Booleans[definition.Name] = boolVal;
                    }
                    break;
            }
        }

        return searchFields;
    }
}
