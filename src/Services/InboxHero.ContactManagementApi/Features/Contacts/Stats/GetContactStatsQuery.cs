namespace InboxHero.ContactManagement.Features.Contacts.Stats;

public sealed record GetContactStatsQuery(Guid TenantId) : IRequest<ContactStatsResponse>;

public sealed class GetContactStatsQueryHandler(ElasticsearchClient elasticsearchClient)
    : IRequestHandler<GetContactStatsQuery, ContactStatsResponse>
{
    private readonly ElasticsearchClient _elasticsearchClient = elasticsearchClient;

    public async Task<ContactStatsResponse> Handle(GetContactStatsQuery request, CancellationToken cancellationToken)
    {
        var yesterday = DateTime.UtcNow.Date;
        var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(request.TenantId);

        // Get total count (now)
        var totalCountResponse = await _elasticsearchClient.CountAsync<ContactSearchDocument>(c => c
            .Indices(indexName)
            .Query(q => q
                .Term(t => t.Field(f => f.TenantId).Value(request.TenantId.ToString()))
            ),
            cancellationToken
        );

        if (!totalCountResponse.IsValidResponse && totalCountResponse.ApiCallDetails.HttpStatusCode != 404)
        {
            throw new InvalidOperationException($"Failed to get total contact count: {totalCountResponse.DebugInformation}");
        }

        var totalCount = totalCountResponse.IsValidResponse ? totalCountResponse.Count : 0;

        // Get total count as of yesterday (contacts created before yesterday)
        var yesterdayTotalCountResponse = await _elasticsearchClient.CountAsync<ContactSearchDocument>(c => c
            .Indices(indexName)
            .Query(q => q
                .Bool(b => b
                    .Must(
                        m => m.Term(t => t.Field(f => f.TenantId).Value(request.TenantId.ToString())),
                        m => m.Range(r => r.Date(d => d
                            .Field(f => f.CreatedAt)
                            .Lt(yesterday)
                        ))
                    )
                )
            ),
            cancellationToken
        );

        var yesterdayTotalCount = yesterdayTotalCountResponse.IsValidResponse ? yesterdayTotalCountResponse.Count : 0;

        // Calculate growth percentage: ((totalNow - totalYesterday) / totalYesterday) * 100
        decimal growthPercentage = 0;
        if (yesterdayTotalCount > 0)
        {
            growthPercentage = Math.Round(((decimal)(totalCount - yesterdayTotalCount) / yesterdayTotalCount) * 100, 2);
        }
        else if (totalCount > 0)
        {
            growthPercentage = 100; // 100% growth if no contacts existed yesterday
        }

        // Return current UTC time as the "last updated" since this is when we computed the stats
        return new ContactStatsResponse(
            TotalCount: totalCount,
            GrowthPercentage: growthPercentage,
            LastUpdatedAt: DateTime.UtcNow
        );
    }
}
