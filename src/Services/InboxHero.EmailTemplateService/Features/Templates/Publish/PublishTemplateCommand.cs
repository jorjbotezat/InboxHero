namespace InboxHero.EmailTemplateService.Features.Templates.Publish;

public sealed record PublishTemplateCommand(Guid TenantId, Guid TemplateId) : IRequest;

internal sealed class PublishTemplateCommandHandler(
    EmailTemplateDbContext dbContext,
    ILogger<PublishTemplateCommandHandler> logger) : IRequestHandler<PublishTemplateCommand>
{
    public async Task Handle(PublishTemplateCommand request, CancellationToken cancellationToken)
    {
        var template = await dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken);

        if (template is null)
        {
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");
        }

        template.Publish();
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Published template. TenantId={TenantId}, TemplateId={TemplateId}",
            template.TenantId,
            template.Id);
    }
}
