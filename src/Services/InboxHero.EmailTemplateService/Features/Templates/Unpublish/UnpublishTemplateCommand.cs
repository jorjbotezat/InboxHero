namespace InboxHero.EmailTemplateService.Features.Templates.Unpublish;

public sealed record UnpublishTemplateCommand(Guid TenantId, Guid TemplateId) : IRequest;

internal sealed class UnpublishTemplateCommandHandler : IRequestHandler<UnpublishTemplateCommand>
{
    private readonly EmailTemplateDbContext _dbContext;
    private readonly ILogger<UnpublishTemplateCommandHandler> _logger;

    public UnpublishTemplateCommandHandler(
        EmailTemplateDbContext dbContext,
        ILogger<UnpublishTemplateCommandHandler> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task Handle(UnpublishTemplateCommand request, CancellationToken cancellationToken)
    {
        var template = await _dbContext.EmailTemplates
            .FirstOrDefaultAsync(
                t => t.Id == request.TemplateId && t.TenantId == request.TenantId,
                cancellationToken);

        if (template is null)
            throw new NotFoundException($"Template with ID {request.TemplateId} not found");

        template.Unpublish();
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Unpublished template. TenantId={TenantId}, TemplateId={TemplateId}",
            template.TenantId,
            template.Id);
    }
}
