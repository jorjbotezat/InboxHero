namespace InboxHero.EmailTemplateService.Features.Templates.Delete;

public sealed record DeleteTemplateCommand(Guid TenantId, Guid TemplateId) : IRequest;

internal sealed class DeleteTemplateCommandHandler : IRequestHandler<DeleteTemplateCommand>
{
    private readonly EmailTemplateDbContext _dbContext;
    private readonly ILogger<DeleteTemplateCommandHandler> _logger;

    public DeleteTemplateCommandHandler(
        EmailTemplateDbContext dbContext,
        ILogger<DeleteTemplateCommandHandler> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task Handle(DeleteTemplateCommand request, CancellationToken cancellationToken)
    {
        var template = await _dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken);

        if (template is null)
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");

        template.Delete();
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Deleted template. TenantId={TenantId}, TemplateId={TemplateId}",
            template.TenantId,
            template.Id);
    }
}
