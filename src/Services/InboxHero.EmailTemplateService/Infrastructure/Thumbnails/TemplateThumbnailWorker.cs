namespace InboxHero.EmailTemplateService.Infrastructure.Thumbnails;

public sealed class TemplateThumbnailWorker(
    ITemplateThumbnailQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<TemplateThumbnailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var (tenantId, templateId) in queue.DequeueAllAsync(stoppingToken))
        {
            await ProcessItemAsync(tenantId, templateId, stoppingToken);
        }
    }

    internal async Task ProcessItemAsync(Guid tenantId, Guid templateId, CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await GenerateAndPersistThumbnailAsync(scope.ServiceProvider, tenantId, templateId, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Background thumbnail generation failed for TemplateId={TemplateId}, TenantId={TenantId}",
                templateId,
                tenantId);
        }
        finally
        {
            queue.MarkCompleted(tenantId, templateId);
        }
    }

    private async Task GenerateAndPersistThumbnailAsync(
        IServiceProvider services,
        Guid tenantId,
        Guid templateId,
        CancellationToken ct)
    {
        var dbContext = services.GetRequiredService<EmailTemplateDbContext>();
        var template = await dbContext.EmailTemplates
            .FirstOrDefaultAsync(t => t.Id == templateId && t.TenantId == tenantId, ct);

        if (template is null)
        {
            logger.LogWarning(
                "Template {TemplateId} not found for tenant {TenantId} during background thumbnail generation",
                templateId,
                tenantId);
            return;
        }

        var storageService = services.GetRequiredService<ITemplateStorageService>();
        var html = await storageService.GetHtmlAsync(tenantId, templateId, ct);
        if (string.IsNullOrWhiteSpace(html))
        {
            logger.LogWarning("No HTML content found for template {TemplateId} tenant {TenantId}", templateId, tenantId);
            return;
        }

        var thumbnailGenerator = services.GetRequiredService<ITemplateThumbnailGenerator>();
        var thumbnailBytes = await thumbnailGenerator.GenerateThumbnailAsync(tenantId, html, ct);
        if (thumbnailBytes is not { Length: > 0 })
        {
            return;
        }

        var blobPath = await storageService.SaveThumbnailAsync(tenantId, templateId, thumbnailBytes, ct);
        template.SetThumbnail(blobPath);
        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation(
            "Generated and saved thumbnail for template {TemplateId} tenant {TenantId} at {BlobPath}",
            templateId,
            tenantId,
            blobPath);
    }
}
