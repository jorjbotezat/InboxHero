namespace InboxHero.EmailTemplateService.Infrastructure.Thumbnails;

public sealed class PlaywrightTemplateThumbnailGenerator(
    IImageStorageService imageStorageService,
    IOptions<ThumbnailGenerationOptions> options,
    ILogger<PlaywrightTemplateThumbnailGenerator> logger) : ITemplateThumbnailGenerator
{
    private static readonly Regex ImgSrcRegex = new(
        @"<img\b(?<before>[^>]*?)\bsrc\s*=\s*(?<quote>[""'])(?<url>(?:https?://[^""'\s>]+)?(?:/api)?/images/(?<tenantId>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})/(?<imageId>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})(?:\.[a-zA-Z0-9]+)?(?:[?#][^""']*)?)\k<quote>(?<after>[^>]*>)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled,
        TimeSpan.FromSeconds(5));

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
        var settings = options.Value;
        if (!settings.Enabled || string.IsNullOrWhiteSpace(htmlContent))
        {
            return null;
        }

        try
        {
            var inlinedHtml = await InlineTenantImagesAsync(tenantId, htmlContent, ct);
            return await RenderScreenshotAsync(inlinedHtml, settings, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (PlaywrightException ex)
        {
            logger.LogWarning(
                ex,
                "Playwright failed to generate thumbnail for tenant {TenantId}. Ensure Chromium is pre-installed (`playwright install chromium`) or configure {Section}:BrowserExecutablePath.",
                tenantId,
                ThumbnailGenerationOptions.SectionName);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to generate thumbnail for tenant {TenantId}", tenantId);
            return null;
        }
    }

    private async Task<byte[]> RenderScreenshotAsync(
        string inlinedHtml,
        ThumbnailGenerationOptions settings,
        CancellationToken ct)
    {
        var timeoutMs = settings.TimeoutMs > 0 ? settings.TimeoutMs : 15_000;

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(BuildLaunchOptions(settings, timeoutMs));
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 600, Height = 800 },
            DeviceScaleFactor = 1,
            JavaScriptEnabled = false
        });

        await context.RouteAsync("**/*", route => HandleRouteAsync(route, ct));

        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(timeoutMs);
        await page.SetContentAsync(inlinedHtml, new PageSetContentOptions
        {
            WaitUntil = WaitUntilState.Load,
            Timeout = timeoutMs
        });

        return await page.ScreenshotAsync(new PageScreenshotOptions
        {
            Type = ScreenshotType.Png,
            Clip = new Clip { X = 0, Y = 0, Width = 600, Height = 800 },
            Timeout = timeoutMs
        });
    }

    private async Task HandleRouteAsync(IRoute route, CancellationToken ct)
    {
        var url = route.Request.Url;
        if (await ThumbnailUrlSecurityGuard.IsAllowedUrlWithDnsAsync(url, ct: ct))
        {
            await route.ContinueAsync();
            return;
        }

        logger.LogWarning(
            "Blocked disallowed subresource request {Target} during thumbnail generation",
            ThumbnailUrlSecurityGuard.DescribeHostForLog(url));
        await route.AbortAsync("blockedbyclient");
    }

    private static BrowserTypeLaunchOptions BuildLaunchOptions(ThumbnailGenerationOptions settings, int timeoutMs) =>
        new()
        {
            Headless = true,
            Timeout = timeoutMs,
            ExecutablePath = string.IsNullOrWhiteSpace(settings.BrowserExecutablePath)
                ? null
                : settings.BrowserExecutablePath
        };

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
