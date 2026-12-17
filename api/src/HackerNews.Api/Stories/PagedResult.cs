namespace HackerNews.Api.Stories;

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (TotalCount + PageSize - 1) / PageSize;
}

public static class PagedResult
{
    /// <summary>Slices one 1-based page out of <paramref name="source"/>. A page past the end is empty.</summary>
    public static PagedResult<T> Create<T>(IReadOnlyList<T> source, int page, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        // Clamped before the cast: a huge page number must not overflow into a negative skip.
        var offset = (int)Math.Min((long)(page - 1) * pageSize, source.Count);
        IReadOnlyList<T> items = [.. source.Skip(offset).Take(pageSize)];

        return new PagedResult<T>(items, page, pageSize, source.Count);
    }
}
