namespace InboxHero.EmailTemplateService.Infrastructure.Thumbnails;

public sealed class ThumbnailGenerationOptions
{
    public const string SectionName = "Thumbnails";

    public bool Enabled { get; init; } = true;
    public string? BrowserExecutablePath { get; init; }
    public int TimeoutMs { get; init; } = 15_000;
}
