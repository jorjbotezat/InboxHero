namespace InboxHero.JourneyService.Features.Journeys.Publish;

public sealed record PublishJourneyCommand(Guid TenantId, Guid Id) : IRequest<Journey>;

public sealed class PublishJourneyCommandHandler(
    JourneyDbContext dbContext,
    IJourneyExternalClients externalClients,
    IJourneyEnrollmentRunner runner,
    IHostEnvironment environment,
    ILogger<PublishJourneyCommandHandler> logger) : IRequestHandler<PublishJourneyCommand, Journey>
{
    public async Task<Journey> Handle(PublishJourneyCommand request, CancellationToken cancellationToken)
    {
        var journey = await dbContext.Journeys
            .FirstOrDefaultAsync(j => j.TenantId == request.TenantId && j.Id == request.Id, cancellationToken)
            ?? throw new NotFoundException($"Journey with ID {request.Id} not found.");

        var graph = JsonSerializer.Deserialize(
            journey.DraftDefinitionJson,
            JourneyServiceJsonContext.Default.JourneyGraphDefinition);

        var allowSeconds = environment.IsDevelopment() ||
            string.Equals(environment.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase);

        var validation = JourneyGraphValidator.Validate(graph, allowSeconds);
        if (!validation.IsValid)
        {
            throw new BadRequestException(string.Join(" ", validation.Errors));
        }

        foreach (var campaignId in graph!.GetReferencedJourneyStepCampaignIds())
        {
            await externalClients.ActivateJourneyStepCampaignAsync(request.TenantId, campaignId, cancellationToken);
        }

        var serializedGraph = JsonSerializer.Serialize(graph, JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        var version = journey.Publish(graph, serializedGraph);

        dbContext.JourneyVersions.Add(version);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Published Journey {JourneyId} Version {VersionNumber} for TenantId {TenantId}",
            journey.Id, version.VersionNumber, journey.TenantId);

        if (version.TriggerType == JourneyTriggerType.SegmentMatched &&
            version.EnrollExistingOnActivation &&
            version.TriggerSegmentId.HasValue)
        {
            await EnrollExistingSegmentContactsAsync(journey, version, cancellationToken);
        }

        return journey;
    }

    private async Task EnrollExistingSegmentContactsAsync(
        Journey journey,
        JourneyVersion version,
        CancellationToken cancellationToken)
    {
        var enrolled = 0;
        await foreach (var contact in externalClients.StreamSegmentContactsAsync(
            journey.TenantId, version.TriggerSegmentId!.Value, cancellationToken))
        {
            var result = await runner.TryEnrollAndRunAsync(journey, version, contact, cancellationToken);
            if (result is not null)
            {
                enrolled++;
            }
        }

        logger.LogInformation(
            "Enrolled {Count} existing segment contacts on activation of Journey {JourneyId} v{Version}",
            enrolled, journey.Id, version.VersionNumber);
    }
}
