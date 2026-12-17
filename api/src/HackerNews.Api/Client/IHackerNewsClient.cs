namespace HackerNews.Api.Client;

public interface IHackerNewsClient
{
    /// <summary>Ids of the newest stories, newest first.</summary>
    /// <exception cref="HackerNewsUnavailableException">Hacker News could not be reached or returned an unusable response.</exception>
    Task<IReadOnlyList<int>> GetNewestStoryIdsAsync(CancellationToken cancellationToken);

    /// <summary>Ids of the front-page stories, in Hacker News' ranking.</summary>
    /// <exception cref="HackerNewsUnavailableException">Hacker News could not be reached or returned an unusable response.</exception>
    Task<IReadOnlyList<int>> GetTopStoryIdsAsync(CancellationToken cancellationToken);

    /// <summary>The item with the given id, or <c>null</c> when Hacker News has no such item.</summary>
    /// <exception cref="HackerNewsUnavailableException">Hacker News could not be reached or returned an unusable response.</exception>
    Task<HackerNewsItem?> GetItemAsync(int id, CancellationToken cancellationToken);
}
