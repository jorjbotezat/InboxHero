namespace InboxHero.EmailTemplateService.Features.Templates.Update;

public sealed record UpdateTemplateCommand(
    Guid TenantId,
    Guid TemplateId,
    string Name,
    string? Subject,
    string? Description
) : IRequest;

internal sealed class UpdateTemplateHandler(
    EmailTemplateDbContext dbContext,
    ILogger<UpdateTemplateHandler> logger) : IRequestHandler<UpdateTemplateCommand>
{
    public async Task Handle(UpdateTemplateCommand request, CancellationToken cancellationToken)
    {
        var template = await dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken) ??
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");

        template.UpdateMetadata(request.Name, request.Subject, request.Description);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Updated template metadata. TenantId={TenantId}, TemplateId={TemplateId}",
            template.TenantId,
            template.Id);
    }
}
