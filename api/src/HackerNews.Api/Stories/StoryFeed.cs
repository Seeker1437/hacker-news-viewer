namespace HackerNews.Api.Stories;

/// <summary>
/// One page of the feed as it stood at <paramref name="Anchor"/>, plus how many matching
/// stories have arrived since. <paramref name="Anchor"/> is null only when the feed is empty.
/// </summary>
public sealed record StoryFeedPage(
    IReadOnlyList<Story> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int? Anchor,
    int NewerCount) : PagedResult<Story>(Items, Page, PageSize, TotalCount);

public static class StoryFeed
{
    /// <summary>
    /// Filters and pages one of the lists. The newest list is also anchored. Hacker News ids only grow, so "at or
    /// below the anchor id" is exactly "already in the feed when the reader's list started".
    /// </summary>
    public static StoryFeedPage Page(IReadOnlyList<Story> stories, StoryQuery query)
    {
        if (query.Feed == StoryFeedKind.Top)
        {
            // The front page is ordered by rank, which moves all the time and has no "newer than".
            // So it is paged as it stands now, with no anchor and nothing counted as newer.
            var ranked = PagedResult.Create(StorySearch.Filter(stories, query.Search), query.Page, query.PageSize);
            return new StoryFeedPage(ranked.Items, ranked.Page, ranked.PageSize, ranked.TotalCount, null, 0);
        }

        var anchor = query.Anchor ?? stories.Max(story => (int?)story.Id);
        var matches = StorySearch.Filter(stories, query.Search);
        IReadOnlyList<Story> listed = [.. matches.Where(story => story.Id <= anchor)];
        var page = PagedResult.Create(listed, query.Page, query.PageSize);

        return new StoryFeedPage(page.Items, page.Page, page.PageSize, page.TotalCount, anchor, matches.Count - listed.Count);
    }
}
