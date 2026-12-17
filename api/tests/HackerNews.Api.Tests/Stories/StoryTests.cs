using HackerNews.Api.Client;
using HackerNews.Api.Stories;

namespace HackerNews.Api.Tests.Stories;

public class StoryTests
{
    private static readonly HackerNewsItem ValidItem =
        new(42, "story", "A title", "https://example.com/post", "pg", 1_700_000_000);

    [Fact]
    public void FromItem_maps_a_story()
    {
        var story = Story.FromItem(ValidItem);

        Assert.Equal(
            new Story(42, "A title", "https://example.com/post", "pg", DateTimeOffset.FromUnixTimeSeconds(1_700_000_000)),
            story);
    }

    [Fact]
    public void FromItem_carries_the_score_and_the_comment_count()
    {
        var story = Story.FromItem(ValidItem with { Score = 128, Descendants = 37 });

        Assert.Equal((128, 37), (story?.Score, story?.Comments));
    }

    [Fact]
    public void FromItem_turns_the_authors_text_into_a_plain_summary()
    {
        var story = Story.FromItem(ValidItem with { Text = "It&#x27;s <i>new</i>.<p>Try it." });

        Assert.Equal("It's new. Try it.", story?.Summary);
    }

    [Fact]
    public void FromItem_has_no_summary_when_the_author_wrote_none()
    {
        Assert.Null(Story.FromItem(ValidItem)?.Summary);
    }

    [Fact]
    public void FromItem_never_reports_a_negative_count()
    {
        var story = Story.FromItem(ValidItem with { Score = -1, Descendants = -5 });

        Assert.Equal((0, 0), (story?.Score, story?.Comments));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("/relative/path")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/file")]
    public void FromItem_drops_a_url_that_is_missing_or_not_http(string? url)
    {
        var story = Story.FromItem(ValidItem with { Url = url });

        Assert.NotNull(story);
        Assert.Null(story.Url);
    }

    [Fact]
    public void FromItem_trims_the_title()
    {
        var story = Story.FromItem(ValidItem with { Title = "  Padded  " });

        Assert.Equal("Padded", story?.Title);
    }

    [Fact]
    public void FromItem_returns_null_for_a_missing_item()
    {
        Assert.Null(Story.FromItem(null));
    }

    [Fact]
    public void FromItem_keeps_the_earliest_and_latest_times_a_date_can_hold()
    {
        var earliest = Story.FromItem(ValidItem with { Time = DateTimeOffset.MinValue.ToUnixTimeSeconds() });
        var latest = Story.FromItem(ValidItem with { Time = DateTimeOffset.MaxValue.ToUnixTimeSeconds() });

        Assert.Equal(DateTimeOffset.MinValue, earliest?.Time);
        Assert.Equal(DateTimeOffset.MaxValue.ToUnixTimeSeconds(), latest?.Time.ToUnixTimeSeconds());
    }

    public static TheoryData<string, HackerNewsItem> UnreadableItems => new()
    {
        { "deleted", ValidItem with { Deleted = true } },
        { "dead", ValidItem with { Dead = true } },
        { "no title", ValidItem with { Title = null } },
        { "blank title", ValidItem with { Title = "   " } },
        { "a comment", ValidItem with { Type = "comment" } },
        { "a job", ValidItem with { Type = "job" } },
        { "no type", ValidItem with { Type = null } },
        { "dated after any representable time", ValidItem with { Time = long.MaxValue } },
        { "dated before any representable time", ValidItem with { Time = long.MinValue } },
        { "dated one second after the latest time", ValidItem with { Time = DateTimeOffset.MaxValue.ToUnixTimeSeconds() + 1 } },
        { "dated one second before the earliest time", ValidItem with { Time = DateTimeOffset.MinValue.ToUnixTimeSeconds() - 1 } },
    };

    [Theory]
    [MemberData(nameof(UnreadableItems))]
    public void FromItem_returns_null_for_an_item_that_is(string reason, HackerNewsItem item)
    {
        Assert.True(Story.FromItem(item) is null, $"Expected no story for an item that is {reason}.");
    }
}
