namespace InboxHero.JourneyService.Features.Journeys.UpdateDraft;

public sealed record UpdateJourneyDraftCommand(
    Guid TenantId,
    Guid Id,
    string Name,
    string? Description,
    ReEnrollmentPolicy ReEnrollmentPolicy,
    JourneyGraphDefinition Definition) : IRequest<Journey>;

public sealed class UpdateJourneyDraftCommandHandler(
    JourneyDbContext dbContext,
    ILogger<UpdateJourneyDraftCommandHandler> logger) : IRequestHandler<UpdateJourneyDraftCommand, Journey>
{
    public async Task<Journey> Handle(UpdateJourneyDraftCommand request, CancellationToken cancellationToken)
    {
        var journey = await dbContext.Journeys
            .FirstOrDefaultAsync(j => j.TenantId == request.TenantId && j.Id == request.Id, cancellationToken)
            ?? throw new NotFoundException($"Journey with ID {request.Id} not found.");

        var json = JsonSerializer.Serialize(request.Definition, JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        journey.UpdateDraft(request.Name, request.Description, request.ReEnrollmentPolicy, json);

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Updated draft for Journey {JourneyId}", journey.Id);
        return journey;
    }
}
