namespace HackerNews.Api.Stories;

public static class StorySearch
{
    /// <summary>
    /// Keeps the stories whose title contains every whitespace-separated term, ignoring case.
    /// A blank search keeps everything.
    /// </summary>
    public static IReadOnlyList<Story> Filter(IReadOnlyList<Story> stories, string? search)
    {
        var terms = (search ?? string.Empty).Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (terms.Length == 0)
        {
            return stories;
        }

        return [.. stories.Where(story => terms.All(term => story.Title.Contains(term, StringComparison.OrdinalIgnoreCase)))];
    }
}
