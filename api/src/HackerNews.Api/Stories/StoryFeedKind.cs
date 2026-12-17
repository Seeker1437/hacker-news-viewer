namespace HackerNews.Api.Stories;

/// <summary>Which Hacker News list a request reads.</summary>
public enum StoryFeedKind
{
    /// <summary>Every new story, newest first.</summary>
    Newest,

    /// <summary>The front page, in Hacker News' own ranking.</summary>
    Top,
}
