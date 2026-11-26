namespace InboxHero.EngagementProjectionService.EventHandlers;

public sealed class AnalyticsEventIngestedHandler(IEngagementElasticsearchWriter esWriter)
    : IRequestHandler<AnalyticsEventIngested>
{
    public async Task Handle(AnalyticsEventIngested request, CancellationToken cancellationToken)
    {
        if (request.EventType == AnalyticsEventType.EmailOpened)
        {
            await ProcessEmailOpenedAsync(request, cancellationToken);
            await UpdateCampaignEngagementListAsync(request.CampaignId, request.ContactId, "openerIds", cancellationToken);
        }
        else if (request.EventType == AnalyticsEventType.LinkClicked)
        {
            await ProcessLinkClickedAsync(request, cancellationToken);
            await UpdateCampaignEngagementListAsync(request.CampaignId, request.ContactId, "clickerIds", cancellationToken);
            if (request.LinkId.HasValue)
            {
                await UpdateLinkEngagementListAsync(request.CampaignId, request.LinkId.Value, request.ContactId, cancellationToken);
            }
        }
    }

    private Task UpdateCampaignEngagementListAsync(Guid campaignId, Guid contactId, string fieldName, CancellationToken ct) =>
        UpsertEngagementArrayAsync(campaignId.ToString("N"), contactId, fieldName, ct);

    private Task UpdateLinkEngagementListAsync(Guid campaignId, Guid linkId, Guid contactId, CancellationToken ct) =>
        UpsertEngagementArrayAsync($"{campaignId:N}:{linkId:N}", contactId, "clickerIds", ct);

    private async Task UpsertEngagementArrayAsync(string docId, Guid contactId, string fieldName, CancellationToken ct)
    {
        var contactIdStr = contactId.ToString("D");

        await esWriter.UpdateAsync(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            docId,
            u => u
                .Script(s => s
                    .Source($"if (ctx._source.{fieldName} == null) {{ ctx._source.{fieldName} = new ArrayList(); }} if (!ctx._source.{fieldName}.contains(params.contactId)) {{ ctx._source.{fieldName}.add(params.contactId); }}")
                    .Params(p => p.Add("contactId", contactIdStr))
                )
                .Upsert(new Dictionary<string, object>
                {
                    { "sentIds", fieldName == "sentIds" ? new[] { contactIdStr } : Array.Empty<string>() },
                    { "failedIds", fieldName == "failedIds" ? new[] { contactIdStr } : Array.Empty<string>() },
                    { "openerIds", fieldName == "openerIds" ? new[] { contactIdStr } : Array.Empty<string>() },
                    { "clickerIds", fieldName == "clickerIds" ? new[] { contactIdStr } : Array.Empty<string>() }
                }),
            ct);
    }

    private async Task ProcessEmailOpenedAsync(AnalyticsEventIngested request, CancellationToken ct)
    {
        var docId = $"{request.TenantId:N}:{request.ContactId:N}:{request.CampaignId:N}";

        await esWriter.UpdateAsync(
            ResourceNames.ElasticsearchIndex.ContactCampaignInteractions,
            docId,
            u => u
                .Script(s => s
                    .Source("ctx._source.openCount++; ctx._source.lastOpenedAt = params.lastOpenedAt")
                    .Params(p => p.Add("lastOpenedAt", request.Timestamp))
                )
                .Upsert(new
                {
                    tenantId = request.TenantId,
                    contactId = request.ContactId,
                    campaignId = request.CampaignId,
                    openCount = 1,
                    lastOpenedAt = request.Timestamp
                }),
            ct);
    }

    private async Task ProcessLinkClickedAsync(AnalyticsEventIngested request, CancellationToken ct)
    {
        await esWriter.IndexAsync(
            new
            {
                tenantId = request.TenantId,
                contactId = request.ContactId,
                campaignId = request.CampaignId,
                linkId = request.LinkId,
                url = request.Url,
                timestamp = request.Timestamp
            },
            idx => idx.Index(ResourceNames.ElasticsearchIndex.ContactLinkClicks),
            ct);
    }
}
