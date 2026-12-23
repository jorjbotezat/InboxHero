namespace InboxHero.JourneyService.Infrastructure.History;

public sealed class SqlJourneyHistoryReader(JourneyDbContext dbContext) : IJourneyHistoryReader
{
    public async Task<IReadOnlyList<JourneyHistoryEntry>> GetHistoryAsync(
        Guid tenantId,
        Guid journeyId,
        CancellationToken cancellationToken = default)
    {
        if (!dbContext.Database.IsSqlServer())
        {
            var current = await dbContext.Journeys
                .AsNoTracking()
                .FirstOrDefaultAsync(j => j.TenantId == tenantId && j.Id == journeyId, cancellationToken);

            return current is null
                ? []
                : [
                    new JourneyHistoryEntry(
                        current.Id,
                        current.Name,
                        current.Description,
                        current.Status,
                        current.ReEnrollmentPolicy,
                        current.ActiveVersionNumber,
                        current.LastModifiedAt ?? current.CreatedAt,
                        DateTime.MaxValue,
                        current.PublishedAt,
                        current.StoppedAt)
                ];
        }

        return await dbContext.Journeys
            .TemporalAll()
            .AsNoTracking()
            .Where(j => j.TenantId == tenantId && j.Id == journeyId)
            .OrderByDescending(j => EF.Property<DateTime>(j, "ValidFrom"))
            .Select(j => new JourneyHistoryEntry(
                j.Id,
                j.Name,
                j.Description,
                j.Status,
                j.ReEnrollmentPolicy,
                j.ActiveVersionNumber,
                EF.Property<DateTime>(j, "ValidFrom"),
                EF.Property<DateTime>(j, "ValidTo"),
                j.PublishedAt,
                j.StoppedAt))
            .ToListAsync(cancellationToken);
    }
}
