namespace InboxHero.EmailTemplateService.Features.Images.Delete;

public sealed record DeleteImageCommand(Guid ImageId) : IRequest;

internal sealed class DeleteImageHandler(
    IImageStorageService storage,
    ITenantContext tenantContext) : IRequestHandler<DeleteImageCommand>
{
    public async Task Handle(DeleteImageCommand request, CancellationToken cancellationToken)
    {
        await storage.DeleteImageAsync(tenantContext.TenantId, request.ImageId, cancellationToken);
    }
}
