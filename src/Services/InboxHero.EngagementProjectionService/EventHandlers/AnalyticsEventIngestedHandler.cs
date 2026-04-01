namespace InboxHero.EngagementProjectionService.EventHandlers;

public sealed class AnalyticsEventIngestedHandler(IEngagementElasticsearchWriter esWriter)
    : IRequestHandler<AnalyticsEventIngested>
{
    public async Task Handle(AnalyticsEventIngested request, CancellationToken ct)
    {
        if (request.EventType == AnalyticsEventType.EmailOpened)
        {
            await ProcessEmailOpenedAsync(request, ct);
            await UpdateCampaignEngagementListAsync(request.CampaignId, request.ContactId, "openerIds", ct);
        }
        else if (request.EventType == AnalyticsEventType.LinkClicked)
        {
            await ProcessLinkClickedAsync(request, ct);
            await UpdateCampaignEngagementListAsync(request.CampaignId, request.ContactId, "clickerIds", ct);
        }
    }

    private async Task UpdateCampaignEngagementListAsync(Guid campaignId, Guid contactId, string fieldName, CancellationToken ct)
    {
        var docId = campaignId.ToString("N");
        var contactIdStr = contactId.ToString("N");

        await esWriter.UpdateAsync(
            ResourceNames.ElasticsearchIndex.CampaignEngagements,
            docId,
            u => u
                .Script(s => s
                    .Source($"if (!ctx._source.{fieldName}.contains(params.contactId)) {{ ctx._source.{fieldName}.add(params.contactId) }}")
                    .Params(p => p.Add("contactId", contactIdStr))
                )
                .Upsert(new Dictionary<string, object>
                {
                    { fieldName, new[] { contactIdStr } },
                    { fieldName == "openerIds" ? "clickerIds" : "openerIds", Array.Empty<string>() }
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
