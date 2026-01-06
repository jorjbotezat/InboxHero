namespace InboxHero.CampaignService.Features.Campaigns.List;

public sealed record ListCampaignsQuery(
    Guid TenantId,
    int Page,
    int PageSize,
    CampaignStatus? Status,
    DateTime? FromDate,
    DateTime? ToDate) : IRequest<PaginatedResult<Campaign>>;

public sealed class ListCampaignsQueryHandler(
    ICampaignRepository campaignRepository) : IRequestHandler<ListCampaignsQuery, PaginatedResult<Campaign>>
{
    private readonly ICampaignRepository _campaignRepository = campaignRepository;

    public async Task<PaginatedResult<Campaign>> Handle(ListCampaignsQuery request, CancellationToken cancellationToken)
    {
        return await _campaignRepository.GetPagedAsync(
            tenantId: request.TenantId,
            page: request.Page,
            pageSize: request.PageSize,
            status: request.Status,
            fromDate: request.FromDate,
            toDate: request.ToDate,
            cancellationToken: cancellationToken
        );
    }
}
