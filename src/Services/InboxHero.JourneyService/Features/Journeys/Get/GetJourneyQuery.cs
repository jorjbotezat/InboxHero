namespace InboxHero.JourneyService.Features.Journeys.Get;

public sealed record GetJourneyQuery(Guid TenantId, Guid Id) : IRequest<Journey>;

public sealed class GetJourneyQueryHandler(JourneyDbContext dbContext) : IRequestHandler<GetJourneyQuery, Journey>
{
    public async Task<Journey> Handle(GetJourneyQuery request, CancellationToken cancellationToken) =>
        await dbContext.Journeys
            .AsNoTracking()
            .FirstOrDefaultAsync(j => j.TenantId == request.TenantId && j.Id == request.Id, cancellationToken)
            ?? throw new NotFoundException($"Journey with ID {request.Id} not found.");
}
