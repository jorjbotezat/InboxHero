namespace InboxHero.EmailTemplateService.Features.Templates.Delete;

public sealed record DeleteTemplateCommand(Guid TenantId, Guid TemplateId) : IRequest;

internal sealed class DeleteTemplateCommandHandler(
    EmailTemplateDbContext dbContext,
    ILogger<DeleteTemplateCommandHandler> logger) : IRequestHandler<DeleteTemplateCommand>
{
    public async Task Handle(DeleteTemplateCommand request, CancellationToken cancellationToken)
    {
        var template = await dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken);

        if (template is null)
        {
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");
        }

        template.Delete();
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Deleted template. TenantId={TenantId}, TemplateId={TemplateId}",
            template.TenantId,
            template.Id);
    }
}
