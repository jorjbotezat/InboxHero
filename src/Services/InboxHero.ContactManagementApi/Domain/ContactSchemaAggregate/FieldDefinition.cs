namespace InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

public readonly record struct FieldDefinition
{
    public string Name { get; init; }
    public FieldType Type { get; init; }
    public bool IsRequired { get; init; }
    public string? ValidationRegex { get; init; }
    public string? ErrorMessage { get; init; }

    public FieldDefinition(string name, FieldType type, bool isRequired, string? validationRegex = null, string? errorMessage = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Field name cannot be null or empty.", nameof(name));
        }

        if (!ContactSchemaRegexes.FieldNameRegex().IsMatch(name))
        {
            throw new ArgumentException("Field name must start with a letter and contain only alphanumeric characters and underscores.", nameof(name));
        }

        if (name.Length > 50)
        {
            throw new ArgumentException("Field name cannot exceed 50 characters.", nameof(name));
        }

        Name = name;
        Type = type;
        IsRequired = isRequired;
        ValidationRegex = validationRegex;
        ErrorMessage = errorMessage;

        if (!string.IsNullOrEmpty(validationRegex))
        {
            try
            {
                // Pre-validate: reject patterns that are immediately pathological
                _ = Regex.IsMatch(string.Empty, validationRegex, RegexOptions.None, TimeSpan.FromMilliseconds(50));
            }
            catch (ArgumentException ex)
            {
                throw new ArgumentException($"ValidationRegex is not a valid regular expression: {ex.Message}", nameof(validationRegex));
            }
            catch (RegexMatchTimeoutException)
            {
                throw new ArgumentException("ValidationRegex is too complex and would cause excessive backtracking.", nameof(validationRegex));
            }
        }
    }

    // Parameterless constructor for EF Core / deserialization
    public FieldDefinition() { Name = string.Empty; }

    public bool Validate(string? value, out string? error)
    {
        error = null;
        if (IsRequired && string.IsNullOrWhiteSpace(value))
        {
            error = ErrorMessage ?? $"Field '{Name}' is required.";
            return false;
        }
        if (!string.IsNullOrEmpty(value))
        {
            if (!ValidateType(value))
            {
                error = ErrorMessage ?? $"Field '{Name}' must be a valid {Type.ToString().ToLowerInvariant()}.";
                return false;
            }
            if (!string.IsNullOrEmpty(ValidationRegex))
            {
                try
                {
                    if (!Regex.IsMatch(value, ValidationRegex, RegexOptions.None, TimeSpan.FromMilliseconds(100)))
                    {
                        error = ErrorMessage ?? $"Field '{Name}' does not match the required format.";
                        return false;
                    }
                }
                catch (RegexMatchTimeoutException)
                {
                    error = $"Field '{Name}' validation timed out.";
                    return false;
                }
            }
        }
        return true;
    }

    private bool ValidateType(string value) => Type switch
    {
        FieldType.Text => true,
        FieldType.Integer => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        FieldType.Double => double.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out _),
        FieldType.Date => DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        FieldType.Boolean => bool.TryParse(value, out _),
        FieldType.Url => Uri.TryCreate(value, UriKind.Absolute, out var uri)
                         && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
        _ => true
    };
}
