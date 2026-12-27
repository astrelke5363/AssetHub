namespace AssetHub.Contracts.Common;

/*
 * Base for query-string bound list requests. The page size is clamped here rather than in 
 * each repository so a caller cannot ask for a million rows.
 */
public abstract record PagedQuery
{
    public const int MaxPageSize = 200;
    public const int DefaultPageSize = 25;

    private readonly int _page = 1;
    private readonly int _pageSize = DefaultPageSize;

    public int Page
    {
        get => _page;
        init => _page = value < 1 ? 1 : value;
    }

    public int PageSize
    {
        get => _pageSize;
        init => _pageSize = value switch
        {
            < 1 => DefaultPageSize,
            > MaxPageSize => MaxPageSize,
            _ => value
        };
    }

    // Column to sort by. Validated against an allow-list in the repository.
    public string? SortBy { get; init; }

    public bool SortDescending { get; init; }

    public int Offset => (Page - 1) * _pageSize;
}
