using HackerNews.Api.Stories;

namespace HackerNews.Api.Live;

public static class FeedDiff
{
    /// <summary>
    /// What changed between two readings of the feed. Comparing readings, instead of trusting
    /// upstream notices, means a missed notice is made up for by the next reading.
    /// </summary>
    public static IReadOnlyList<FeedEvent> Between(IReadOnlyList<Story> previous, IReadOnlyList<Story> current)
    {
        List<FeedEvent> events = [];

        // Hacker News ids only grow, so a higher id is a story that was not there before.
        var newest = current.Max(story => (int?)story.Id);
        if (newest > (previous.Max(story => (int?)story.Id) ?? 0))
        {
            events.Add(new NewestChanged(newest.Value));
        }

        var before = previous.ToDictionary(story => story.Id);
        foreach (var story in current)
        {
            if (before.TryGetValue(story.Id, out var old) && (old.Score, old.Comments) != (story.Score, story.Comments))
            {
                events.Add(new StoryChanged(story.Id, story.Score, story.Comments));
            }
        }

        return events;
    }
}
