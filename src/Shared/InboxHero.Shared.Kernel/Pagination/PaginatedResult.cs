namespace InboxHero.Shared.Kernel.Results;

public sealed record PaginatedResult<T>(
    IReadOnlyCollection<T> Items,
    int Page,
    int PageSize,
    long TotalCount)
{
    public int TotalPages => (int)Math.Ceiling((double)TotalCount / PageSize);
    public bool HasPreviousPage => Page > 1;
    public bool HasNextPage => Page < TotalPages;

    public static PaginatedResult<T> Empty(int page, int pageSize) =>
        new([], page, pageSize, 0);

    public static PaginatedResult<T> Create(IEnumerable<T> items, int page, int pageSize, long totalCount) =>
        new(items is IReadOnlyCollection<T> col ? col : items.ToList(), page, pageSize, totalCount);
}
