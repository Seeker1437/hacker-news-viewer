using HackerNews.Api.Live;
using HackerNews.Api.Stories;

namespace HackerNews.Api.Tests.Live;

public class FeedDiffTests
{
    private static Story Story(int id, int score = 1, int comments = 0) =>
        new(id, $"Story {id}", null, "author", DateTimeOffset.UnixEpoch, score, comments);

    [Fact]
    public void Reports_nothing_when_nothing_changed()
    {
        Assert.Empty(FeedDiff.Between([Story(2), Story(1)], [Story(2), Story(1)]));
    }

    [Fact]
    public void Reports_the_newest_id_when_a_story_arrives()
    {
        var events = FeedDiff.Between([Story(2), Story(1)], [Story(4), Story(3), Story(2), Story(1)]);

        Assert.Equal([new NewestChanged(4)], events);
    }

    [Fact]
    public void Reports_the_first_story_of_an_empty_feed()
    {
        Assert.Equal([new NewestChanged(1)], FeedDiff.Between([], [Story(1)]));
    }

    [Fact]
    public void Does_not_report_a_story_leaving_the_feed()
    {
        Assert.Empty(FeedDiff.Between([Story(3), Story(2), Story(1)], [Story(3), Story(2)]));
        Assert.Empty(FeedDiff.Between([Story(3), Story(2)], [Story(2)]));
        Assert.Empty(FeedDiff.Between([Story(1)], []));
    }

    [Fact]
    public void Reports_a_new_score()
    {
        var events = FeedDiff.Between([Story(2, score: 5), Story(1)], [Story(2, score: 6), Story(1)]);

        Assert.Equal([new StoryChanged(2, 6, 0)], events);
    }

    [Fact]
    public void Reports_a_new_comment_count()
    {
        var events = FeedDiff.Between([Story(1, score: 5, comments: 2)], [Story(1, score: 5, comments: 3)]);

        Assert.Equal([new StoryChanged(1, 5, 3)], events);
    }

    [Fact]
    public void Does_not_report_a_changed_title_because_the_page_shows_counts_only()
    {
        Assert.Empty(FeedDiff.Between([Story(1)], [Story(1) with { Title = "Edited" }]));
    }

    [Fact]
    public void Reports_an_arrival_before_the_changes_and_says_nothing_about_the_new_story_itself()
    {
        var events = FeedDiff.Between(
            [Story(2, score: 1), Story(1, score: 1)],
            [Story(3, score: 9), Story(2, score: 2), Story(1, score: 3)]);

        Assert.Equal([new NewestChanged(3), new StoryChanged(2, 2, 0), new StoryChanged(1, 3, 0)], events);
    }

    [Theory]
    [InlineData("newest", typeof(NewestChanged))]
    [InlineData("story", typeof(StoryChanged))]
    [InlineData("ping", typeof(Heartbeat))]
    public void Names_each_event_for_the_wire(string name, Type type)
    {
        FeedEvent[] events = [new NewestChanged(1), new StoryChanged(1, 1, 1), new Heartbeat()];

        Assert.Equal(name, events.Single(feedEvent => feedEvent.GetType() == type).Name);
    }
}
