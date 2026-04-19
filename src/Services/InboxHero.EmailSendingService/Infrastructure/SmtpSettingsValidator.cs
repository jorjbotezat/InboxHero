namespace InboxHero.EmailSendingService.Infrastructure;

/// <summary>
/// Validates that SMTP credentials are configured when deploying to non-development environments.
/// Fails fast at startup so a misconfigured relay is caught before any email is attempted.
/// </summary>
public sealed class SmtpSettingsValidator(IHostEnvironment environment)
    : IValidateOptions<SmtpSettings>
{
    public ValidateOptionsResult Validate(string? name, SmtpSettings options)
    {
        if (environment.IsDevelopment())
        {
            return ValidateOptionsResult.Success;
        }

        if (string.IsNullOrWhiteSpace(options.Host))
        {
            return ValidateOptionsResult.Fail("SMTP Host must be configured");
        }

        // Treat localhost as the Mailpit dev sink — no credentials required.
        // Any other host in non-dev must have credentials configured.
        var isLocalhost = options.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                       || options.Host.Equals("127.0.0.1", StringComparison.Ordinal);

        if (!isLocalhost && string.IsNullOrWhiteSpace(options.Username))
        {
            return ValidateOptionsResult.Fail(
                "Smtp:Username must be configured when Smtp:Host is not localhost in non-development environments.");
        }

        // Credentials must be provided as a pair — one without the other is always a misconfiguration.
        var hasUsername = !string.IsNullOrWhiteSpace(options.Username);
        var hasPassword = !string.IsNullOrWhiteSpace(options.Password);
        if (hasUsername != hasPassword)
        {
            return ValidateOptionsResult.Fail(
                "SMTP Username and Password must both be set or both be empty.");
        }

        return ValidateOptionsResult.Success;
    }
}
