namespace InboxHero.JourneyService.Infrastructure.Execution;

public sealed class JourneyEnrollmentRunner(
    JourneyDbContext dbContext,
    IJourneyExternalClients externalClients,
    IJourneyEmailBatchDispatcher emailDispatcher,
    IJourneyMetricsSnapshotBuilder metricsBuilder,
    IJourneyMetricsBroadcaster metricsBroadcaster,
    JourneyMetrics metrics,
    ILogger<JourneyEnrollmentRunner> logger) : IJourneyEnrollmentRunner
{
    public const int MaxStepsPerTick = 20;
    public static readonly TimeSpan EmailDispatchReconciliationDelay = TimeSpan.FromMinutes(15);

    public async Task<JourneyEnrollment?> TryEnrollAndRunAsync(
        Journey journey,
        JourneyVersion version,
        ContactSearchDocument contact,
        CancellationToken cancellationToken = default)
    {
        if (journey.Status != JourneyStatus.Active)
        {
            return null;
        }

        var enrollmentNumber = await ResolveNextEnrollmentNumberAsync(journey, contact.Id, cancellationToken);
        if (enrollmentNumber is null)
        {
            return null;
        }

        var enrollment = new JourneyEnrollment(
            journey.TenantId,
            journey.Id,
            version.Id,
            version.VersionNumber,
            contact.Id,
            enrollmentNumber.Value,
            version.EntryNodeId,
            DateTime.UtcNow);

        dbContext.JourneyEnrollments.Add(enrollment);
        if (!await TrySaveEnrollmentAsync(cancellationToken))
        {
            return null;
        }

        metrics.RecordEnrollmentCreated(version.TriggerType);

        var graph = DeserializeGraph(version.GraphJson);
        await ExecuteStepLoopAsync(enrollment, graph, contact, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await PublishMetricsBestEffortAsync(journey.TenantId, journey.Id, cancellationToken);

        return enrollment;
    }

    public async Task ProcessDueEnrollmentAsync(
        JourneyEnrollment enrollment,
        CancellationToken cancellationToken = default)
    {
        var journey = await dbContext.Journeys
            .AsNoTracking()
            .FirstOrDefaultAsync(j => j.TenantId == enrollment.TenantId && j.Id == enrollment.JourneyId, cancellationToken);

        if (journey is null || journey.Status == JourneyStatus.Stopped)
        {
            enrollment.Exit(JourneyExitReason.JourneyStopped, DateTime.UtcNow);
            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        var version = await dbContext.JourneyVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == enrollment.JourneyVersionId, cancellationToken);

        if (version is null)
        {
            enrollment.Fail(JourneyExitReason.DeliveryFailed, "JourneyVersion snapshot missing.", DateTime.UtcNow);
            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        var graph = DeserializeGraph(version.GraphJson);
        var currentNode = graph.FindNode(enrollment.CurrentNodeId);
        if (currentNode is null)
        {
            enrollment.Complete(DateTime.UtcNow);
            await dbContext.SaveChangesAsync(cancellationToken);
            await TryArchiveDrainedVersionCampaignsAsync(journey, version, graph, cancellationToken);
            return;
        }

        if (currentNode.Type == JourneyNodeType.Delay)
        {
            await AdvanceFromDelayAsync(enrollment, graph, currentNode, cancellationToken);
        }
        else if (currentNode.Type == JourneyNodeType.SendEmail && enrollment.ActiveDispatchBatchId.HasValue)
        {
            await ReconcileAwaitingEmailDispatchAsync(enrollment, graph, currentNode, cancellationToken);
        }
        else
        {
            await ExecuteStepLoopAsync(enrollment, graph, contact: null, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await TryArchiveDrainedVersionCampaignsAsync(journey, version, graph, cancellationToken);
        await PublishMetricsBestEffortAsync(enrollment.TenantId, enrollment.JourneyId, cancellationToken);
    }

    public async Task HandleEmailSentAsync(
        Guid tenantId,
        Guid campaignId,
        Guid contactId,
        Guid enrollmentId,
        CancellationToken cancellationToken = default)
    {
        var enrollment = await dbContext.JourneyEnrollments
            .FirstOrDefaultAsync(
                e => e.Id == enrollmentId && e.TenantId == tenantId && e.ContactId == contactId,
                cancellationToken);

        if (enrollment is null || enrollment.IsTerminal || enrollment.Status != JourneyEnrollmentStatus.AwaitingEmailDispatch)
        {
            return;
        }

        var version = await dbContext.JourneyVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == enrollment.JourneyVersionId, cancellationToken);
        if (version is null)
        {
            return;
        }

        var graph = DeserializeGraph(version.GraphJson);
        var currentNode = graph.FindNode(enrollment.CurrentNodeId);
        if (currentNode is null || currentNode.Type != JourneyNodeType.SendEmail || currentNode.CampaignId != campaignId)
        {
            return;
        }

        await RecordStepOutcomeAsync(enrollment, currentNode, JourneyStepOutcome.EmailSent, cancellationToken);
        AdvanceOrComplete(enrollment, currentNode.NextNodeId);

        if (!enrollment.IsTerminal)
        {
            await ExecuteStepLoopAsync(enrollment, graph, contact: null, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await CheckDrainIfTerminalAsync(enrollment, version, graph, cancellationToken);
        await PublishMetricsBestEffortAsync(tenantId, enrollment.JourneyId, cancellationToken);
    }

    public async Task HandleEmailFailedAsync(
        Guid tenantId,
        Guid campaignId,
        Guid contactId,
        Guid enrollmentId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var enrollment = await dbContext.JourneyEnrollments
            .FirstOrDefaultAsync(
                e => e.Id == enrollmentId && e.TenantId == tenantId && e.ContactId == contactId,
                cancellationToken);

        if (enrollment is null || enrollment.IsTerminal)
        {
            return;
        }

        var version = await dbContext.JourneyVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == enrollment.JourneyVersionId, cancellationToken);
        if (version is null)
        {
            return;
        }

        var graph = DeserializeGraph(version.GraphJson);
        var currentNode = graph.FindNode(enrollment.CurrentNodeId);
        if (currentNode is not null && currentNode.CampaignId == campaignId)
        {
            await RecordStepOutcomeAsync(enrollment, currentNode, JourneyStepOutcome.EmailFailed, cancellationToken);
        }

        enrollment.Fail(JourneyExitReason.DeliveryFailed, reason, DateTime.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);
        await CheckDrainIfTerminalAsync(enrollment, version, graph, cancellationToken);
        await PublishMetricsBestEffortAsync(tenantId, enrollment.JourneyId, cancellationToken);
    }

    private async Task<int?> ResolveNextEnrollmentNumberAsync(
        Journey journey,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.JourneyEnrollments
            .AsNoTracking()
            .Where(e => e.TenantId == journey.TenantId && e.JourneyId == journey.Id && e.ContactId == contactId)
            .Select(e => new { e.EnrollmentNumber, e.Status })
            .ToListAsync(cancellationToken);

        if (existing.Any(e => e.Status is JourneyEnrollmentStatus.Active
            or JourneyEnrollmentStatus.AwaitingEmailDispatch
            or JourneyEnrollmentStatus.Waiting
            or JourneyEnrollmentStatus.Processing))
        {
            return null;
        }

        if (journey.ReEnrollmentPolicy == ReEnrollmentPolicy.OnceEver)
        {
            return existing.Count == 0 ? 1 : null;
        }

        return existing.Count == 0 ? 1 : existing.Max(e => e.EnrollmentNumber) + 1;
    }

    private async Task<bool> TrySaveEnrollmentAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            logger.LogDebug(ex, "Duplicate enrollment skipped due to unique constraint.");
            return false;
        }
    }

    private async Task ExecuteStepLoopAsync(
        JourneyEnrollment enrollment,
        JourneyGraphDefinition graph,
        ContactSearchDocument? contact,
        CancellationToken cancellationToken)
    {
        for (var step = 0; step < MaxStepsPerTick && !enrollment.IsTerminal; step++)
        {
            var node = graph.FindNode(enrollment.CurrentNodeId);
            if (node is null)
            {
                enrollment.Complete(DateTime.UtcNow);
                return;
            }

            await RecordStepOutcomeAsync(enrollment, node, JourneyStepOutcome.Entered, cancellationToken);

            var shouldContinue = node.Type switch
            {
                JourneyNodeType.Trigger => HandleTriggerStep(enrollment, node),
                JourneyNodeType.Delay => await HandleDelayStepAsync(enrollment, node, cancellationToken),
                JourneyNodeType.Condition => await HandleConditionStepAsync(enrollment, node, contact, cancellationToken),
                JourneyNodeType.SendEmail => await HandleSendEmailStepAsync(enrollment, node, contact, cancellationToken),
                _ => false
            };

            if (!shouldContinue)
            {
                return;
            }
        }
    }

    private static bool HandleTriggerStep(JourneyEnrollment enrollment, JourneyNodeDefinition node)
    {
        AdvanceOrComplete(enrollment, node.NextNodeId);
        return !enrollment.IsTerminal;
    }

    private async Task<bool> HandleDelayStepAsync(
        JourneyEnrollment enrollment,
        JourneyNodeDefinition node,
        CancellationToken cancellationToken)
    {
        var wakeAt = DateTime.UtcNow.Add(node.ToDelayTimeSpan());
        await RecordStepOutcomeAsync(enrollment, node, JourneyStepOutcome.DelayStarted, cancellationToken);
        enrollment.EnterDelay(node.Id, wakeAt);
        return false;
    }

    private async Task<bool> HandleConditionStepAsync(
        JourneyEnrollment enrollment,
        JourneyNodeDefinition node,
        ContactSearchDocument? contact,
        CancellationToken cancellationToken)
    {
        var matched = node.ConditionKind == JourneyConditionKind.Engagement
            ? await EvaluateEngagementConditionAsync(enrollment, node, cancellationToken)
            : await EvaluateSegmentOrAttributeConditionAsync(enrollment, node, contact, cancellationToken);

        var outcome = matched ? JourneyStepOutcome.ConditionTrue : JourneyStepOutcome.ConditionFalse;
        await RecordStepOutcomeAsync(enrollment, node, outcome, cancellationToken);

        var nextNodeId = matched ? node.TrueNodeId : node.FalseNodeId;
        AdvanceOrComplete(enrollment, nextNodeId);
        return !enrollment.IsTerminal;
    }

    private async Task<bool> HandleSendEmailStepAsync(
        JourneyEnrollment enrollment,
        JourneyNodeDefinition node,
        ContactSearchDocument? contact,
        CancellationToken cancellationToken)
    {
        var campaignId = node.CampaignId!.Value;
        var alreadyQueued = await dbContext.JourneyStepExecutions
            .AnyAsync(
                s => s.EnrollmentId == enrollment.Id && s.NodeId == node.Id && s.Outcome == JourneyStepOutcome.EmailQueued,
                cancellationToken);

        if (alreadyQueued && enrollment.ActiveDispatchBatchId.HasValue)
        {
            enrollment.EnterAwaitingEmailDispatch(
                node.Id,
                enrollment.ActiveDispatchBatchId.Value,
                DateTime.UtcNow.Add(EmailDispatchReconciliationDelay));
            return false;
        }

        var resolvedContact = contact ?? await FetchSingleContactAsync(enrollment.TenantId, enrollment.ContactId, cancellationToken);
        if (resolvedContact is null)
        {
            enrollment.Exit(JourneyExitReason.ContactDeleted, DateTime.UtcNow);
            return false;
        }

        var batchId = await emailDispatcher.QueueEmailBatchAsync(
            dbContext,
            enrollment.TenantId,
            enrollment.JourneyId,
            campaignId,
            [new JourneyBatchContactItem(resolvedContact, enrollment.Id)],
            cancellationToken);

        await RecordStepOutcomeAsync(enrollment, node, JourneyStepOutcome.EmailQueued, cancellationToken);
        enrollment.EnterAwaitingEmailDispatch(node.Id, batchId, DateTime.UtcNow.Add(EmailDispatchReconciliationDelay));
        return false;
    }

    private async Task AdvanceFromDelayAsync(
        JourneyEnrollment enrollment,
        JourneyGraphDefinition graph,
        JourneyNodeDefinition delayNode,
        CancellationToken cancellationToken)
    {
        await RecordStepOutcomeAsync(enrollment, delayNode, JourneyStepOutcome.DelayCompleted, cancellationToken);
        AdvanceOrComplete(enrollment, delayNode.NextNodeId);

        if (!enrollment.IsTerminal)
        {
            await ExecuteStepLoopAsync(enrollment, graph, contact: null, cancellationToken);
        }
    }

    private async Task ReconcileAwaitingEmailDispatchAsync(
        JourneyEnrollment enrollment,
        JourneyGraphDefinition graph,
        JourneyNodeDefinition emailNode,
        CancellationToken cancellationToken)
    {
        var campaignId = emailNode.CampaignId!.Value;
        var delivered = await externalClients.CheckContactsEngagementAsync(
            enrollment.TenantId,
            campaignId,
            [enrollment.ContactId],
            EngagementCheckType.EmailSent,
            linkId: null,
            cancellationToken);

        if (delivered.Contains(enrollment.ContactId))
        {
            metrics.RecordDispatchReconciled("delivered");
            await RecordStepOutcomeAsync(enrollment, emailNode, JourneyStepOutcome.EmailSent, cancellationToken);
            AdvanceOrComplete(enrollment, emailNode.NextNodeId);

            if (!enrollment.IsTerminal)
            {
                await ExecuteStepLoopAsync(enrollment, graph, contact: null, cancellationToken);
            }

            return;
        }

        if (enrollment.StepAttemptCount < 2)
        {
            metrics.RecordDispatchReconciled("retried");
            var contact = await FetchSingleContactAsync(enrollment.TenantId, enrollment.ContactId, cancellationToken);
            if (contact is null)
            {
                enrollment.Exit(JourneyExitReason.ContactDeleted, DateTime.UtcNow);
                return;
            }

            var retryBatchId = await emailDispatcher.QueueEmailBatchAsync(
                dbContext,
                enrollment.TenantId,
                enrollment.JourneyId,
                campaignId,
                [new JourneyBatchContactItem(contact, enrollment.Id)],
                cancellationToken);
            enrollment.EnterAwaitingEmailDispatch(
                emailNode.Id,
                retryBatchId,
                DateTime.UtcNow.Add(EmailDispatchReconciliationDelay));
            return;
        }

        metrics.RecordDispatchReconciled("failed");
        await RecordStepOutcomeAsync(enrollment, emailNode, JourneyStepOutcome.EmailFailed, cancellationToken);
        enrollment.Fail(JourneyExitReason.DeliveryFailed, "Email dispatch confirmation timed out after retry.", DateTime.UtcNow);
    }

    private async Task<bool> EvaluateEngagementConditionAsync(
        JourneyEnrollment enrollment,
        JourneyNodeDefinition node,
        CancellationToken cancellationToken)
    {
        var checkType = node.EngagementOperator switch
        {
            JourneyEngagementOperator.HasOpened => EngagementCheckType.EmailOpened,
            JourneyEngagementOperator.HasClickedAnyLink => EngagementCheckType.LinkClicked,
            JourneyEngagementOperator.HasClickedSpecificLink => EngagementCheckType.SpecificLinkClicked,
            _ => EngagementCheckType.EmailOpened
        };

        var matched = await externalClients.CheckContactsEngagementAsync(
            enrollment.TenantId,
            node.SourceCampaignId!.Value,
            [enrollment.ContactId],
            checkType,
            node.LinkId,
            cancellationToken);

        return matched.Contains(enrollment.ContactId);
    }

    private async Task<bool> EvaluateSegmentOrAttributeConditionAsync(
        JourneyEnrollment enrollment,
        JourneyNodeDefinition node,
        ContactSearchDocument? contact,
        CancellationToken cancellationToken)
    {
        var criteria = node.Criteria;
        if (criteria is null && node.SegmentId.HasValue)
        {
            criteria = await externalClients.GetSegmentCriteriaAsync(
                enrollment.TenantId, node.SegmentId.Value, cancellationToken);
        }

        if (criteria is null)
        {
            return false;
        }

        var resolvedContact = contact ?? await FetchSingleContactAsync(enrollment.TenantId, enrollment.ContactId, cancellationToken);
        if (resolvedContact is null)
        {
            return false;
        }

        return await ContactCriteriaEvaluator.EvaluateAsync(
            resolvedContact,
            criteria,
            (op, val, ct) => EvaluateBehavioralLeafAsync(enrollment.TenantId, enrollment.ContactId, op, val, ct),
            cancellationToken);
    }

    private async ValueTask<bool> EvaluateBehavioralLeafAsync(
        Guid tenantId,
        Guid contactId,
        SegmentCriteriaOperation operation,
        string value,
        CancellationToken cancellationToken)
    {
        var parts = value.Split(':', 2);
        if (!Guid.TryParse(parts[0], out var campaignId))
        {
            return false;
        }

        Guid? linkId = parts.Length == 2 && Guid.TryParse(parts[1], out var parsedLink) ? parsedLink : null;
        var (checkType, negate) = operation switch
        {
            SegmentCriteriaOperation.HasOpenedCampaign => (EngagementCheckType.EmailOpened, false),
            SegmentCriteriaOperation.HasNotOpenedCampaign => (EngagementCheckType.EmailOpened, true),
            SegmentCriteriaOperation.HasClickedLink => (EngagementCheckType.LinkClicked, false),
            SegmentCriteriaOperation.HasNotClickedLink => (EngagementCheckType.LinkClicked, true),
            SegmentCriteriaOperation.HasClickedSpecificLink => (EngagementCheckType.SpecificLinkClicked, false),
            SegmentCriteriaOperation.HasNotClickedSpecificLink => (EngagementCheckType.SpecificLinkClicked, true),
            _ => (EngagementCheckType.EmailSent, false)
        };

        var matched = await externalClients.CheckContactsEngagementAsync(
            tenantId, campaignId, [contactId], checkType, linkId, cancellationToken);
        var hasEngagement = matched.Contains(contactId);
        return negate ? !hasEngagement : hasEngagement;
    }

    private async Task<ContactSearchDocument?> FetchSingleContactAsync(
        Guid tenantId,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        var contacts = await externalClients.GetContactsByIdsAsync(tenantId, [contactId], cancellationToken);
        return contacts.GetValueOrDefault(contactId);
    }

    private async Task RecordStepOutcomeAsync(
        JourneyEnrollment enrollment,
        JourneyNodeDefinition node,
        JourneyStepOutcome outcome,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.JourneyStepExecutions
            .AnyAsync(
                s => s.EnrollmentId == enrollment.Id && s.NodeId == node.Id && s.Outcome == outcome,
                cancellationToken);

        if (exists)
        {
            return;
        }

        dbContext.JourneyStepExecutions.Add(new JourneyStepExecution(
            enrollment.TenantId,
            enrollment.JourneyId,
            enrollment.Id,
            enrollment.ContactId,
            node.Id,
            node.Type,
            outcome,
            DateTime.UtcNow));

        metrics.RecordStepExecuted(node.Type, outcome);
    }

    private async Task CheckDrainIfTerminalAsync(
        JourneyEnrollment enrollment,
        JourneyVersion version,
        JourneyGraphDefinition graph,
        CancellationToken cancellationToken)
    {
        if (!enrollment.IsTerminal)
        {
            return;
        }

        var journey = await dbContext.Journeys
            .AsNoTracking()
            .FirstOrDefaultAsync(j => j.TenantId == enrollment.TenantId && j.Id == enrollment.JourneyId, cancellationToken);

        if (journey is not null)
        {
            await TryArchiveDrainedVersionCampaignsAsync(journey, version, graph, cancellationToken);
        }
    }

    private async Task TryArchiveDrainedVersionCampaignsAsync(
        Journey journey,
        JourneyVersion version,
        JourneyGraphDefinition versionGraph,
        CancellationToken cancellationToken)
    {
        if (journey.ActiveVersionNumber == version.VersionNumber && journey.Status != JourneyStatus.Stopped)
        {
            return;
        }

        var remaining = await dbContext.JourneyEnrollments
            .AsNoTracking()
            .AnyAsync(
                e => e.JourneyVersionId == version.Id &&
                     (e.Status == JourneyEnrollmentStatus.Active ||
                      e.Status == JourneyEnrollmentStatus.AwaitingEmailDispatch ||
                      e.Status == JourneyEnrollmentStatus.Waiting ||
                      e.Status == JourneyEnrollmentStatus.Processing),
                cancellationToken);

        if (remaining)
        {
            return;
        }

        HashSet<Guid> activeCampaignIds = [];
        if (journey.Status != JourneyStatus.Stopped && journey.ActiveVersionNumber.HasValue)
        {
            var activeVersion = await dbContext.JourneyVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    v => v.TenantId == journey.TenantId &&
                         v.JourneyId == journey.Id &&
                         v.VersionNumber == journey.ActiveVersionNumber.Value,
                    cancellationToken);

            if (activeVersion is not null)
            {
                foreach (var cid in DeserializeGraph(activeVersion.GraphJson).GetReferencedJourneyStepCampaignIds())
                {
                    activeCampaignIds.Add(cid);
                }
            }
        }

        foreach (var campaignId in versionGraph.GetReferencedJourneyStepCampaignIds())
        {
            if (activeCampaignIds.Contains(campaignId))
            {
                continue;
            }

            try
            {
                await externalClients.ArchiveJourneyStepCampaignAsync(journey.TenantId, campaignId, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to archive drained JourneyStep campaign {CampaignId}", campaignId);
            }
        }
    }

    private async Task PublishMetricsBestEffortAsync(Guid tenantId, Guid journeyId, CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await metricsBuilder.BuildAsync(tenantId, journeyId, cancellationToken);
            metricsBroadcaster.Publish(tenantId, journeyId, snapshot);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to broadcast journey metrics snapshot for {JourneyId}", journeyId);
        }
    }

    private static void AdvanceOrComplete(JourneyEnrollment enrollment, string? nextNodeId)
    {
        if (string.IsNullOrWhiteSpace(nextNodeId))
        {
            enrollment.Complete(DateTime.UtcNow);
            return;
        }

        enrollment.AdvanceToNode(nextNodeId);
    }

    private static JourneyGraphDefinition DeserializeGraph(string graphJson) =>
        JsonSerializer.Deserialize(graphJson, JourneyServiceJsonContext.Default.JourneyGraphDefinition)
            ?? new JourneyGraphDefinition([]);

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException?.Message.Contains("2601", StringComparison.Ordinal) == true ||
        ex.InnerException?.Message.Contains("2627", StringComparison.Ordinal) == true ||
        ex.InnerException?.Message.Contains("IX_JourneyEnrollments", StringComparison.Ordinal) == true;
}
