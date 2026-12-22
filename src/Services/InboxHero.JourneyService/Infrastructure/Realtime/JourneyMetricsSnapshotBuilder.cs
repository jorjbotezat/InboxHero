namespace InboxHero.JourneyService.Infrastructure.Realtime;

public sealed class JourneyMetricsSnapshotBuilder(JourneyDbContext dbContext) : IJourneyMetricsSnapshotBuilder
{
    public async Task<JourneyMetricsSnapshot> BuildAsync(
        Guid tenantId,
        Guid journeyId,
        CancellationToken cancellationToken = default)
    {
        var statusCounts = await dbContext.JourneyEnrollments
            .AsNoTracking()
            .Where(e => e.TenantId == tenantId && e.JourneyId == journeyId)
            .GroupBy(e => e.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var waitingByNode = await dbContext.JourneyEnrollments
            .AsNoTracking()
            .Where(e =>
                e.TenantId == tenantId &&
                e.JourneyId == journeyId &&
                (e.Status == JourneyEnrollmentStatus.Waiting || e.Status == JourneyEnrollmentStatus.AwaitingEmailDispatch))
            .GroupBy(e => e.CurrentNodeId)
            .Select(g => new { NodeId = g.Key, Count = g.LongCount() })
            .ToDictionaryAsync(x => x.NodeId, x => x.Count, StringComparer.Ordinal, cancellationToken);

        var outcomeCounts = await dbContext.JourneyStepExecutions
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.JourneyId == journeyId)
            .GroupBy(s => new { s.NodeId, s.Outcome })
            .Select(g => new NodeOutcomeCount(g.Key.NodeId, g.Key.Outcome, g.LongCount()))
            .ToListAsync(cancellationToken);

        var nodeIds = outcomeCounts.Select(x => x.NodeId)
            .Concat(waitingByNode.Keys)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        var nodeMetrics = nodeIds
            .Select(nodeId => BuildNodeItem(nodeId, outcomeCounts.Where(x => x.NodeId == nodeId), waitingByNode.GetValueOrDefault(nodeId)))
            .ToList();

        var countByStatus = statusCounts.ToDictionary(x => x.Status, x => x.Count);
        var active = countByStatus.GetValueOrDefault(JourneyEnrollmentStatus.Active) +
            countByStatus.GetValueOrDefault(JourneyEnrollmentStatus.Processing) +
            countByStatus.GetValueOrDefault(JourneyEnrollmentStatus.AwaitingEmailDispatch);
        var waiting = countByStatus.GetValueOrDefault(JourneyEnrollmentStatus.Waiting);
        var completed = countByStatus.GetValueOrDefault(JourneyEnrollmentStatus.Completed);
        var exited = countByStatus.GetValueOrDefault(JourneyEnrollmentStatus.Exited);
        var failed = countByStatus.GetValueOrDefault(JourneyEnrollmentStatus.Failed);

        return new JourneyMetricsSnapshot(
            journeyId,
            active + waiting + completed + exited + failed,
            active,
            waiting,
            completed,
            exited,
            failed,
            nodeMetrics,
            DateTime.UtcNow);
    }

    private static JourneyNodeMetricsItem BuildNodeItem(
        string nodeId,
        IEnumerable<NodeOutcomeCount> outcomes,
        long waiting)
    {
        long entered = 0;
        long completed = 0;
        long conditionTrue = 0;
        long conditionFalse = 0;
        long failed = 0;

        foreach (var item in outcomes)
        {
            switch (item.Outcome)
            {
                case JourneyStepOutcome.Entered:
                    entered += item.Count;
                    break;
                case JourneyStepOutcome.EmailSent:
                case JourneyStepOutcome.DelayCompleted:
                    completed += item.Count;
                    break;
                case JourneyStepOutcome.ConditionTrue:
                    conditionTrue += item.Count;
                    completed += item.Count;
                    break;
                case JourneyStepOutcome.ConditionFalse:
                    conditionFalse += item.Count;
                    completed += item.Count;
                    break;
                case JourneyStepOutcome.EmailFailed:
                    failed += item.Count;
                    break;
            }
        }

        return new JourneyNodeMetricsItem(nodeId, entered, waiting, completed, conditionTrue, conditionFalse, failed);
    }

    private sealed record NodeOutcomeCount(string NodeId, JourneyStepOutcome Outcome, long Count);
}
