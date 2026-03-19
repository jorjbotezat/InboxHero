namespace InboxHero.EmailTemplateService.Features.Templates.Images;

public sealed record DeleteTemplateImageCommand(Guid ImageId) : IRequest;

internal sealed class DeleteTemplateImageHandler(
    ITemplateStorageService storage,
    ITenantContext tenantContext) : IRequestHandler<DeleteTemplateImageCommand>
{
    public async Task Handle(DeleteTemplateImageCommand request, CancellationToken ct)
    {
        await storage.DeleteImageAsync(tenantContext.TenantId, request.ImageId, ct);
    }
}
