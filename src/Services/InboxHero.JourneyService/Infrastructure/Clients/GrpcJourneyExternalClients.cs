namespace InboxHero.JourneyService.Infrastructure.Clients;

public sealed class GrpcJourneyExternalClients(
    JourneyCampaignsService.JourneyCampaignsServiceClient campaignClient,
    GetSegmentService.GetSegmentServiceClient getSegmentClient,
    ListSegmentContactsService.ListSegmentContactsServiceClient listSegmentContactsClient,
    JourneyEngagementService.JourneyEngagementServiceClient engagementClient,
    ContactLookupService.ContactLookupServiceClient contactLookupClient) : IJourneyExternalClients
{
    public async Task<JourneyStepCacheKeys> ActivateJourneyStepCampaignAsync(
        Guid tenantId, Guid campaignId, CancellationToken cancellationToken = default)
    {
        var response = await campaignClient.ActivateJourneyStepCampaignAsync(
            new JourneyStepCampaignActionRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = campaignId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(1),
            cancellationToken: cancellationToken);

        return new JourneyStepCacheKeys(
            response.CacheHtmlTemplateKey,
            response.CacheMetadataKey,
            response.CacheLinksKey);
    }

    public async Task ArchiveJourneyStepCampaignAsync(
        Guid tenantId, Guid campaignId, CancellationToken cancellationToken = default) =>
        await campaignClient.ArchiveJourneyStepCampaignAsync(
            new JourneyStepCampaignActionRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = campaignId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(1),
            cancellationToken: cancellationToken);

    public async Task<SegmentCriteria?> GetSegmentCriteriaAsync(
        Guid tenantId, Guid segmentId, CancellationToken cancellationToken = default)
    {
        var response = await getSegmentClient.GetSegmentAsync(
            new GetSegmentRequest
            {
                TenantId = tenantId.ToString(),
                SegmentId = segmentId.ToString()
            },
            deadline: DateTime.UtcNow.AddSeconds(30),
            cancellationToken: cancellationToken);

        return string.IsNullOrWhiteSpace(response.CriteriaJson)
            ? null
            : JsonSerializer.Deserialize(response.CriteriaJson, SharedContractsJsonContext.Default.SegmentCriteria);
    }

    public async IAsyncEnumerable<ContactSearchDocument> StreamSegmentContactsAsync(
        Guid tenantId,
        Guid segmentId,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var call = listSegmentContactsClient.StreamSegmentContacts(
            new StreamSegmentContactsRequest
            {
                TenantId = tenantId.ToString(),
                SegmentId = segmentId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(10),
            cancellationToken: cancellationToken);

        await foreach (var item in call.ResponseStream.ReadAllAsync(cancellationToken))
        {
            var doc = TryDeserializeContact(item.ContentJson);
            if (doc is not null)
            {
                yield return doc;
            }
        }
    }

    private static ContactSearchDocument? TryDeserializeContact(string? contentJson) =>
        string.IsNullOrWhiteSpace(contentJson)
            ? null
            : JsonSerializer.Deserialize(contentJson, SharedContractsJsonContext.Default.ContactSearchDocument);

    public async Task<IReadOnlySet<Guid>> CheckContactsEngagementAsync(
        Guid tenantId,
        Guid campaignId,
        IReadOnlyList<Guid> contactIds,
        EngagementCheckType checkType,
        Guid? linkId = null,
        CancellationToken cancellationToken = default)
    {
        if (contactIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var request = new CheckContactsEngagementRequest
        {
            TenantId = tenantId.ToString(),
            CampaignId = campaignId.ToString(),
            CheckType = checkType,
            LinkId = linkId?.ToString() ?? string.Empty
        };

        foreach (var id in contactIds)
        {
            request.ContactIds.Add(id.ToString());
        }

        var response = await engagementClient.CheckContactsEngagementAsync(
            request,
            deadline: DateTime.UtcNow.AddSeconds(30),
            cancellationToken: cancellationToken);

        HashSet<Guid> matched = [];
        foreach (var raw in response.MatchedContactIds)
        {
            if (Guid.TryParse(raw, out var id))
            {
                matched.Add(id);
            }
        }

        return matched;
    }

    public async IAsyncEnumerable<Guid> StreamDeliveredCampaignContactsAsync(
        Guid tenantId,
        Guid campaignId,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var call = engagementClient.StreamDeliveredCampaignContacts(
            new StreamDeliveredCampaignContactsRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = campaignId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(10),
            cancellationToken: cancellationToken);

        await foreach (var item in call.ResponseStream.ReadAllAsync(cancellationToken))
        {
            if (Guid.TryParse(item.ContactId, out var contactId))
            {
                yield return contactId;
            }
        }
    }

    public async Task<IReadOnlyDictionary<Guid, ContactSearchDocument>> GetContactsByIdsAsync(
        Guid tenantId, IReadOnlyList<Guid> contactIds, CancellationToken cancellationToken = default)
    {
        if (contactIds.Count == 0)
        {
            return new Dictionary<Guid, ContactSearchDocument>();
        }

        var request = new GetContactsByIdsRequest { TenantId = tenantId.ToString() };
        foreach (var id in contactIds)
        {
            request.ContactIds.Add(id.ToString());
        }

        var response = await contactLookupClient.GetContactsByIdsAsync(
            request,
            deadline: DateTime.UtcNow.AddSeconds(30),
            cancellationToken: cancellationToken);

        Dictionary<Guid, ContactSearchDocument> result = [];
        foreach (var item in response.Contacts)
        {
            var doc = JsonSerializer.Deserialize(item.ContactJson, SharedContractsJsonContext.Default.ContactSearchDocument);
            if (doc is not null)
            {
                result[doc.Id] = doc;
            }
        }

        return result;
    }
}
