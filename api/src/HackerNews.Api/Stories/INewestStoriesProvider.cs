namespace HackerNews.Api.Stories;

public interface INewestStoriesProvider
{
    /// <summary>The newest readable stories, newest first.</summary>
    Task<IReadOnlyList<Story>> GetNewestStoriesAsync(CancellationToken cancellationToken);

    /// <summary>The readable front-page stories, in Hacker News' ranking.</summary>
    Task<IReadOnlyList<Story>> GetTopStoriesAsync(CancellationToken cancellationToken);

    /// <summary>Forgets the lists and the given stories, so the next read asks Hacker News for them again.</summary>
    Task InvalidateAsync(IReadOnlyCollection<int> storyIds, CancellationToken cancellationToken);
}
