using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace InboxHero.EmailTemplateService.Infrastructure.Thumbnails;

public sealed class PlaywrightTemplateThumbnailGenerator(
    IImageStorageService imageStorageService,
    ILogger<PlaywrightTemplateThumbnailGenerator> logger) : ITemplateThumbnailGenerator
{
    private static readonly Regex ImgSrcRegex = new(
        @"<img\b(?<before>[^>]*?)\bsrc\s*=\s*(?<quote>[""'])(?<url>(?:https?://[^""'\s>]+)?(?:/api)?/images/(?<tenantId>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})/(?<imageId>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})(?:\.[a-zA-Z0-9]+)?(?:[?#][^""']*)?)\k<quote>(?<after>[^>]*>)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled,
        TimeSpan.FromSeconds(5));

    private static readonly SemaphoreSlim InstallLock = new(1, 1);
    private static bool _playwrightInstalled;

    public async Task<string> InlineTenantImagesAsync(Guid tenantId, string htmlContent, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(htmlContent))
        {
            return htmlContent;
        }

        var matches = ImgSrcRegex.Matches(htmlContent);
        if (matches.Count == 0)
        {
            return htmlContent;
        }

        var replacements = await BuildImageReplacementsAsync(tenantId, matches, ct);
        return replacements.Count == 0 ? htmlContent : ReplaceUrls(htmlContent, replacements);
    }

    public async Task<byte[]?> GenerateThumbnailAsync(Guid tenantId, string htmlContent, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(htmlContent))
        {
            return null;
        }

        try
        {
            await EnsurePlaywrightInstalledAsync(logger);

            var inlinedHtml = await InlineTenantImagesAsync(tenantId, htmlContent, ct);

            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = true
            });

            var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                ViewportSize = new ViewportSize { Width = 600, Height = 800 },
                DeviceScaleFactor = 1,
                JavaScriptEnabled = false
            });

            var page = await context.NewPageAsync();
            await page.SetContentAsync(inlinedHtml, new PageSetContentOptions
            {
                WaitUntil = WaitUntilState.Load
            });

            var screenshotBytes = await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Type = ScreenshotType.Png,
                Clip = new Clip { X = 0, Y = 0, Width = 600, Height = 800 }
            });

            return screenshotBytes;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to generate thumbnail for tenant {TenantId}", tenantId);
            return null;
        }
    }

    private static async Task EnsurePlaywrightInstalledAsync(ILogger logger)
    {
        if (_playwrightInstalled)
        {
            return;
        }

        await InstallLock.WaitAsync();
        try
        {
            if (_playwrightInstalled)
            {
                return;
            }

            try
            {
                var exitCode = Microsoft.Playwright.Program.Main(["install", "chromium"]);
                if (exitCode != 0)
                {
                    logger.LogWarning("Playwright browser installation exited with code {ExitCode}", exitCode);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to run Playwright chromium install step. Attempting launch anyway.");
            }

            _playwrightInstalled = true;
        }
        finally
        {
            InstallLock.Release();
        }
    }

    private async Task<Dictionary<string, string>> BuildImageReplacementsAsync(
        Guid tenantId,
        MatchCollection matches,
        CancellationToken ct)
    {
        var replacements = new Dictionary<string, string>();
        foreach (var groups in matches.Select(match => match.Groups))
        {
            var rawUrl = groups["url"].Value;
            if (replacements.ContainsKey(rawUrl))
            {
                continue;
            }

            if (Guid.TryParse(groups["tenantId"].Value, out var parsedTenantId) &&
                Guid.TryParse(groups["imageId"].Value, out var parsedImageId) &&
                parsedTenantId == tenantId &&
                await TryBuildImageDataUriAsync(parsedTenantId, parsedImageId, ct) is { } dataUri)
            {
                replacements[rawUrl] = dataUri;
            }
        }

        return replacements;
    }

    private async Task<string?> TryBuildImageDataUriAsync(Guid tenantId, Guid imageId, CancellationToken ct)
    {
        try
        {
            var imageStreamResult = await imageStorageService.GetImageStreamAsync(tenantId, imageId, ct);
            if (imageStreamResult is null)
            {
                return null;
            }

            using var ms = new MemoryStream();
            await imageStreamResult.Stream.CopyToAsync(ms, ct);
            var base64 = Convert.ToBase64String(ms.ToArray());
            var contentType = string.IsNullOrWhiteSpace(imageStreamResult.ContentType)
                ? "image/png"
                : imageStreamResult.ContentType;
            return $"data:{contentType};base64,{base64}";
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to inline image {ImageId} for tenant {TenantId}", imageId, tenantId);
            return null;
        }
    }

    private static string ReplaceUrls(string htmlContent, Dictionary<string, string> replacements)
    {
        var sb = new StringBuilder(htmlContent);
        foreach (var (rawUrl, dataUri) in replacements)
        {
            sb.Replace(rawUrl, dataUri);
        }

        return sb.ToString();
    }
}
