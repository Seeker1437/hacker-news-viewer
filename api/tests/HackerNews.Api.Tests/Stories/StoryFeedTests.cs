using HackerNews.Api.Stories;

namespace HackerNews.Api.Tests.Stories;

public class StoryFeedTests
{
    private static readonly IReadOnlyList<Story> Stories =
    [
        NewStory(5, "Rust five"),
        NewStory(4, "Go four"),
        NewStory(3, "Rust three"),
    ];

    [Fact]
    public void An_empty_feed_has_no_anchor_and_nothing_newer()
    {
        var page = StoryFeed.Page([], new StoryQuery());

        Assert.Empty(page.Items);
        Assert.Equal((null, 0, 0), (page.Anchor, page.NewerCount, page.TotalCount));
    }

    [Fact]
    public void The_front_page_keeps_its_ranking_and_has_no_anchor_or_newer_count()
    {
        IReadOnlyList<Story> ranked = [NewStory(3, "Rust three"), NewStory(5, "Rust five"), NewStory(4, "Go four")];

        var page = StoryFeed.Page(ranked, new StoryQuery { Feed = StoryFeedKind.Top, Anchor = 3, PageSize = 2 });

        Assert.Equal([3, 5], page.Items.Select(story => story.Id));
        Assert.Equal((null, 0, 3, 2), (page.Anchor, page.NewerCount, page.TotalCount, page.TotalPages));
    }

    [Fact]
    public void The_front_page_can_be_searched_and_paged()
    {
        IReadOnlyList<Story> ranked = [NewStory(3, "Rust three"), NewStory(4, "Go four"), NewStory(5, "Rust five")];

        var page = StoryFeed.Page(ranked, new StoryQuery { Feed = StoryFeedKind.Top, Search = "rust", Page = 2, PageSize = 1 });

        Assert.Equal([5], page.Items.Select(story => story.Id));
        Assert.Equal(2, page.TotalCount);
    }

    [Fact]
    public void Without_an_anchor_the_newest_story_becomes_the_anchor()
    {
        var page = StoryFeed.Page(Stories, new StoryQuery { Search = "go" });

        Assert.Equal(5, page.Anchor);
        Assert.Equal([4], page.Items.Select(story => story.Id));
        Assert.Equal(0, page.NewerCount);
    }

    [Fact]
    public void The_anchor_story_itself_is_listed_and_newer_matches_are_counted()
    {
        var page = StoryFeed.Page(Stories, new StoryQuery { Search = "rust", Anchor = 3 });

        Assert.Equal([3], page.Items.Select(story => story.Id));
        Assert.Equal((3, 1, 1), (page.Anchor, page.NewerCount, page.TotalCount));
    }

    private static Story NewStory(int id, string title) => new(id, title, null, "author", DateTimeOffset.UnixEpoch);
}
