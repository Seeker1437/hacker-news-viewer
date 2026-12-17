using HackerNews.Api.Live;
using HackerNews.Api.Stories;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace HackerNews.Api.Thumbnails;

/// <summary>
/// Remembers the description an article gives of itself, for stories whose author wrote none.
/// It is learned when the article is read for its picture, so no article is fetched twice
/// and the story list never waits on another site.
/// </summary>
public sealed class ArticleSummaries(IMemoryCache cache, FeedBroadcaster broadcaster, IOptions<ThumbnailOptions> options)
{
    private readonly TimeSpan _duration = options.Value.CacheDuration;

    /// <summary>Keeps a plain-text excerpt of <paramref name="description"/> and tells open pages about it.</summary>
    public void Remember(int storyId, string? description)
    {
        // A description is already plain text, so it is only tidied and cut to length.
        // Treating it as HTML would eat the "<T>" out of "Vec<T>".
        // Saying it again would only tell open pages what they already know.
        if (StoryExcerpt.FromText(description) is { } summary &&
            !(cache.TryGetValue(Key(storyId), out string? known) && known == summary))
        {
            cache.Set(Key(storyId), summary, _duration);
            broadcaster.Publish(new SummaryFound(storyId, summary));
        }
    }

    /// <summary>The same stories, with a remembered description on each one that has no summary of its own.</summary>
    public IReadOnlyList<Story> Fill(IReadOnlyList<Story> stories) =>
    [
        .. stories.Select(story =>
            story.Summary is null && cache.TryGetValue(Key(story.Id), out string? summary)
                ? story with { Summary = summary }
                : story),
    ];

    private static string Key(int storyId) => $"summaries:story:{storyId}";
}
