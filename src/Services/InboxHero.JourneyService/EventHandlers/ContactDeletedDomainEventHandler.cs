namespace InboxHero.JourneyService.EventHandlers;

public sealed class ContactDeletedDomainEventHandler(
    JourneyDbContext dbContext,
    ILogger<ContactDeletedDomainEventHandler> logger) : IRequestHandler<ContactDeletedDomainEvent>
{
    public async Task Handle(ContactDeletedDomainEvent request, CancellationToken cancellationToken)
    {
        var activeEnrollments = await dbContext.JourneyEnrollments
            .Where(e =>
                e.TenantId == request.TenantId &&
                e.ContactId == request.Id &&
                (e.Status == JourneyEnrollmentStatus.Active ||
                 e.Status == JourneyEnrollmentStatus.AwaitingEmailDispatch ||
                 e.Status == JourneyEnrollmentStatus.Waiting ||
                 e.Status == JourneyEnrollmentStatus.Processing))
            .ToListAsync(cancellationToken);

        if (activeEnrollments.Count == 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        foreach (var enrollment in activeEnrollments)
        {
            enrollment.Exit(JourneyExitReason.ContactDeleted, now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Exited {Count} active journey enrollment(s) for deleted ContactId={ContactId} TenantId={TenantId}",
            activeEnrollments.Count, request.Id, request.TenantId);
    }
}
