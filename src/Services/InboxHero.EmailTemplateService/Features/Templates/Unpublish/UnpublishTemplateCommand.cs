namespace InboxHero.EmailTemplateService.Features.Templates.Unpublish;

public sealed record UnpublishTemplateCommand(Guid TenantId, Guid TemplateId) : IRequest;

internal sealed class UnpublishTemplateCommandHandler(
    EmailTemplateDbContext dbContext,
    ILogger<UnpublishTemplateCommandHandler> logger) : IRequestHandler<UnpublishTemplateCommand>
{
    public async Task Handle(UnpublishTemplateCommand request, CancellationToken cancellationToken)
    {
        var template = await dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken);

        if (template is null)
        {
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");
        }

        template.Unpublish();
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Unpublished template. TenantId={TenantId}, TemplateId={TemplateId}",
            template.TenantId,
            template.Id);
    }
}
