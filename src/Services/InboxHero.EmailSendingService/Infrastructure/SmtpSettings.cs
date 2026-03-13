namespace InboxHero.EmailSendingService.Infrastructure;

public sealed class SmtpSettings
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    public bool UseSsl { get; set; } = false;
    // Required in non-development environments when Host is not localhost
    public string? Username { get; set; }
    public string? Password { get; set; }
    // MailKit default is 120 000 ms — keep short so failures surface quickly
    public int ConnectTimeoutMs { get; set; } = 10_000;
}
