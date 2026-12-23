namespace InboxHero.JourneyService.Features.Journeys.Create;

public sealed record CreateJourneyCommand(
    Guid TenantId,
    string Name,
    string? Description,
    ReEnrollmentPolicy ReEnrollmentPolicy,
    JourneyGraphDefinition? Definition) : IRequest<Journey>;

public sealed class CreateJourneyCommandHandler(
    JourneyDbContext dbContext,
    ILogger<CreateJourneyCommandHandler> logger) : IRequestHandler<CreateJourneyCommand, Journey>
{
    public async Task<Journey> Handle(CreateJourneyCommand request, CancellationToken cancellationToken)
    {
        var graph = request.Definition ?? new JourneyGraphDefinition([
            new JourneyNodeDefinition("trigger", JourneyNodeType.Trigger, "Entry Trigger", TriggerType: JourneyTriggerType.ContactCreated)
        ]);

        var json = JsonSerializer.Serialize(graph, JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        var journey = new Journey(
            request.TenantId,
            request.Name,
            request.Description,
            request.ReEnrollmentPolicy,
            json);

        dbContext.Journeys.Add(journey);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Created Journey {JourneyId} for TenantId {TenantId}", journey.Id, journey.TenantId);
        return journey;
    }
}
