namespace InboxHero.Shared.Kernel.Results;

/// <summary>
/// Shared pagination query parameters for list endpoints.
/// Bound via [AsParameters] in minimal API handlers.
/// Default values make both parameters optional in query strings.
/// Values are self-normalizing: page &lt; 1 → 1, pageSize outside [1,100] → clamped to 10/100.
/// </summary>
public sealed record PaginationRequest(int Page = 1, int PageSize = 10)
{
    public int Page { get; init; } = Page < 1 ? 1 : Page;
    public int PageSize { get; init; } = PageSize < 1 ? 10 : Math.Min(PageSize, 100);
}
